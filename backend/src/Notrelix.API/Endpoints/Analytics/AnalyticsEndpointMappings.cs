using Notrelix.API.Endpoints.Analytics.Dashboards.Commands;
using Notrelix.API.Endpoints.Analytics.Dashboards.Exports;
using Notrelix.API.Endpoints.Analytics.Dashboards.Queries;
using Notrelix.API.Endpoints.Analytics.Dashboards.Schedules;
using Notrelix.API.Endpoints.Analytics.Dashboards.Snapshots;
using Notrelix.API.Endpoints.Analytics.Dashboards.Widgets;
using Notrelix.API.Endpoints.Analytics.Metrics;
using Notrelix.API.Endpoints.Analytics.Placements.Commands;
using Notrelix.API.Endpoints.Analytics.Placements.Queries;
using Notrelix.API.Endpoints.Analytics.Queries;

namespace Notrelix.API.Endpoints.Analytics;

public static class AnalyticsEndpointMappings
{
    public static IEndpointRouteBuilder MapAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/api/v1/boards/{boardId:guid}/report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetBoardReport();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/automation-report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetAutomationRunReport();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/documents-report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetDocumentsActivityReport();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/collaboration-report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetCollaborationActivityReport();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/integration-report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetIntegrationSyncReport();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/usage-report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetSeatUsageReport();
        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/composed-report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetComposedReport();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/work-report")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetWorkspaceReport();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/metrics")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapListMetrics()
            .MapGetWorkItemCount();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/work-placements")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapListWorkspacePlacements()
            .MapGetPlacementDrift()
            .MapRebuildWorkspacePlacements();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/dashboards")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapCreateDashboard()
            .MapListDashboards();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/dashboards/{dashboardId:guid}")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapGetDashboard()
            .MapExportDashboard()
            .MapDuplicateDashboard()
            .MapRenameDashboard()
            .MapChangeDashboardVisibility()
            .MapArchiveDashboard()
            .MapRestoreDashboard()
            .MapDeleteDashboard();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/dashboards/{dashboardId:guid}/exports")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapDashboardExportJobs();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/dashboards/{dashboardId:guid}/schedules")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapReportSchedules();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/dashboards/{dashboardId:guid}/snapshots")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapDashboardSnapshots();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/dashboards/{dashboardId:guid}/widgets")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapAddDashboardWidget();

        app.MapGroup("/api/v1/workspaces/{workspaceId:guid}/dashboards/{dashboardId:guid}/widgets/{widgetId:guid}")
            .WithTags("Analytics")
            .WithOpenApi()
            .MapMoveDashboardWidget()
            .MapRemoveDashboardWidget()
            .MapGetDashboardWidgetItems();

        return app;
    }
}
