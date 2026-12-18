namespace Notrelix.Application.Events.Integrations;

/// <summary>
/// Durable intent to run one calendar sync (UC-INT-H04). Written to the outbox with the request that started the run, so a run
/// is never lost; the consumer reads the binding's run state and the provider under the workspace tenant. The run identity makes a
/// redelivery of the message the same run. Nothing secret travels in the message.
/// </summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("integrations.calendar-sync-requested", Version = 1)]
public sealed record CalendarSyncRequestedV1(
    Guid EventId,
    Guid IntegrationId,
    Guid RunId,
    Guid AccountIdValue,
    Guid WorkspaceIdValue,
    DateTimeOffset OccurredAt,
    Guid CorrelationId,
    Guid? ActorUserIdValue = null,
    Guid? SourceEventId = null,
    Guid? CausationId = null)
    : IntegrationEvent(
        EventId,
        "integrations.calendar-sync-requested",
        1,
        CorrelationId,
        SourceEventId,
        AccountIdValue,
        WorkspaceIdValue,
        actorUserId: ActorUserIdValue,
        causationId: CausationId,
        occurredAt: OccurredAt);
