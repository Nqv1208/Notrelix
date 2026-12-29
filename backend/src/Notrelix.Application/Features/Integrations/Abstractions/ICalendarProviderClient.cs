using Notrelix.Application.Features.Integrations.Connections;

namespace Notrelix.Application.Features.Integrations.Abstractions;

/// <summary>One calendar of the provider account, as the picker lists it. Names are plain text.</summary>
public sealed record ProviderCalendar(string Id, string Name, bool Primary);

/// <summary>
/// One provider event, mapped to what Notrelix keeps and nothing else: the title and the date as plain text and value, the
/// provider's revision (etag), whether it was removed, and the Notrelix item the event was created for (carried in the event's
/// private properties). An event with no Notrelix item is not one Notrelix maps.
/// </summary>
public sealed record ProviderCalendarEvent(
    string ExternalEventId,
    string? ETag,
    bool Deleted,
    string? Title,
    DateTime? DueDate,
    string? ItemKind,
    Guid? ItemId);

/// <summary>The Notrelix value to write as an all-day event on the due date; `ExternalEventId` is null to make the event, set to change it.</summary>
public sealed record ProviderEventUpsert(string? ExternalEventId, string Title, DateTime DueDate, string ItemKind, Guid ItemId);

/// <summary>What the provider holds after a write: the event id, its revision and the title and day as it stored them (plain text, UTC day).</summary>
public sealed record ProviderEventWritten(string ExternalEventId, string? ETag, string? Title, DateTime? DueDate);

/// <summary>Where the next read continues: a page of a read in progress, or the provider's change token of a finished one.</summary>
public sealed record ProviderEventCursor(string? PageToken, string? SyncToken);

public sealed record ProviderEventPage(IReadOnlyList<ProviderCalendarEvent> Events, string? NextPageToken, string? NextSyncToken);

/// <summary>
/// What a provider read came to. `Outcome` is the closed set every adapter uses; `Value` is set only on Success. `RetryAfter` is
/// the wait the provider asked for. `CursorExpired` says the change token is no longer valid (the read starts again from the beginning).
/// The result never carries the provider's raw text, a token or a response body.
/// </summary>
public sealed record ProviderCalendarResult<T>(ProviderOutcome Outcome, T? Value = default, TimeSpan? RetryAfter = null, bool CursorExpired = false)
{
    public bool Succeeded => Outcome == ProviderOutcome.Success;
}

/// <summary>
/// The Integrations provider port for calendars. Application code reads a calendar through this port only; an adapter holds the
/// provider's address, paging and error codes. Tests use a fake.
/// </summary>
public interface ICalendarProviderClient
{
    Task<ProviderCalendarResult<IReadOnlyList<ProviderCalendar>>> ListCalendarsAsync(
        IntegrationProvider provider, string accessToken, CancellationToken cancellationToken);

    Task<ProviderCalendarResult<ProviderEventPage>> ListEventsAsync(
        IntegrationProvider provider, string accessToken, string calendarId, ProviderEventCursor? cursor, CancellationToken cancellationToken);

    /// <summary>Writes the Notrelix value of one item to the provider calendar: makes the event, or changes the one named.</summary>
    Task<ProviderCalendarResult<ProviderEventWritten>> PutEventAsync(
        IntegrationProvider provider, string accessToken, string calendarId, ProviderEventUpsert upsert, CancellationToken cancellationToken);
}
