using System.Text.Json;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Sync;

namespace Notrelix.Application.Features.Integrations.Calendar.Processing;

/// <summary>What a sync run came to; the binding carries the durable state.</summary>
public enum CalendarSyncOutcome
{
    Completed,
    Failed,

    /// <summary>The message did not name the run that holds the binding (a repeat or a stale one): nothing was done.</summary>
    Ignored,
}

/// <summary>
/// UC-INT-H04 and UC-INT-H05 — reads the changes of one bound provider calendar and reconciles them, one provider page at a time.
///
/// <list type="bullet">
///   <item>The read position (<see cref="IntegrationSyncCursor"/>) moves only after the page's events, links and facts are saved in
///   the same unit of work, so a run that stops mid-batch repeats from the last saved position. Reconciling an event is idempotent
///   (a link is unique per event and per item), so a repeated page changes nothing and publishes the same facts under the same ids.</item>
///   <item>The first run has no position: it reads the whole calendar (backfill). The provider's final page returns a change token,
///   which becomes the position; later runs read only what changed. A token the provider no longer accepts starts the read again.</item>
///   <item>Only an event created for a Notrelix item (it carries the item identity) is mapped; any other event is counted and skipped.
///   Notrelix holds the value of an item: on a Push or Both binding a differing provider copy is recorded as a conflict and the
///   held value stays (UC-INT-H06); on a Pull binding the provider copy is accepted and published as a fact (UC-INT-H03).</item>
///   <item>A provider removal marks the link and publishes a fact; the item is never touched (UC-INT-H07).</item>
///   <item>A provider answer never leaves as text: a failure is a short code on the binding.</item>
/// </list>
/// </summary>
public sealed class CalendarSyncUseCase(
    IIntegrationDbContext db,
    IIntegrationSecretStore secrets,
    ICalendarProviderClient provider,
    IIntegrationEventCollector events,
    IDateTimeProvider clock)
{
    public const string ProviderUnavailable = "provider_unavailable";
    public const string RateLimited = "rate_limited";
    public const string AuthorizationFailed = "authorization_failed";
    public const string ProviderRejected = "provider_rejected";
    public const string ConnectionNotActive = "connection_not_active";
    public const string CalendarNotChosen = "calendar_not_chosen";
    public const string BindingNotActive = "binding_not_active";

    /// <summary>How long a rate-limited run waits when the provider did not say.</summary>
    public static readonly TimeSpan DefaultRetryAfter = TimeSpan.FromMinutes(2);

    private const int MaxCursorLength = 1000;

    public static string CursorKind(Guid integrationId) => $"calendar:{integrationId:N}";

    public async Task<CalendarSyncOutcome> RunAsync(Guid integrationId, Guid runId, CancellationToken cancellationToken)
    {
        var integration = await db.CalendarIntegrations
            .Include(x => x.EventLinks)
            .SingleOrDefaultAsync(x => x.Id == integrationId && x.DeletedAt == null, cancellationToken);
        if (integration is null || integration.SyncRunId != runId || integration.SyncStatus != SyncStatus.InProgress)
            return CalendarSyncOutcome.Ignored;

        if (!integration.IsActive) return await FailAsync(integration, runId, BindingNotActive, null, cancellationToken);
        if (string.IsNullOrWhiteSpace(integration.ExternalCalendarId))
            return await FailAsync(integration, runId, CalendarNotChosen, null, cancellationToken);

        var connection = await db.IntegrationConnections
            .FirstOrDefaultAsync(c => c.Id == integration.ConnectionId && c.WorkspaceId == integration.WorkspaceId && c.DeletedAt == null, cancellationToken);
        if (connection is not { Status: IntegrationConnectionStatus.Active })
            return await FailAsync(integration, runId, ConnectionNotActive, null, cancellationToken);

        var token = await IntegrationAccessTokens.ReadAsync(db, secrets, connection, cancellationToken);
        if (token is null) return await FailAsync(integration, runId, AuthorizationFailed, null, cancellationToken);

        var kind = CursorKind(integration.Id);
        var cursorRow = await db.IntegrationSyncCursors
            .FirstOrDefaultAsync(c => c.ConnectionId == connection.Id && c.ResourceKind == kind, cancellationToken);
        var cursor = Parse(cursorRow);
        var restarted = false;

        while (true)
        {
            var read = await provider.ListEventsAsync(connection.Provider, token, integration.ExternalCalendarId!, cursor, cancellationToken);
            if (read.CursorExpired && !restarted)
            {
                // The provider no longer honors the change token: read the calendar again from the beginning.
                restarted = true;
                cursor = null;
                if (cursorRow is not null)
                {
                    db.IntegrationSyncCursors.Remove(cursorRow);
                    cursorRow = null;
                }
                continue;
            }

            if (!read.Succeeded) return await FailFromAsync(integration, runId, read, cancellationToken);

            var page = read.Value!;
            await ReconcileAsync(integration, page.Events, runId, cancellationToken);

            var next = page.NextPageToken is not null
                ? new ProviderEventCursor(page.NextPageToken, cursor?.SyncToken)
                : new ProviderEventCursor(null, page.NextSyncToken);
            var serialized = Serialize(next);
            var now = clock.UtcNow;
            if (serialized is null)
            {
                if (cursorRow is not null) db.IntegrationSyncCursors.Remove(cursorRow);
                cursorRow = null;
            }
            else if (cursorRow is null)
            {
                cursorRow = IntegrationSyncCursor.Create(connection.Id, kind, SyncCursorValue.Create(serialized), now);
                db.IntegrationSyncCursors.Add(cursorRow);
            }
            else
            {
                cursorRow.UpdateCursor(SyncCursorValue.Create(serialized), now);
            }

            // The page and the position commit together; the position is never ahead of what is stored.
            await db.SaveChangesAsync(cancellationToken);

            if (page.NextPageToken is null) break;
            cursor = next;
        }

        integration.CompleteSync(runId, integration.EventLinks.Count(l => l.ProviderDeletedAt is null), clock.UtcNow);
        await db.SaveChangesAsync(cancellationToken);
        return CalendarSyncOutcome.Completed;
    }

    private async Task ReconcileAsync(
        CalendarIntegration integration, IReadOnlyList<ProviderCalendarEvent> page, Guid runId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var ids = page.Select(e => e.ExternalEventId).Distinct().ToList();
        var known = await db.CalendarEvents
            .Where(e => e.IntegrationId == integration.Id && ids.Contains(e.ExternalEventId))
            .ToDictionaryAsync(e => e.ExternalEventId, StringComparer.Ordinal, cancellationToken);

        foreach (var item in page)
        {
            // A removed event carries no item identity: it is found by the link it was mapped through.
            if (item.Deleted)
            {
                var gone = integration.EventLinks.SingleOrDefault(l => l.ExternalEventId == item.ExternalEventId);
                if (gone is not null && integration.MarkEventProviderDeleted(item.ExternalEventId, now))
                {
                    var goneKind = known.TryGetValue(item.ExternalEventId, out var mapped)
                        ? mapped.Target.Kind
                        : ResourceKind.Create("work-management.board-item");
                    events.Add(CalendarFacts.Deleted(
                        integration, item.ExternalEventId, ResourceRef.Create(goneKind, gone.InternalEventId, integration.WorkspaceId), now, runId));
                }
                continue;
            }

            if (item.ItemId is not { } itemId || itemId == Guid.Empty
                || item.ItemKind is null || !CalendarWebhookProcessingUseCase.SupportedResourceKinds.Contains(item.ItemKind)
                || !ResourceKind.TryCreate(item.ItemKind, out var itemKind))
            {
                continue;
            }

            var target = ResourceRef.Create(itemKind, itemId, integration.WorkspaceId);
            var link = integration.EventLinks.SingleOrDefault(l => l.ExternalEventId == item.ExternalEventId);
            var itemLink = integration.EventLinks.SingleOrDefault(l => l.InternalEventId == itemId);

            // A link names one event and one item. An event or an item that is already linked to something else is skipped.
            if (link is null ? itemLink is not null : link.InternalEventId != itemId) continue;

            var fingerprint = CalendarSyncFingerprint.Create(item.Title, item.DueDate);
            if (link is null)
            {
                integration.LinkEvent(itemId, item.ExternalEventId, item.ETag);
                db.CalendarEvents.Add(CalendarEvent.Create(integration.Id, item.ExternalEventId, target, fingerprint));
                if (integration.SyncDirection == CalendarSyncDirection.Pull)
                    events.Add(CalendarFacts.Changed(integration, item.ExternalEventId, target, item.Title, item.DueDate, fingerprint, now, runId));
                continue;
            }

            link.ClearProviderDeleted();
            if (item.ETag is not null && item.ETag == link.ETag) continue;
            link.UpdateETag(item.ETag);

            if (!known.TryGetValue(item.ExternalEventId, out var held))
            {
                db.CalendarEvents.Add(CalendarEvent.Create(integration.Id, item.ExternalEventId, target, fingerprint));
                continue;
            }

            // Identical content is not a conflict.
            if (held.SyncHash.Equals(fingerprint))
            {
                link.ClearConflict();
                continue;
            }

            if (integration.SyncDirection == CalendarSyncDirection.Pull)
            {
                held.UpdateSyncHash(fingerprint);
                link.ClearConflict();
                events.Add(CalendarFacts.Changed(integration, item.ExternalEventId, target, item.Title, item.DueDate, fingerprint, now, runId));
            }
            else
            {
                // Notrelix is the source of truth for the dates and titles of its items: the held value stays, the difference is recorded.
                integration.RecordEventConflict(item.ExternalEventId, item.Title, item.DueDate, now);
            }
        }
    }

    private async Task<CalendarSyncOutcome> FailFromAsync(
        CalendarIntegration integration, Guid runId, ProviderCalendarResult<ProviderEventPage> read, CancellationToken cancellationToken)
    {
        return read.Outcome switch
        {
            ProviderOutcome.AuthorizationFailed => await FailAsync(integration, runId, AuthorizationFailed, null, cancellationToken),
            ProviderOutcome.RateLimited => await FailAsync(
                integration, runId, RateLimited, clock.UtcNow + (read.RetryAfter ?? DefaultRetryAfter), cancellationToken),
            ProviderOutcome.Terminal => await FailAsync(integration, runId, ProviderRejected, null, cancellationToken),
            _ => await FailAsync(integration, runId, ProviderUnavailable, null, cancellationToken),
        };
    }

    private async Task<CalendarSyncOutcome> FailAsync(
        CalendarIntegration integration, Guid runId, string code, DateTimeOffset? retryAfter, CancellationToken cancellationToken)
    {
        // What was reconciled before the failure is kept and its position saved; the next run continues from there.
        integration.FailSync(runId, code, retryAfter);
        await db.SaveChangesAsync(cancellationToken);
        return CalendarSyncOutcome.Failed;
    }

    private static ProviderEventCursor? Parse(IntegrationSyncCursor? row)
    {
        if (row is null) return null;
        try
        {
            using var document = JsonDocument.Parse(row.Cursor.Value);
            var root = document.RootElement;
            var page = root.TryGetProperty("p", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            var sync = root.TryGetProperty("s", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            return page is null && sync is null ? null : new ProviderEventCursor(page, sync);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // shortcut: an over-long position is dropped, so the next run reads the calendar again; revisit if a provider issues larger tokens.
    private static string? Serialize(ProviderEventCursor cursor)
    {
        if (cursor.PageToken is null && cursor.SyncToken is null) return null;
        var text = JsonSerializer.Serialize(new { p = cursor.PageToken, s = cursor.SyncToken });
        return text.Length <= MaxCursorLength ? text : null;
    }
}
