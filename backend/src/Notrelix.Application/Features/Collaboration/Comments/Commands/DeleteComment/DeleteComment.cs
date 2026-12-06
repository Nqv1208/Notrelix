using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Comments.Services;

namespace Notrelix.Application.Features.Collaboration.Comments.Commands.DeleteComment;

public record DeleteCommentCommand(Guid CommentId, long ExpectedVersion) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IExpectedVersionRequest
{
    // A coarse workspace-member gate: the author, or a moderator of the target, is decided in the handler from its target.
    public PermissionAction Action => PermissionAction.ViewBoard;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("collaboration.comment"), CommentId);
}

public class DeleteCommentCommandHandler : IRequestHandler<DeleteCommentCommand, Result>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ICommentTargetAccess _access;
    private readonly IAuditService _audit;
    private readonly IBoardRealtimeNotifier? _realtime;
    public DeleteCommentCommandHandler(ICollaborationDbContext context, ICurrentUser currentUser, IDateTimeProvider dateTimeProvider, ICommentTargetAccess access, IAuditService audit, IBoardRealtimeNotifier? realtime = null)
    {
        _audit = audit;
        _realtime = realtime;
        _context = context;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider;
        _access = access;
    }

    public async Task<Result> Handle(DeleteCommentCommand request, CancellationToken ct)
    {
        var response = await HandleCore(request, ct);
        if (_realtime is not null) await _realtime.NotifyAsync(request, response, ct);
        return response;
    }

    private async Task<Result> HandleCore(DeleteCommentCommand request, CancellationToken ct)
    {
        var comment = await _context.Comments.FirstOrDefaultAsync(c => c.Id == request.CommentId, ct);
        if (comment is null) throw CommentAccessRules.NotFound(request.CommentId);
        await CommentAccessRules.RequireAuthorOrModeratorAsync(comment, _currentUser.UserId, _access, ct);
        comment.Delete(_currentUser.UserId, _dateTimeProvider.UtcNow);
        // A moderator removing another person's comment is audited with the moderator as actor and the author named;
        // the comment text is never part of the fact (owner decision 2026-12-06).
        if (comment.CreatedBy is { } author && author != _currentUser.UserId)
        {
            await CommentModerationAudit.RecordAsync(_audit, CommentModerationAudit.Deleted, comment, _currentUser.UserId, author, ct);
        }

        return Result.Success();
    }
}
