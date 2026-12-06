namespace Notrelix.Application.Features.Collaboration.Comments.Services;

/// <summary>
/// The audit fact of a moderator acting on another person's comment: the moderator is the actor, the original author is
/// named, the target is the comment. It never carries the comment text. Written in the request transaction of the command.
/// </summary>
public static class CommentModerationAudit
{
    public const string Deleted = "ModerateDeleteComment";
    public const string Restored = "ModerateRestoreComment";

    public static Task RecordAsync(IAuditService audit, string action, Comment comment, Guid actorId, Guid authorId, CancellationToken ct) =>
        audit.RecordAsync(
            comment.WorkspaceId,
            actorId,
            action,
            ResourceRef.Create(ResourceKind.Create("collaboration.comment"), comment.Id, comment.WorkspaceId),
            AuditMetadata.Create(),
            AuditSeverity.Info,
            cancellationToken: ct,
            change: new AuditChange("User", authorId, null, new { commentId = comment.Id, target = comment.Target.Kind.ToString(), targetId = comment.Target.ResourceId }));
}
