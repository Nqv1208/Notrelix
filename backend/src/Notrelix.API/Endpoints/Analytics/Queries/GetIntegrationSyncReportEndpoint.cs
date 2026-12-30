using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetIntegrationSyncReport;

namespace Notrelix.API.Endpoints.Analytics.Queries;

public static class GetIntegrationSyncReportEndpoint
{
    public static IEndpointRouteBuilder MapGetIntegrationSyncReport(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Analytics.Reports.GetIntegrationSyncReport")
            .WithTags("Analytics")
            .WithSummary("Get how many syncs of each connection finished and failed over the last weeks, and when one last succeeded")
            .WithDescription("Owner and Admin (ManageIntegrations). Counts only, no token, secret, address, error text or payload. syncs and failures are null for a calendar connection, which keeps no count. Optionally for one connection.")
            .Produces<IntegrationSyncReportDto>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId, int? weeks, Guid? connectionId, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new GetIntegrationSyncReportQuery(workspaceId, weeks ?? WorkReportPeriod.DefaultWeeks, connectionId), cancellationToken)).ToApiResult();
}
