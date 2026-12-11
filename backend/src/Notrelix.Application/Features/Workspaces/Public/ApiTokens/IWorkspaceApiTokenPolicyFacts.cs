namespace Notrelix.Application.Features.Workspaces.Public.ApiTokens;

/// <summary>
/// The Workspace's cap on API token lifetime, read by the identity context when a token is issued. Null means no cap
/// beyond the platform maximum, and also what a missing workspace answers; the caller's membership check has already
/// run before this is asked.
/// </summary>
public interface IWorkspaceApiTokenPolicyFacts
{
    Task<int?> FindMaxLifetimeDaysAsync(Guid workspaceId, CancellationToken cancellationToken);
}
