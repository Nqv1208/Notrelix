using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.AddDashboardWidget;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Widgets;

public static class AddDashboardWidgetEndpoint
{
    public static IEndpointRouteBuilder MapAddDashboardWidget(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/", HandleAsync)
            .WithIdempotencyKey()
            .WithName("Analytics.Dashboards.AddDashboardWidget")
            .WithTags("Analytics")
            .WithSummary("Add a widget to a dashboard the caller owns")
            .WithDescription("The config must follow the contract of every kind: scope (boardIds and spaceIds the owner can read) and weeks (4, 8, 12 or 26). An unknown key or value is 422 Analytics_Dashboard_InvalidWidgetConfig; a board or space the owner cannot read is 404.")
            .Produces<Guid>(StatusCodes.Status201Created, "application/json");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid dashboardId,
        AddDashboardWidgetRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new AddDashboardWidgetCommand(
                workspaceId, dashboardId, request.Title, request.Type, request.Config.GetRawText(),
                request.X, request.Y, request.W, request.H, request.ExpectedVersion),
            cancellationToken);
        return result.ToCreatedResult();
    }
}
