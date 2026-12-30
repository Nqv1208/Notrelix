namespace Notrelix.Application.Features.Integrations.Public.ConnectionNames;

/// <summary>Integrations-published fact for Billing: the live connections of one Workspace, oldest first.</summary>
public interface IWorkspaceConnectionNames
{
    /// <summary>The provider and, when the provider told it, the name of the account connected there.</summary>
    Task<IReadOnlyList<string>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);
}
