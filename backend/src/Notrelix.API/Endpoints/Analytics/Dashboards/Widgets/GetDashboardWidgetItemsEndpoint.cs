using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboardWidgetItems;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Widgets;

public static class GetDashboardWidgetItemsEndpoint
{
    public static IEndpointRouteBuilder MapGetDashboardWidgetItems(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/items", HandleAsync)
            .WithName("Analytics.Dashboards.GetDashboardWidgetItems")
            .WithTags("Analytics")
            .WithSummary("List the open items behind one row of a workload widget (only items the caller may read)")
            .Produces<WidgetItemsDto>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid dashboardId,
        Guid widgetId,
        Guid? assigneeId,
        bool? unassigned,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetDashboardWidgetItemsQuery(workspaceId, dashboardId, widgetId, assigneeId, unassigned ?? false),
            cancellationToken);
        return result.ToApiResult();
    }
}
