namespace Notrelix.Application.Events.Automation;

/// <summary>
/// A run of an Automation rule changed state (queued, started, succeeded, failed, cancelled or skipped). It carries identifiers
/// only; the consumer turns it into a notify-only frame on the Board stream of the rule's Board, and viewers read the run
/// log again over REST. Change is one of <c>started</c>, <c>step-updated</c>, <c>completed</c>, <c>failed</c>.
/// </summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("automation.execution-changed", Version = 1)]
public sealed record AutomationExecutionChangedV1(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid ExecutionId,
    Guid RuleId,
    string Change,
    Guid CorrelationId,
    Guid? ActorUserId = null,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "automation.execution-changed",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: ActorUserId,
    causationId: CausationId,
    occurredAt: OccurredAt
);
