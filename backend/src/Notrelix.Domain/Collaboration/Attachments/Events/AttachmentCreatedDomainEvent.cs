namespace Notrelix.Domain.Collaboration.Attachments.Events;

[EventName("collaboration.attachment-created")]
public sealed record AttachmentCreatedDomainEvent(
    Guid AccountId,
    Guid WorkspaceId,
    Guid AttachmentId,
    ResourceRef Target,
    DateTimeOffset OccurredAt,
    Guid? CreatedBy = null
) : WorkspaceScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
