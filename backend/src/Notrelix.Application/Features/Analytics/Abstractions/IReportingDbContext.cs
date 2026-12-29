using Notrelix.Application.Features.Analytics.Projections.WorkItemPlacement;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Schedules;
// ReSharper disable InconsistentNaming — intentionally mirrors DbContext member naming

namespace Notrelix.Application.Features.Analytics.Abstractions;

public interface IReportingDbContext
{
    DbSet<Dashboard> Dashboards { get; }
    DbSet<DashboardWidget> DashboardWidgets { get; }
    DbSet<DashboardSource> DashboardSources { get; }
    DbSet<ReportingSnapshot> ReportingSnapshots { get; }
    DbSet<ReportSchedule> ReportSchedules { get; }
    DbSet<WorkspaceWorkItemPlacementProjection> WorkspaceWorkItemPlacements { get; }
}