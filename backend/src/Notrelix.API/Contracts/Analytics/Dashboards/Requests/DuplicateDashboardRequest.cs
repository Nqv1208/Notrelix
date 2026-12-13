namespace Notrelix.API.Contracts.Analytics.Dashboards.Requests;

/// <param name="Name">The title of the copy, 1 to 120 characters after trimming.</param>
public sealed record DuplicateDashboardRequest(string Name);
