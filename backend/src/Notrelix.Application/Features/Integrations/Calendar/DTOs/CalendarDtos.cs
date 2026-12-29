namespace Notrelix.Application.Features.Integrations.Calendar.DTOs;

/// <summary>One provider calendar the picker offers.</summary>
public record ProviderCalendarDto(string Id, string Name, bool Primary);

/// <summary>
/// One event whose provider copy differs from the value Notrelix holds. Notrelix keeps its value; this is what the provider holds.
/// The provider title is plain text.
/// </summary>
public record CalendarConflictDto(
    Guid LinkId,
    Guid ItemId,
    string ItemKind,
    string ExternalEventId,
    string? ProviderTitle,
    DateTime? ProviderDueDate,
    DateTimeOffset DetectedAt
);

/// <summary>
/// One calendar binding and its sync health. `SyncStatus` is one of idle, syncing, failed or rate-limited; `SyncErrorCode` is a
/// short code (never provider text); `RetryAfter` is set while the provider asks to wait. The DTO carries no token, no secret
/// reference and no webhook path.
/// </summary>
public record CalendarIntegrationDto(
    Guid Id,
    Guid ConnectionId,
    string Provider,
    string? CalendarId,
    string SyncDirection,
    bool IsActive,
    string SyncStatus,
    DateTimeOffset? LastSyncedAt,
    int LinkedEventCount,
    string? SyncErrorCode,
    DateTimeOffset? RetryAfter,
    IReadOnlyList<CalendarConflictDto> Conflicts,
    long Version
);

/// <summary>
/// How one binding stands to an item: `Linked` when it holds the item (the link is kept after the provider removes the event, shown
/// as `ProviderDeleted`), and the conflict while the provider copy differs from what Notrelix holds. A binding that does not hold the
/// item is listed too when it can take it (Push or Both), so the item can be added to it. Read by those who manage integrations.
/// </summary>
public record CalendarItemLinkDto(
    Guid IntegrationId,
    string Provider,
    string? CalendarId,
    string SyncDirection,
    bool Linked,
    bool ProviderDeleted,
    CalendarConflictDto? Conflict
);

/// <summary>What starting a sync answers: the run that holds the binding (a repeat press answers the same run).</summary>
public record CalendarSyncRunDto(Guid IntegrationId, Guid? RunId, string SyncStatus, DateTimeOffset? StartedAt);

public record CalendarEventDto(
    Guid Id,
    Guid IntegrationId,
    string ExternalEventId,
    string ResourceKind,
    Guid ResourceId,
    DateTime SyncedAt
);

public static class CalendarIntegrationMapper
{
    public static string StatusOf(CalendarIntegration integration, DateTimeOffset now) => integration.SyncStatus switch
    {
        Notrelix.Domain.Integrations.Sync.SyncStatus.InProgress => "syncing",
        Notrelix.Domain.Integrations.Sync.SyncStatus.Failed when integration.SyncRetryAfter > now => "rate-limited",
        Notrelix.Domain.Integrations.Sync.SyncStatus.Failed => "failed",
        _ => "idle",
    };

    public static CalendarConflictDto ConflictOf(CalendarEventLink l) => new(
        l.Id, l.InternalEventId, "work-management.board-item", l.ExternalEventId,
        l.ConflictProviderTitle, l.ConflictProviderDueDate, l.ConflictDetectedAt!.Value);

    public static CalendarIntegrationDto ToDto(CalendarIntegration integration, DateTimeOffset now) => new(
        integration.Id,
        integration.ConnectionId,
        integration.Provider.ToString(),
        integration.ExternalCalendarId,
        integration.SyncDirection.ToString(),
        integration.IsActive,
        StatusOf(integration, now),
        integration.LastSyncedAt,
        integration.EventLinks.Count(l => l.ProviderDeletedAt is null),
        integration.SyncStatus == Notrelix.Domain.Integrations.Sync.SyncStatus.Failed ? integration.LastSyncErrorCode : null,
        integration.SyncRetryAfter > now ? integration.SyncRetryAfter : null,
        integration.EventLinks
            .Where(l => l.ConflictDetectedAt is not null)
            .OrderBy(l => l.ConflictDetectedAt)
            .Select(ConflictOf)
            .ToList(),
        integration.Version);
}
