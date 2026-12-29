using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetAutomationRunReport;

namespace Notrelix.API.Endpoints.Analytics.Queries;

public static class GetAutomationRunReportEndpoint
{
    public static IEndpointRouteBuilder MapGetAutomationRunReport(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Analytics.Reports.GetAutomationRunReport")
            .WithTags("Analytics")
            .WithSummary("Get how many automation runs succeeded, failed or were cancelled over the last weeks, and why the failed ones failed")
            .WithDescription("Owner and Admin (ManageAutomation). Counts only, no payload or error text. failureRatePercent is failed against succeeded plus failed, null when no run finished. Optionally for one rule.")
            .Produces<AutomationRunReportDto>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId, int? weeks, Guid? ruleId, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new GetAutomationRunReportQuery(workspaceId, weeks ?? WorkReportPeriod.DefaultWeeks, ruleId), cancellationToken)).ToApiResult();
}
