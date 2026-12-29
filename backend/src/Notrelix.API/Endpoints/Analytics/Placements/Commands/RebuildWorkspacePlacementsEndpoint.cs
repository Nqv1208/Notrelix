using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Placements.Commands.RebuildWorkspacePlacements;

namespace Notrelix.API.Endpoints.Analytics.Placements.Commands;

/// <param name="Rows">The producer's placement rows the projection now matches.</param>
public sealed record PlacementRebuildResponse(int Rows);

public static class RebuildWorkspacePlacementsEndpoint
{
    public static IEndpointRouteBuilder MapRebuildWorkspacePlacements(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/rebuild", HandleAsync)
            .WithName("Analytics.Placements.RebuildWorkspacePlacements")
            .WithTags("Analytics")
            .WithSummary("Rebuild the work placement projection of this workspace from the producer's snapshot")
            .WithDescription(
                "Needs ManageWorkspaceSettings. Idempotent; a newer live fact is never overwritten and other workspaces " +
                "are untouched. An unavailable producer fails without changing anything, and a retry completes. Audited.")
            .Produces<PlacementRebuildResponse>();
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new RebuildWorkspacePlacementsCommand(workspaceId), cancellationToken);
        return result.Succeeded ? Results.Ok(new PlacementRebuildResponse(result.Data)) : result.ToApiResult();
    }
}
