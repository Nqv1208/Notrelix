using Notrelix.Application.Features.Automation.Public.RuleSlots;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Integrations.Public.ConnectionNames;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Application.Features.Workspaces.Public.Members;

namespace Notrelix.Application.Features.Billing.Subscriptions.Queries.PreviewSubscriptionEnd;

/// <summary>
/// Which things are over a limit: <see cref="Names"/> (at most <see cref="SubscriptionEndItemsReader.MaxNames"/>), how many
/// more the caller could see but are not listed, and how many are not named because the caller may not see them. The three
/// add up to what is over.
/// </summary>
public sealed record SubscriptionEndItemsDto(IReadOnlyList<string> Names, int More, int Hidden);

/// <summary>
/// Names what counts as over a limit. A limit refuses only new things, so nothing is picked to be switched off: what counts as
/// over is what was added after the limit was full, newest beyond it, and each producer answers oldest first. A name is read
/// only where the caller may see it: a workspace they belong to, a person they share a workspace with, a rule of a
/// workspace they own, a connection of this workspace when they own it.
/// </summary>
public sealed class SubscriptionEndItemsReader(
    IAccountWorkspaceFacts workspaces,
    IWorkspaceMemberFacts memberships,
    IAccountSeatOrderFacts seats,
    IActorLookupService people,
    IAccountRuleSlotFacts rules,
    IWorkspaceConnectionNames connections,
    ICurrentRequestContext requestContext)
{
    public const int MaxNames = 10;

    /// <summary>Null for a limit whose things have no names (stored files are a size, not a list).</summary>
    public async Task<SubscriptionEndItemsDto?> ReadAsync(
        Guid accountId, Guid workspaceId, string code, int over, CancellationToken cancellationToken)
    {
        if (over <= 0) return null;
        IReadOnlyList<string?>? all = code switch
        {
            BillingCapabilityCode.WorkspaceCount => await WorkspacesAsync(accountId, cancellationToken),
            BillingCapabilityCode.MemberSeat => await PeopleAsync(accountId, workspaceId, guests: false, over, cancellationToken),
            BillingCapabilityCode.GuestSeat => await PeopleAsync(accountId, workspaceId, guests: true, over, cancellationToken),
            BillingCapabilityCode.AutomationRule => await rules.ListAsync(accountId, workspaceId, cancellationToken),
            BillingCapabilityCode.ConnectionCount => await ConnectionsAsync(accountId, workspaceId, cancellationToken),
            _ => null,
        };
        if (all is null) return null;

        var named = all.TakeLast(over).OfType<string>().ToList();
        var names = named.Take(MaxNames).ToList();
        return new SubscriptionEndItemsDto(names, named.Count - names.Count, over - named.Count);
    }

    private async Task<IReadOnlyList<string?>> WorkspacesAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var mine = (await memberships.ListActiveMembershipsAsync(accountId, requestContext.UserId, cancellationToken))
            .Select(m => m.WorkspaceId).ToHashSet();
        return (await workspaces.ListAsync(accountId, cancellationToken))
            .OrderBy(w => w.CreatedAt).ThenBy(w => w.Id)
            .Select(w => mine.Contains(w.Id) ? w.Name : null)
            .ToList();
    }

    private async Task<IReadOnlyList<string?>> PeopleAsync(
        Guid accountId, Guid workspaceId, bool guests, int over, CancellationToken cancellationToken)
    {
        var ids = (await seats.ListAsync(accountId, workspaceId, guests, cancellationToken)).TakeLast(over).ToList();
        var found = (await people.FindManyAsync(ids.OfType<Guid>().ToList(), cancellationToken))
            .ToDictionary(p => p.UserId, p => p.Name);
        return ids.Select(id => id is { } known ? found.GetValueOrDefault(known) : null).ToList();
    }

    private async Task<IReadOnlyList<string?>> ConnectionsAsync(Guid accountId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var owns = (await memberships.ListActiveMembershipsAsync(accountId, requestContext.UserId, cancellationToken))
            .Any(m => m.WorkspaceId == workspaceId && m.IsOwner);
        return owns ? [.. await connections.ListAsync(workspaceId, cancellationToken)] : [];
    }
}
