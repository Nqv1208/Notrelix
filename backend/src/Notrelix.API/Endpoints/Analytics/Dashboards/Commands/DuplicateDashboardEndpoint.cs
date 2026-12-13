using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.DuplicateDashboard;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Commands;

public static class DuplicateDashboardEndpoint
{
    public static IEndpointRouteBuilder MapDuplicateDashboard(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/duplicate", HandleAsync)
            .WithName("Analytics.Dashboards.DuplicateDashboard")
            .WithTags("Analytics")
            .WithIdempotencyKey()
            .WithSummary("Copy a dashboard the caller may open into a new private dashboard the caller owns")
            .Produces<Guid>(StatusCodes.Status201Created, "application/json");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid dashboardId,
        DuplicateDashboardRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new DuplicateDashboardCommand(workspaceId, dashboardId, request.Name), cancellationToken);
        return result.ToCreatedResult();
    }
}
