namespace Notrelix.API.Contracts.Workspaces.Settings.Requests;

/// <param name="MaxLifetimeDays">Longest lifetime of a new API token, 1 to 365 days; null removes the cap.</param>
public sealed record UpdateApiTokenPolicyRequest(
    int? MaxLifetimeDays,
    long ExpectedVersion
);
