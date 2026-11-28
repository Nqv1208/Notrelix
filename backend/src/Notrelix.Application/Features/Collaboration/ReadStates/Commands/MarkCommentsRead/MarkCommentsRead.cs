using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Domain.Collaboration.ReadStates;

namespace Notrelix.Application.Features.Collaboration.ReadStates.Commands.MarkCommentsRead;

/// <summary>
/// The person has read a target's comments up to one of them (UC-COL-G14). The boundary only moves forward, so a
/// late or repeated call never brings back comments already read; it is the person's own state, so a repeat with
/// the same key is the same no-op.
/// </summary>
[IdempotencyOperation("collaboration.read-states.mark-comments-read.v1")]
public record MarkCommentsReadCommand(ResourceKind ResourceKind, Guid ResourceId, Guid UpToCommentId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public static MarkCommentsReadCommand ForBoardItem(Guid boardItemId, Guid upToCommentId) =>
        new(ResourceKind.Create(CommentReadTargets.BoardItemKind), boardItemId, upToCommentId);

    public static MarkCommentsReadCommand ForPage(Guid pageId, Guid upToCommentId) =>
        new(ResourceKind.Create(CommentReadTargets.PageKind), pageId, upToCommentId);

    public PermissionAction Action => ResourceKind.Value == CommentReadTargets.PageKind ? PermissionAction.ViewPage : PermissionAction.ViewBoard;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind, ResourceId);
}

public class MarkCommentsReadCommandValidator : AbstractValidator<MarkCommentsReadCommand>
{
    public MarkCommentsReadCommandValidator()
    {
        RuleFor(x => x.ResourceKind).Must(CommentReadTargets.IsSupported).WithMessage("Read state is kept for items and pages only.");
        RuleFor(x => x.ResourceId).NotEmpty();
        RuleFor(x => x.UpToCommentId).NotEmpty();
    }
}

public class MarkCommentsReadCommandHandler : IRequestHandler<MarkCommentsReadCommand, Result>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly IWatcherWriteLock _lock;

    public MarkCommentsReadCommandHandler(
        ICollaborationDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider clock, IWatcherWriteLock writeLock)
    {
        _context = context;
        _requestContext = requestContext;
        _clock = clock;
        _lock = writeLock;
    }

    public async Task<Result> Handle(MarkCommentsReadCommand request, CancellationToken ct)
    {
        var workspaceId = _requestContext.RequireWorkspaceId();
        var userId = _requestContext.UserId;
        var target = ResourceRef.Create(request.ResourceKind, request.ResourceId, workspaceId);

        // The comment must sit on the authorized target: an id cannot move the boundary of another one.
        var comment = await _context.Comments.AsNoTracking()
            .Where(c => c.Id == request.UpToCommentId && c.Target.Kind == request.ResourceKind && c.Target.ResourceId == request.ResourceId)
            .Select(c => new { c.Id, c.CreatedAt })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(Comment), request.UpToCommentId);

        // One row per person and target: concurrent marks serialize here, then the read below sees the committed row.
        await _lock.AcquireAsync(userId, target, ct);

        var kind = request.ResourceKind.ToString();
        var state = await _context.ResourceReadStates
            .FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId && s.UserId == userId && s.ResourceKind == kind && s.ResourceId == request.ResourceId, ct);
        var now = _clock.UtcNow;
        if (state is null)
        {
            state = ResourceReadState.Create(_requestContext.RequireAccountId(), workspaceId, userId, target, now);
            _context.ResourceReadStates.Add(state);
        }

        state.AdvanceTo(comment.Id, comment.CreatedAt, now);
        return Result.Success();
    }
}
