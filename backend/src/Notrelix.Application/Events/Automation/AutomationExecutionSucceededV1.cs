namespace Notrelix.Application.Events.Automation;

/// <summary>A run of an Automation rule finished well. It happens at most once per execution.</summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("automation.execution-succeeded", Version = 1)]
public sealed record AutomationExecutionSucceededV1(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid ExecutionId,
    Guid CorrelationId,
    Guid? ActorUserId = null,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "automation.execution-succeeded",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: ActorUserId,
    causationId: CausationId,
    occurredAt: OccurredAt
);
