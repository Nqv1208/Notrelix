namespace Notrelix.Application.Events.Collaboration;

/// <summary>A file was attached to an item, a page or a comment (UC-COL-D10). A fact, not the content: consumers read what they need through Collaboration.</summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("attachment.added", Version = 1)]
public sealed record AttachmentAddedIntegrationEvent(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid AttachmentId,
    string TargetType,
    Guid TargetId,
    Guid CorrelationId,
    Guid? ActorUserId = null,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "attachment.added",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: ActorUserId,
    causationId: CausationId,
    occurredAt: OccurredAt
);
