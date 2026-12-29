using Notrelix.Application.Features.Governance.Public.Roles;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>
/// Who manages billing through a workspace: its Owners and the active members who hold a role that may manage billing. The one
/// place for that answer, so the page names the same people the notices reach.
/// </summary>
public sealed class BillingManagerReader(IWorkspaceMemberFacts members, ICustomRoleHolderFacts roleHolders)
{
    public async Task<IReadOnlyList<(Guid UserId, bool IsOwner)>> ListAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var owners = await members.ListActiveOwnerIdsAsync(workspaceId, cancellationToken);
        // A role stays assigned while its holder is suspended, so only active members count.
        var delegated = (await roleHolders.ListHoldersAsync(workspaceId, nameof(PermissionAction.ManageBilling), cancellationToken))
            .Intersect(await members.ListActiveColleagueIdsAsync(workspaceId, cancellationToken))
            .Except(owners);
        return [.. owners.Select(id => (id, true)), .. delegated.Select(id => (id, false))];
    }
}
