namespace Notrelix.Application.Events.Collaboration;

/// <summary>A resolved comment thread was reopened (UC-COL-D10). A fact, not the content: consumers read what they need through Collaboration.</summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("comment.reopened", Version = 1)]
public sealed record CommentReopenedIntegrationEvent(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid CommentId,
    string TargetType,
    Guid TargetId,
    Guid CorrelationId,
    Guid? ActorUserId = null,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "comment.reopened",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: ActorUserId,
    causationId: CausationId,
    occurredAt: OccurredAt
);
