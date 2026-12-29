using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Analytics.Schedules;
using Notrelix.Application.Features.Analytics.Schedules.Commands.CreateReportSchedule;
using Notrelix.Application.Features.Analytics.Schedules.Commands.DeleteReportSchedule;
using Notrelix.Application.Features.Analytics.Schedules.Queries.ListReportSchedules;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Schedules;

/// <summary>A dashboard sent on a cadence: the owner creates, lists and stops the schedules of a dashboard they own.</summary>
public static class ReportScheduleEndpoints
{
    public static IEndpointRouteBuilder MapReportSchedules(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/", CreateAsync)
            .WithName("Analytics.Dashboards.CreateSchedule")
            .WithTags("Analytics")
            .WithIdempotencyKey()
            .WithSummary("Schedule a dashboard: a file is cut at every slot for each recipient, as that recipient may read it, and an Inbox notice says it is ready")
            .WithDescription("Owner only. Cadence daily, weekly (Monday) or monthly (the 1st), 06:00 UTC. 1 to 20 active members; a private dashboard can be scheduled for its owner alone. At most 5 per dashboard.")
            .Produces<ReportScheduleDto>(StatusCodes.Status201Created)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        group.MapWorkspaceGet("/", ListAsync)
            .WithName("Analytics.Dashboards.ListSchedules")
            .WithTags("Analytics")
            .WithSummary("The schedules of a dashboard the caller owns")
            .Produces<IReadOnlyList<ReportScheduleDto>>()
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        group.MapWorkspaceDelete("/{scheduleId:guid}", DeleteAsync)
            .WithName("Analytics.Dashboards.DeleteSchedule")
            .WithTags("Analytics")
            .WithSummary("Stop a schedule; files already cut stay until they expire")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);
        return group;
    }

    private static async Task<IResult> CreateAsync(
        Guid workspaceId, Guid dashboardId, CreateReportScheduleRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateReportScheduleCommand(workspaceId, dashboardId, request.Cadence, request.RecipientUserIds), cancellationToken);
        if (!result.Succeeded) return result.ToApiResult();
        return Results.Created($"/api/v1/workspaces/{workspaceId}/dashboards/{dashboardId}/schedules", result.Data);
    }

    private static async Task<IResult> ListAsync(Guid workspaceId, Guid dashboardId, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new ListReportSchedulesQuery(workspaceId, dashboardId), cancellationToken)).ToApiResult();

    private static async Task<IResult> DeleteAsync(
        Guid workspaceId, Guid dashboardId, Guid scheduleId, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new DeleteReportScheduleCommand(workspaceId, dashboardId, scheduleId), cancellationToken)).ToNoContentResult();
}
