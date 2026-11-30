namespace Notrelix.Application.Events.Collaboration;

/// <summary>A person withdrew a reaction (UC-COL-D10). A fact, not the content: consumers read what they need through Collaboration.</summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("reaction.removed", Version = 1)]
public sealed record ReactionRemovedIntegrationEvent(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid ReactionId,
    string TargetType,
    Guid TargetId,
    string Emoji,
    Guid CorrelationId,
    Guid? ActorUserId = null,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "reaction.removed",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: ActorUserId,
    causationId: CausationId,
    occurredAt: OccurredAt
);
