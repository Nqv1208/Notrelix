using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.ChangeDashboardVisibility;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Commands;

public static class ChangeDashboardVisibilityEndpoint
{
    public static IEndpointRouteBuilder MapChangeDashboardVisibility(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePut("/visibility", HandleAsync)
            .WithName("Analytics.Dashboards.ChangeDashboardVisibility")
            .WithTags("Analytics")
            .WithSummary("Share a dashboard the caller owns with the Workspace, or make it private again")
            .WithDescription("Workspace needs the ManageDashboards action (Owner and Admin by default; 403 otherwise). Private needs only ownership. Public is 400. Viewers always see figures from the boards they may read.")
            .Produces(StatusCodes.Status204NoContent);
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid dashboardId,
        ChangeDashboardVisibilityRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ChangeDashboardVisibilityCommand(workspaceId, dashboardId, request.Visibility, request.ExpectedVersion), cancellationToken);
        return result.ToNoContentResult();
    }
}
