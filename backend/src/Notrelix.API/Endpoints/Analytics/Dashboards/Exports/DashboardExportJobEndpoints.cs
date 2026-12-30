using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.API.Endpoints.Collaboration.Attachments;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.StartDashboardExport;
using Notrelix.Application.Features.Analytics.Dashboards.Exports;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboardExport;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboardExportContent;
using Notrelix.Application.Features.Collaboration.Attachments.DTOs;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Exports;

/// <summary>A dashboard file built in the background: start, state and the permission-checked download.</summary>
public static class DashboardExportJobEndpoints
{
    public static IEndpointRouteBuilder MapDashboardExportJobs(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/", StartAsync)
            .WithName("Analytics.Dashboards.StartExport")
            .WithTags("Analytics")
            .WithIdempotencyKey()
            .WithSummary("Start building a file of a dashboard in the background")
            .WithDescription("Any member who may open the dashboard may ask. The file is built for the person who asked, with the figures their screen shows. Poll Analytics.Dashboards.GetExport. A retry under the same Idempotency-Key returns the first job.")
            .Produces<DashboardExportDto>(StatusCodes.Status202Accepted)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        group.MapWorkspaceGet("/{exportId:guid}", GetAsync)
            .WithName("Analytics.Dashboards.GetExport")
            .WithTags("Analytics")
            .WithSummary("Read the state of a dashboard export")
            .WithDescription("queued, running, completed, failed (failureCode) or expired. Only the person who asked reads it; anyone else's job is 404. downloadPath is present while the file can be downloaded.")
            .Produces<DashboardExportDto>(StatusCodes.Status200OK)
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        group.MapWorkspaceGet("/{exportId:guid}/content", GetContentAsync)
            .WithName("Analytics.Dashboards.GetExportContent")
            .WithTags("Analytics")
            .WithSummary("Download a completed dashboard export (authorised, streamed)")
            .WithDescription("Permission checked on every request: only the person who asked, while they may still open the dashboard, for 24 hours. There is no public URL. An export that is not completed, not yours or expired is 404. Never cacheable.")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);
        return group;
    }

    private static async Task<IResult> StartAsync(
        Guid workspaceId, Guid dashboardId, StartDashboardExportRequest? request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new StartDashboardExportCommand(workspaceId, dashboardId, request?.Format ?? StartDashboardExportCommand.Csv), cancellationToken);
        if (!result.Succeeded) return result.ToApiResult();
        return Results.Accepted($"/api/v1/workspaces/{workspaceId}/dashboards/{dashboardId}/exports/{result.Data!.Id}", result.Data);
    }

    private static async Task<IResult> GetAsync(
        Guid workspaceId, Guid dashboardId, Guid exportId, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new GetDashboardExportQuery(workspaceId, dashboardId, exportId), cancellationToken)).ToApiResult();

    private static async Task<IResult> GetContentAsync(
        Guid workspaceId, Guid dashboardId, Guid exportId, HttpContext httpContext, ISender sender, CancellationToken cancellationToken)
    {
        var file = await sender.Send(new GetDashboardExportContentQuery(workspaceId, dashboardId, exportId), cancellationToken);
        return AttachmentContentResponse.Create(httpContext, new AttachmentContentDto(file.Content, file.FileName, file.ContentType, file.SizeBytes));
    }
}
