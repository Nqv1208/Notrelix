namespace Notrelix.Domain.Collaboration.Comments.Events;

[EventName("collaboration.comment-deleted")]
public sealed record CommentDeletedDomainEvent(
    Guid AccountId,
    Guid WorkspaceId,
    Guid CommentId,
    Guid DeletedBy,
    DateTimeOffset OccurredAt,
    ResourceRef? Target = null
) : WorkspaceScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
