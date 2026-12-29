namespace Notrelix.Application.Features.Governance.Public.Roles;

/// <summary>Governance-published fact: who holds, in a Workspace, a custom role that adds an action, named as the permission catalog names it.</summary>
public interface ICustomRoleHolderFacts
{
    Task<IReadOnlyList<Guid>> ListHoldersAsync(Guid workspaceId, string action, CancellationToken cancellationToken);
}
