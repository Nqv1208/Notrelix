using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Watchers.Commands.FollowPage;

namespace Notrelix.Application.Features.Collaboration.Watchers.Commands.UnfollowPage;

/// <summary>The caller stops following a Page; not following it already is the same as having stopped (UC-COL-B17).</summary>
[IdempotencyOperation("collaboration.watchers.unfollow-page.v1")]
public record UnfollowPageCommand(Guid PageId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create(FollowPageCommand.PageKind), PageId);
}

public class UnfollowPageCommandHandler : IRequestHandler<UnfollowPageCommand, Result>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _timeProvider;

    public UnfollowPageCommandHandler(ICollaborationDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider timeProvider)
    {
        _context = context;
        _requestContext = requestContext;
        _timeProvider = timeProvider;
    }

    public async Task<Result> Handle(UnfollowPageCommand request, CancellationToken ct)
    {
        var userId = _requestContext.UserId;
        var kind = ResourceKind.Create(FollowPageCommand.PageKind);

        var watchers = await _context.ResourceWatchers
            .Where(w => w.UserId == userId && w.Target.Kind == kind && w.Target.ResourceId == request.PageId)
            .ToListAsync(ct);
        foreach (var watcher in watchers)
        {
            watcher.Unwatch(userId, _timeProvider.UtcNow);
            _context.ResourceWatchers.Remove(watcher);
        }

        return Result.Success();
    }
}

public class UnfollowPageCommandValidator : AbstractValidator<UnfollowPageCommand>
{
    public UnfollowPageCommandValidator() => RuleFor(x => x.PageId).NotEmpty();
}
