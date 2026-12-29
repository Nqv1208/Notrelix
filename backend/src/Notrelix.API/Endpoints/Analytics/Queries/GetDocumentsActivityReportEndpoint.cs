using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetDocumentsActivityReport;

namespace Notrelix.API.Endpoints.Analytics.Queries;

public static class GetDocumentsActivityReportEndpoint
{
    public static IEndpointRouteBuilder MapGetDocumentsActivityReport(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Analytics.Reports.GetDocumentsActivityReport")
            .WithTags("Analytics")
            .WithSummary("Get how many pages were created and edited in each of the last weeks, across the pages the caller can read")
            .WithDescription("Weeks start on Monday 00:00 UTC. A page counts once a week as edited, in the week its history got an entry. Pages the caller cannot read and pages in the trash are not counted.")
            .Produces<DocumentsActivityReportDto>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid workspaceId, int? weeks, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new GetDocumentsActivityReportQuery(workspaceId, weeks ?? WorkReportPeriod.DefaultWeeks), cancellationToken)).ToApiResult();
}
