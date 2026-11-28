using Notrelix.API.Extensions;
using Notrelix.Application.Features.Collaboration.Watchers.Commands.FollowPage;
using Notrelix.Application.Features.Collaboration.Watchers.Commands.UnfollowPage;
using Notrelix.Application.Features.Collaboration.Watchers.Queries.GetBoardItemFollowing;
using Notrelix.Application.Features.Collaboration.Watchers.Queries.GetPageFollowing;

namespace Notrelix.API.Endpoints.Collaboration.Watchers;

/// <summary>UC-COL-B17: follow a Page to be told of its new comments; a page the caller cannot read is NotFound.</summary>
public static class MapPageWatcherEndpoints
{
    public static IEndpointRouteBuilder MapPageWatchersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/pages/{pageId:guid}/following")
            .WithTags("Collaboration.Watchers")
            .WithOpenApi();

        group.MapResourceGet("/", GetAsync)
            .WithName("Collaboration.Watchers.GetPageFollowing")
            .WithSummary("Whether the caller follows a page, and who does")
            .Produces<BoardItemFollowingDto>(StatusCodes.Status200OK, "application/json");
        group.MapResourcePut("/", FollowAsync)
            .WithIdempotencyKey()
            .WithName("Collaboration.Watchers.FollowPage")
            .WithSummary("Follow a page");
        group.MapResourceDelete("/", UnfollowAsync)
            .WithIdempotencyKey()
            .WithName("Collaboration.Watchers.UnfollowPage")
            .WithSummary("Stop following a page");

        return app;
    }

    private static async Task<IResult> GetAsync(Guid pageId, ISender sender) =>
        (await sender.Send(new GetPageFollowingQuery(pageId))).ToApiResult();

    private static async Task<IResult> FollowAsync(Guid pageId, ISender sender) =>
        (await sender.Send(new FollowPageCommand(pageId))).ToNoContentResult();

    private static async Task<IResult> UnfollowAsync(Guid pageId, ISender sender) =>
        (await sender.Send(new UnfollowPageCommand(pageId))).ToNoContentResult();
}
