using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;

namespace Notrelix.Application.Features.Collaboration.ReadStates.Queries.GetCommentReadState;

/// <summary>
/// The caller's read boundary on a target and the comments after it (UC-COL-G14, L17): live comments by someone
/// else, created after the boundary. Without a boundary every such comment is unread.
/// </summary>
public record GetCommentReadStateQuery(ResourceKind ResourceKind, Guid ResourceId)
    : IQuery<Result<CommentReadStateDto>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    public static GetCommentReadStateQuery ForBoardItem(Guid boardItemId) =>
        new(ResourceKind.Create(CommentReadTargets.BoardItemKind), boardItemId);

    public static GetCommentReadStateQuery ForPage(Guid pageId) =>
        new(ResourceKind.Create(CommentReadTargets.PageKind), pageId);

    public PermissionAction Action => ResourceKind.Value == CommentReadTargets.PageKind ? PermissionAction.ViewPage : PermissionAction.ViewBoard;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind, ResourceId);
}

public class GetCommentReadStateQueryValidator : AbstractValidator<GetCommentReadStateQuery>
{
    public GetCommentReadStateQueryValidator()
    {
        RuleFor(x => x.ResourceKind).Must(CommentReadTargets.IsSupported).WithMessage("Read state is kept for items and pages only.");
        RuleFor(x => x.ResourceId).NotEmpty();
    }
}

public class GetCommentReadStateQueryHandler : IRequestHandler<GetCommentReadStateQuery, Result<CommentReadStateDto>>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;

    public GetCommentReadStateQueryHandler(ICollaborationDbContext context, ICurrentRequestContext requestContext)
    {
        _context = context;
        _requestContext = requestContext;
    }

    public async Task<Result<CommentReadStateDto>> Handle(GetCommentReadStateQuery request, CancellationToken ct)
    {
        var workspaceId = _requestContext.RequireWorkspaceId();
        var userId = _requestContext.UserId;
        var kind = request.ResourceKind.ToString();

        var state = await _context.ResourceReadStates.AsNoTracking()
            .Where(s => s.WorkspaceId == workspaceId && s.UserId == userId && s.ResourceKind == kind && s.ResourceId == request.ResourceId)
            .Select(s => new { s.LastReadCommentId, s.LastReadAt })
            .FirstOrDefaultAsync(ct);

        var after = _context.Comments.AsNoTracking()
            .Where(c => c.Target.Kind == request.ResourceKind && c.Target.ResourceId == request.ResourceId
                        && c.DeletedAt == null && c.CreatedBy != userId);
        if (state?.LastReadAt is { } boundary) after = after.Where(c => c.CreatedAt > boundary);

        var unread = await after.CountAsync(ct);
        return Result<CommentReadStateDto>.Success(new CommentReadStateDto(state?.LastReadCommentId, state?.LastReadAt, unread));
    }
}
