using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.Application.Features.Analytics.Dashboards.Services;

/// <summary>
/// A dashboard has one owner (<c>OwnerUserId</c>; a dashboard made before ownership was recorded belongs to its creator).
/// Only the owner changes it. It is private to the owner until the owner makes it Workspace-visible, which lets every
/// member of the Workspace open it (never change it). Public is unreachable. A dashboard the caller may not see is
/// answered exactly like a made-up id (NotFound), so a member cannot tell another person's private dashboard from a
/// missing one.
/// </summary>
internal static class DashboardOwnership
{
    /// <summary>The dashboards the caller owns: what every change goes through.</summary>
    public static IQueryable<Dashboard> OwnedBy(IReportingDbContext context, Guid workspaceId, Guid userId) =>
        context.Dashboards.Where(d => d.WorkspaceId == workspaceId && (d.OwnerUserId ?? d.CreatedBy) == userId);

    /// <summary>
    /// The dashboards the caller may open: their own (Active or Archived) and the Active ones another member made
    /// Workspace-visible.
    /// </summary>
    public static IQueryable<Dashboard> OpenableBy(IReportingDbContext context, Guid workspaceId, Guid userId) =>
        context.Dashboards.Where(d => d.WorkspaceId == workspaceId
            && ((d.OwnerUserId ?? d.CreatedBy) == userId
                || (d.Visibility == DashboardVisibility.Workspace && d.Status == DashboardStatus.Active)));

    public static Guid? OwnerOf(Dashboard dashboard) => dashboard.OwnerUserId ?? dashboard.CreatedBy;

    public static NotFoundException NotFound(Guid dashboardId) => new(nameof(Dashboard), dashboardId);
}
