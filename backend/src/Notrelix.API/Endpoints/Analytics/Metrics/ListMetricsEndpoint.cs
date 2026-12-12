using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Metrics.Queries.ListMetrics;

namespace Notrelix.API.Endpoints.Analytics.Metrics;

public static class ListMetricsEndpoint
{
    public static IEndpointRouteBuilder MapListMetrics(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Analytics.Metrics.ListMetrics")
            .WithTags("Analytics")
            .WithSummary("List the released Metrics the caller may build a widget on")
            .Produces<MetricCatalogDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        string? search,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListMetricsQuery(workspaceId, search), cancellationToken);
        return result.ToApiResult();
    }
}
