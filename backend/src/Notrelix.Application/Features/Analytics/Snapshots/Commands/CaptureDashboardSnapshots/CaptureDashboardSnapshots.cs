using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Analytics.Snapshots.Services;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Domain.Analytics;
using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.Application.Features.Analytics.Snapshots.Commands.CaptureDashboardSnapshots;

/// <summary>
/// The producer of reporting snapshots: counts every widget of a dashboard the caller owns, for the owner, and stores each
/// figure as an immutable snapshot with its lineage (the widget, the Metric id and version the widget pins, and the source
/// cutoff). A caller may name the cutoff slot; without one it is the present minute. Asking again for the same slot stores nothing
/// new, so a retry is safe. A widget whose boards the owner cannot read has no figure and is skipped, never stored as zero. Returns how many
/// snapshots this call stored.
/// </summary>
[IdempotencyOperation("analytics.dashboard.capture-snapshots.v1")]
public sealed record CaptureDashboardSnapshotsCommand(Guid WorkspaceId, Guid DashboardId, DateTimeOffset? SourceCutoff = null)
    : ICommand<Result<int>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class CaptureDashboardSnapshotsCommandHandler : IRequestHandler<CaptureDashboardSnapshotsCommand, Result<int>>
{
    private readonly IReportingDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IResourceVisibility _visibility;
    private readonly DashboardWidgetFigures _figures;
    private readonly IDateTimeProvider _clock;

    public CaptureDashboardSnapshotsCommandHandler(
        IReportingDbContext context,
        ICurrentRequestContext requestContext,
        IResourceVisibility visibility,
        DashboardWidgetFigures figures,
        IDateTimeProvider clock)
    {
        _context = context;
        _requestContext = requestContext;
        _visibility = visibility;
        _figures = figures;
        _clock = clock;
    }

    public async Task<Result<int>> Handle(CaptureDashboardSnapshotsCommand request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var dashboard = await DashboardOwnership.OwnedBy(_context, request.WorkspaceId, userId)
            .AsNoTracking()
            .Include(d => d.Widgets)
            .FirstOrDefaultAsync(d => d.Id == request.DashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);

        if (dashboard.Status == DashboardStatus.Archived)
            throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(AnalyticsRuleCodes.Analytics_Dashboard_ArchivedReadOnly, "An archived dashboard is not captured.");
        if (dashboard.Widgets.Count == 0)
            return Result<int>.Success(0);

        var now = _clock.UtcNow;
        var cutoff = request.SourceCutoff ?? now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
        var boards = await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, cancellationToken);
        var spaces = await _visibility.VisibleSpaceIdsAsync(request.WorkspaceId, userId, cancellationToken);

        var widgetIds = dashboard.Widgets.Select(w => (Guid?)w.Id).ToList();
        var stored = (await _context.ReportingSnapshots
                .Where(s => s.WorkspaceId == request.WorkspaceId && s.SourceCutoff == cutoff && widgetIds.Contains(s.SubjectId))
                .Select(s => new { s.SubjectId, s.MetricId, s.MetricVersion })
                .ToListAsync(cancellationToken))
            .Select(s => (s.SubjectId, s.MetricId, s.MetricVersion))
            .ToHashSet();

        var count = 0;
        foreach (var widget in dashboard.Widgets.OrderBy(w => w.Position.Y).ThenBy(w => w.Position.X))
        {
            var scope = DashboardWidgetScope.Parse(widget.Config.Value);
            var metric = DashboardWidgetFigures.MetricOf(widget.Type, scope);
            if (stored.Contains((widget.Id, metric.Id, metric.Version)))
                continue;

            var figures = await _figures.ComputeAsync(widget.Type, scope, request.WorkspaceId, boards, spaces, now, cancellationToken);
            if (figures.State != DashboardWidgetFigures.Ready)
                continue;

            var (counted, _) = await _figures.CoveredBoardsAsync(scope, request.WorkspaceId, boards, spaces, cancellationToken);
            var payload = DashboardWidgetSnapshot.Write(widget, DashboardWidgetFigures.ViewerConfig(scope, boards, spaces), counted, figures);
            var lineage = ReportSnapshotLineage.Create(widget.Id, metric.Id, metric.Version, cutoff);
            _context.ReportingSnapshots.Add(ReportingSnapshot.Capture(dashboard.AccountId, request.WorkspaceId, payload, lineage, now));
            count++;
        }

        return Result<int>.Success(count);
    }
}
