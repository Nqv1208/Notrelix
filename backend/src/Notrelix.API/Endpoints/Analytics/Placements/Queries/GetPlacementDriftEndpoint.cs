using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Placements.Queries.GetPlacementDrift;

namespace Notrelix.API.Endpoints.Analytics.Placements.Queries;

public static class GetPlacementDriftEndpoint
{
    public static IEndpointRouteBuilder MapGetPlacementDrift(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/drift", HandleAsync)
            .WithName("Analytics.Placements.GetPlacementDrift")
            .WithTags("Analytics")
            .WithSummary("Compare the work placement projection of this workspace with its boards and name what differs")
            .WithDescription(
                "Needs ManageWorkspaceSettings. Changes nothing. The counts cover every row; at most 100 differing rows are " +
                "named, and only on Boards the caller may read. Rebuild the projection to repair it.")
            .Produces<PlacementDriftDto>(StatusCodes.Status200OK, "application/json");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        ISender sender,
        CancellationToken cancellationToken) =>
        (await sender.Send(new GetPlacementDriftQuery(workspaceId), cancellationToken)).ToApiResult();
}
