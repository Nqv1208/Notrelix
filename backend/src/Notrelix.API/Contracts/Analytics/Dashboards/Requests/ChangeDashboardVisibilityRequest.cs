using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.API.Contracts.Analytics.Dashboards.Requests;

/// <summary>Who may open the dashboard: <c>Private</c> (the owner) or <c>Workspace</c> (every member; needs ManageDashboards). <c>Public</c> is refused.</summary>
public sealed record ChangeDashboardVisibilityRequest(DashboardVisibility Visibility, long ExpectedVersion);
