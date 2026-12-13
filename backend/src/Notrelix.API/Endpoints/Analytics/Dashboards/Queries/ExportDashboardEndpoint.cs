using Microsoft.Net.Http.Headers;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.ExportDashboard;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Queries;

public static class ExportDashboardEndpoint
{
    public static IEndpointRouteBuilder MapExportDashboard(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/export", HandleAsync)
            .WithName("Analytics.Dashboards.Export")
            .WithTags("Analytics")
            .WithSummary("Download a dashboard as a CSV file with the figures the caller sees on screen")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid dashboardId,
        string? format,
        HttpContext http,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ExportDashboardQuery(workspaceId, dashboardId, format ?? ExportDashboardQuery.Csv), cancellationToken);
        if (!result.Succeeded) return result.ToApiResult();
        var file = result.Data!;
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(file.FileName);
        var headers = http.Response.Headers;
        headers[HeaderNames.ContentDisposition] = disposition.ToString();
        headers[HeaderNames.XContentTypeOptions] = "nosniff";
        headers[HeaderNames.CacheControl] = "private, no-store";
        return Results.File(file.Content, file.ContentType);
    }
}
