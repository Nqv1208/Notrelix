using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Metrics.Queries.GetWorkItemCount;

namespace Notrelix.API.Endpoints.Analytics.Metrics;

public static class GetWorkItemCountEndpoint
{
    public static IEndpointRouteBuilder MapGetWorkItemCount(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/work-item-count", HandleAsync)
            .WithName("Analytics.Metrics.GetWorkItemCount")
            .WithTags("Analytics")
            .WithSummary("Count work items by placement (work-item-count v1) on the Boards the caller can read")
            .WithDescription(
                "archive is active, archived or all (default all); groupBy is none, board or group (default none). " +
                "State is Unavailable, with no counts, when the placement projection holds nothing for the workspace. " +
                "A from or to parameter is refused: the Metric has no time basis.")
            .Produces<WorkItemCountDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        string? archive,
        string? groupBy,
        HttpRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var dateRange = request.Query.ContainsKey("from") || request.Query.ContainsKey("to");
        var result = await sender.Send(new GetWorkItemCountQuery(workspaceId, archive, groupBy, dateRange), cancellationToken);
        return result.ToApiResult();
    }
}
