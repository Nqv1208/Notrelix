namespace Notrelix.Application.Features.Governance.Public.Roles;

/// <summary>Governance-published fact: who holds, in a Workspace, a custom role that adds an action, named as the permission catalog names it.</summary>
public interface ICustomRoleHolderFacts
{
    Task<IReadOnlyList<CustomRoleHolder>> ListHoldersAsync(Guid workspaceId, string action, CancellationToken cancellationToken);

    /// <summary>The Workspaces of the Account in which the person holds a custom role that adds the action.</summary>
    Task<IReadOnlyList<Guid>> ListWorkspacesHeldAsync(Guid accountId, Guid userId, string action, CancellationToken cancellationToken);
}

/// <summary>A holder of a role, and since when the role was theirs.</summary>
public sealed record CustomRoleHolder(Guid UserId, DateTimeOffset AssignedAt);
