using Notrelix.API.Extensions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Snapshots.Commands.CaptureDashboardSnapshots;
using Notrelix.Application.Features.Analytics.Snapshots.Queries.GetDashboardSnapshot;
using Notrelix.Application.Features.Analytics.Snapshots.Queries.ListDashboardSnapshots;

namespace Notrelix.API.Endpoints.Analytics.Dashboards.Snapshots;

/// <param name="Stored">How many widgets this call stored; 0 when the same minute was captured before.</param>
public sealed record DashboardSnapshotsCapturedResponse(int Stored);

/// <summary>The figures of a dashboard kept as they were: the owner captures, lists and reads them.</summary>
public static class DashboardSnapshotEndpoints
{
    public static IEndpointRouteBuilder MapDashboardSnapshots(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/", CaptureAsync)
            .WithName("Analytics.Dashboards.CaptureSnapshots")
            .WithTags("Analytics")
            .WithIdempotencyKey()
            .WithSummary("Keep the figures of every widget as they are now")
            .WithDescription("Owner only. Counts each widget for the owner and stores one snapshot per widget and minute; a widget with no readable board is left out. Snapshots are kept by the retention period and never edited.")
            .Produces<DashboardSnapshotsCapturedResponse>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        group.MapWorkspaceGet("/", ListAsync)
            .WithName("Analytics.Dashboards.ListSnapshots")
            .WithTags("Analytics")
            .WithSummary("The snapshots of a dashboard the caller owns, newest first")
            .Produces<CursorPage<DashboardSnapshotEntryDto>>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        group.MapWorkspaceGet("/{snapshotId:guid}", GetAsync)
            .WithName("Analytics.Dashboards.GetSnapshot")
            .WithTags("Analytics")
            .WithSummary("One snapshot with its recorded figures and what changed since")
            .WithDescription("Owner only. The figures are read with the schema they were stored with and are never counted again. A counted board that was deleted since is named in the notes; a counted board the owner can no longer read hides the figures. A schema this version cannot read is refused (422).")
            .Produces<DashboardSnapshotDto>()
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status422UnprocessableEntity);
        return group;
    }

    private static async Task<IResult> CaptureAsync(Guid workspaceId, Guid dashboardId, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CaptureDashboardSnapshotsCommand(workspaceId, dashboardId), cancellationToken);
        return result.Succeeded ? Results.Ok(new DashboardSnapshotsCapturedResponse(result.Data)) : result.ToApiResult();
    }

    private static async Task<IResult> ListAsync(
        Guid workspaceId, Guid dashboardId, ISender sender, CancellationToken cancellationToken, string? cursor = null, int? limit = null) =>
        (await sender.Send(new ListDashboardSnapshotsQuery(workspaceId, dashboardId, cursor, limit), cancellationToken)).ToApiResult();

    private static async Task<IResult> GetAsync(
        Guid workspaceId, Guid dashboardId, Guid snapshotId, ISender sender, CancellationToken cancellationToken) =>
        (await sender.Send(new GetDashboardSnapshotQuery(workspaceId, dashboardId, snapshotId), cancellationToken)).ToApiResult();
}
