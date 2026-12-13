namespace Notrelix.API.Contracts.Analytics.Dashboards.Requests;

/// <param name="Format">The file format. Only <c>csv</c> exists for a dashboard.</param>
public sealed record StartDashboardExportRequest(string? Format);
