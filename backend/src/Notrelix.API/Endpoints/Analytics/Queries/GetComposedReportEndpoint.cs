using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Reports;
using Notrelix.Application.Features.Analytics.Reports.Composed;

namespace Notrelix.API.Endpoints.Analytics.Queries;

public static class GetComposedReportEndpoint
{
    public static IEndpointRouteBuilder MapGetComposedReport(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Analytics.Reports.GetComposedReport")
            .WithTags("Analytics")
            .WithSummary("Get the work, documents, collaboration, automation and integration reports of a workspace over the same weeks")
            .WithDescription("Workspace members. Each section says ready, not_permitted or unavailable; a section that is not ready has no data, never zeros. complete is false when a source could not be read.")
            .Produces<ComposedReportDto>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId, int? weeks, ComposedReportComposer composer, CancellationToken cancellationToken) =>
        Results.Ok(await composer.ComposeAsync(workspaceId, weeks ?? WorkReportPeriod.DefaultWeeks, cancellationToken));
}
