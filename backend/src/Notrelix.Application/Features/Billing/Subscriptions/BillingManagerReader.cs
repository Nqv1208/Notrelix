using Notrelix.Application.Features.Accounts.Public.Membership;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;
using Notrelix.Application.Features.Governance.Public.Roles;
using Notrelix.Application.Features.Workspaces.Public.Members;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>
/// Who manages billing through a workspace: the active Owners of the account, and the active members who hold a role that may
/// manage billing there. The one place for that answer, so the page names the same people the notices reach.
/// </summary>
public sealed class BillingManagerReader(
    IAccountMembershipFacts accounts, IWorkspaceMemberFacts members, ICustomRoleHolderFacts roleHolders)
{
    /// <summary>A delegate comes with the day the role was given; an account Owner was never assigned to billing.</summary>
    public async Task<IReadOnlyList<(Guid UserId, bool IsOwner, DateTimeOffset? Since)>> ListAsync(
        Guid accountId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var owners = await accounts.ListActiveOwnerIdsAsync(accountId, cancellationToken);
        // A role stays assigned while its holder is suspended, so only active members count.
        var holders = await roleHolders.ListHoldersAsync(workspaceId, nameof(PermissionAction.ManageBilling), cancellationToken);
        var active = (await members.ListActiveColleagueIdsAsync(workspaceId, cancellationToken)).Except(owners).ToHashSet();
        return
        [
            .. owners.Select(id => (id, true, (DateTimeOffset?)null)),
            .. holders.Where(h => active.Contains(h.UserId)).Select(h => (h.UserId, false, (DateTimeOffset?)h.AssignedAt)),
        ];
    }

    /// <summary>The same people by name, account Owners first.</summary>
    public async Task<IReadOnlyList<BillingManagerDto>> NamedAsync(
        IActorLookupService actors, Guid accountId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var managers = await ListAsync(accountId, workspaceId, cancellationToken);
        var names = (await actors.FindManyAsync([.. managers.Select(m => m.UserId)], cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);
        return managers
            .Where(m => names.ContainsKey(m.UserId))
            .Select(m => new BillingManagerDto(m.UserId, names[m.UserId], m.IsOwner, m.Since))
            .OrderByDescending(m => m.IsOwner).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
