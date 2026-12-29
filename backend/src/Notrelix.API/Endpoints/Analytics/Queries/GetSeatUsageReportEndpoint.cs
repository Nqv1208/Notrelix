using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetSeatUsageReport;

namespace Notrelix.API.Endpoints.Analytics.Queries;

public static class GetSeatUsageReportEndpoint
{
    public static IEndpointRouteBuilder MapGetSeatUsageReport(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Analytics.Reports.GetSeatUsageReport")
            .WithTags("Analytics")
            .WithSummary("Get seats and usage against the plan limits, with the members added per week")
            .WithDescription("Needs ViewBilling. Seats, storage, automation rules and workspaces are account-wide and read now; membersAdded counts joins to this workspace per week and is not a history of seats in use.")
            .Produces<SeatUsageReportDto>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId, int? weeks, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new GetSeatUsageReportQuery(workspaceId, weeks ?? WorkReportPeriod.DefaultWeeks), cancellationToken)).ToApiResult();
}
