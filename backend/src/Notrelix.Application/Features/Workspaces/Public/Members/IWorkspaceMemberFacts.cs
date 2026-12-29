namespace Notrelix.Application.Features.Workspaces.Public.Members;

/// <summary>A person's standing in one workspace: the built-in role Workspaces stores and whether it is active.</summary>
public sealed record WorkspaceMemberFact(Guid UserId, string Role, bool IsActive);

/// <summary>
/// Workspaces-owned fact other contexts read instead of the membership table: Governance asks it before it
/// attaches a custom role to a person.
/// </summary>
public interface IWorkspaceMemberFacts
{
    Task<WorkspaceMemberFact?> FindAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Whether the Workspace is Archived (and not deleted).</summary>
    Task<bool> IsArchivedAsync(Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>The active, non-Guest members of the Workspace: the colleagues a person may be given work.</summary>
    Task<IReadOnlyList<Guid>> ListActiveColleagueIdsAsync(Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>The active Owners of the Workspace.</summary>
    Task<IReadOnlyList<Guid>> ListActiveOwnerIdsAsync(Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>The live Workspaces of the Account in which the person is an active member, and whether they own it.</summary>
    Task<IReadOnlyList<(Guid WorkspaceId, bool IsOwner)>> ListActiveMembershipsAsync(Guid accountId, Guid userId, CancellationToken cancellationToken);

    /// <summary>The active Owner and Admin members of the Workspace: who manages it and its integrations.</summary>
    Task<IReadOnlyList<Guid>> ListActiveAdministratorIdsAsync(Guid workspaceId, CancellationToken cancellationToken);
}
