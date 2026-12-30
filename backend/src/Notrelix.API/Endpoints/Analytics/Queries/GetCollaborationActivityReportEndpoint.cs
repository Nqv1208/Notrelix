using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetCollaborationActivityReport;

namespace Notrelix.API.Endpoints.Analytics.Queries;

public static class GetCollaborationActivityReportEndpoint
{
    public static IEndpointRouteBuilder MapGetCollaborationActivityReport(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Analytics.Reports.GetCollaborationActivityReport")
            .WithTags("Analytics")
            .WithSummary("Get how many comments and mentions each of the last weeks had, on the pages and board items the caller can read")
            .WithDescription("Weeks start on Monday 00:00 UTC. Counts only, no text, author or place. Deleted comments and anything on a page or board the caller cannot read are not counted.")
            .Produces<CollaborationActivityReportDto>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden);
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid workspaceId, int? weeks, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new GetCollaborationActivityReportQuery(workspaceId, weeks ?? WorkReportPeriod.DefaultWeeks), cancellationToken)).ToApiResult();
}
