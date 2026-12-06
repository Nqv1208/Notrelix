using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Comments.Ports;
using Notrelix.Application.Features.Collaboration.Comments.Services;

namespace Notrelix.Application.Features.Collaboration.Comments.Commands.RestoreComment;

/// <summary>
/// Brings a deleted comment back (UC-COL-F07). The author may undo their own delete for a few minutes; a moderator of the
/// target (owner decision 2026-12-06) may bring back any comment. A person who did not delete it themselves, and a
/// comment a moderator removed, stay out of the author's reach.
/// </summary>
public record RestoreCommentCommand(Guid CommentId) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    // A coarse workspace-member gate: who may restore is decided in the handler from the comment and its target.
    public PermissionAction Action => PermissionAction.ViewBoard;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("collaboration.comment"), CommentId);
}

public class RestoreCommentCommandHandler : IRequestHandler<RestoreCommentCommand, Result>
{
    /// <summary>How long after deleting the author may still undo it (the web offers Undo for 10 seconds).</summary>
    public static readonly TimeSpan AuthorUndoWindow = TimeSpan.FromMinutes(10);

    private readonly ICommentTombstoneReader _deleted;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ICommentTargetAccess _access;
    private readonly IAuditService _audit;

    public RestoreCommentCommandHandler(ICommentTombstoneReader deleted, ICurrentUser currentUser, IDateTimeProvider dateTimeProvider, ICommentTargetAccess access, IAuditService audit)
    {
        _deleted = deleted;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider;
        _access = access;
        _audit = audit;
    }

    public async Task<Result> Handle(RestoreCommentCommand request, CancellationToken ct)
    {
        var comment = await _deleted.FindDeletedAsync(request.CommentId, ct)
            ?? throw CommentAccessRules.NotFound(request.CommentId);
        var actor = _currentUser.UserId;
        var now = _dateTimeProvider.UtcNow;

        // No view of the target is the same NotFound as a missing comment; then the right to restore is decided.
        if (!await _access.HasAsync(comment.Target, CommentTargetRight.View, ct)) throw CommentAccessRules.NotFound(comment.Id);
        var undoOwn = comment.CreatedBy == actor && comment.DeletedBy == actor && now - comment.DeletedAt <= AuthorUndoWindow;
        if (!undoOwn && !await _access.HasAsync(comment.Target, CommentTargetRight.Moderate, ct))
        {
            throw new ForbiddenException("Only a moderator, or the author within a few minutes of deleting it, can bring this comment back.", CommentAccessRules.AuthorOnlyCode);
        }

        comment.Restore(actor, now);
        if (comment.CreatedBy is { } author && author != actor)
        {
            await CommentModerationAudit.RecordAsync(_audit, CommentModerationAudit.Restored, comment, actor, author, ct);
        }

        return Result.Success();
    }
}
