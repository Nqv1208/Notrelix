using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Domain.Collaboration.Watchers;

namespace Notrelix.Application.Features.Collaboration.Watchers.Commands.FollowPage;

/// <summary>
/// The caller follows a Page they can read (UC-COL-B17): they are told of new comments on it (UC-COL-D12).
/// Following twice is the same as following once; a page the caller cannot read is NotFound.
/// </summary>
[IdempotencyOperation("collaboration.watchers.follow-page.v1")]
public record FollowPageCommand(Guid PageId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public const string PageKind = "documents.page";

    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create(PageKind), PageId);
}

public class FollowPageCommandHandler : IRequestHandler<FollowPageCommand, Result>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _timeProvider;
    private readonly IWatcherWriteLock _watcherLock;

    public FollowPageCommandHandler(
        ICollaborationDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider timeProvider,
        IWatcherWriteLock watcherLock)
    {
        _context = context;
        _requestContext = requestContext;
        _timeProvider = timeProvider;
        _watcherLock = watcherLock;
    }

    public async Task<Result> Handle(FollowPageCommand request, CancellationToken ct)
    {
        var userId = _requestContext.UserId;
        var kind = ResourceKind.Create(FollowPageCommand.PageKind);

        // Concurrent follows of one page by one person serialize here, so a racing duplicate is a no-op (as for items).
        await _watcherLock.AcquireAsync(userId, ResourceRef.Create(kind, request.PageId), ct);

        var already = await _context.ResourceWatchers
            .AnyAsync(w => w.UserId == userId && w.Target.Kind == kind && w.Target.ResourceId == request.PageId, ct);
        if (already) return Result.Success();

        var workspaceId = _requestContext.RequireWorkspaceId();
        _context.ResourceWatchers.Add(ResourceWatcher.Create(
            _requestContext.RequireAccountId(),
            workspaceId,
            ResourceRef.Create(kind, request.PageId, workspaceId),
            userId,
            userId,
            _timeProvider.UtcNow));
        return Result.Success();
    }
}

public class FollowPageCommandValidator : AbstractValidator<FollowPageCommand>
{
    public FollowPageCommandValidator() => RuleFor(x => x.PageId).NotEmpty();
}
