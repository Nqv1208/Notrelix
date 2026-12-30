using Notrelix.Application.Features.Governance.Public.Roles;
using Notrelix.Application.Features.Workspaces.Public.Members;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>
/// Who manages billing through a workspace: its Owners and the active members who hold a role that may manage billing. The one
/// place for that answer, so the page names the same people the notices reach.
/// </summary>
public sealed class BillingManagerReader(IWorkspaceMemberFacts members, ICustomRoleHolderFacts roleHolders)
{
    /// <summary>A delegate comes with the day the role was given; an Owner was never assigned to billing.</summary>
    public async Task<IReadOnlyList<(Guid UserId, bool IsOwner, DateTimeOffset? Since)>> ListAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var owners = await members.ListActiveOwnerIdsAsync(workspaceId, cancellationToken);
        // A role stays assigned while its holder is suspended, so only active members count.
        var holders = await roleHolders.ListHoldersAsync(workspaceId, nameof(PermissionAction.ManageBilling), cancellationToken);
        var active = (await members.ListActiveColleagueIdsAsync(workspaceId, cancellationToken)).Except(owners).ToHashSet();
        return
        [
            .. owners.Select(id => (id, true, (DateTimeOffset?)null)),
            .. holders.Where(h => active.Contains(h.UserId)).Select(h => (h.UserId, false, (DateTimeOffset?)h.AssignedAt)),
        ];
    }
}
