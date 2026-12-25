namespace Notrelix.Domain.Integrations.Calendar.Events;

/// <summary>A sync run started or failed. A run that ended well is <see cref="CalendarSyncedDomainEvent"/>.</summary>
[EventName("integrations.calendar-sync-state-changed")]
public sealed record CalendarSyncStateChangedDomainEvent(
    Guid AccountId,
    Guid WorkspaceId,
    Guid IntegrationId,
    DateTimeOffset OccurredAt
) : WorkspaceScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
