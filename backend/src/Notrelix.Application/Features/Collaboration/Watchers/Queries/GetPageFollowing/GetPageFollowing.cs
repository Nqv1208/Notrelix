using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Public.Watchers;
using Notrelix.Application.Features.Collaboration.Watchers.Commands.FollowPage;
using Notrelix.Application.Features.Collaboration.Watchers.Queries.GetBoardItemFollowing;

namespace Notrelix.Application.Features.Collaboration.Watchers.Queries.GetPageFollowing;

/// <summary>Whether the caller follows the Page, and everyone who does (UC-COL-B17); the same shape as an Item's.</summary>
public record GetPageFollowingQuery(Guid PageId)
    : IQuery<Result<BoardItemFollowingDto>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create(FollowPageCommand.PageKind), PageId);
}

public class GetPageFollowingQueryHandler : IRequestHandler<GetPageFollowingQuery, Result<BoardItemFollowingDto>>
{
    private readonly IResourceFollowers _followers;
    private readonly IActorLookupService _actors;
    private readonly ICurrentRequestContext _requestContext;

    public GetPageFollowingQueryHandler(IResourceFollowers followers, IActorLookupService actors, ICurrentRequestContext requestContext)
    {
        _followers = followers;
        _actors = actors;
        _requestContext = requestContext;
    }

    public async Task<Result<BoardItemFollowingDto>> Handle(GetPageFollowingQuery request, CancellationToken ct)
    {
        var followerIds = await _followers.FollowerIdsAsync(FollowPageCommand.PageKind, request.PageId, ct);
        var names = (await _actors.FindManyAsync(followerIds, ct)).ToDictionary(actor => actor.UserId, actor => actor.Name);
        var followers = followerIds
            .Select(id => new BoardItemFollowerDto(id, names.GetValueOrDefault(id, "")))
            .OrderBy(follower => follower.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(follower => follower.UserId)
            .ToList();
        return Result<BoardItemFollowingDto>.Success(
            new BoardItemFollowingDto(followerIds.Contains(_requestContext.UserId), followers));
    }
}
