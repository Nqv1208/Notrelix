using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Tenancy;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Trials;
using Notrelix.Application.Features.Governance.Public.Roles;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;

/// <summary>
/// The one change the subscription will make by itself. <c>Kind</c> is <c>TrialEnds</c> (the account moves to Free unless the
/// provider converts the trial), <c>Renews</c>, <c>Cancels</c> (cancellation was scheduled) or <c>Ends</c> (a paid term that
/// nothing renews: the platform operator renews it).
/// </summary>
public sealed record BillingSubscriptionNextChangeDto(string Kind, DateTimeOffset At);

/// <summary>A trial the account may start now.</summary>
public sealed record BillingTrialOfferDto(string PlanCode, string PlanName, int Days);

/// <summary>Somebody who may manage billing from this workspace: an Owner of it, or a holder of a role that adds the right.</summary>
public sealed record BillingManagerDto(Guid UserId, string Name, bool IsOwner);

/// <summary>
/// The subscription of the workspace's account in one read: the plan it is on, its status, its period and its next change, and
/// the trials it may start. <see cref="PeriodStart"/> and <see cref="PeriodEnd"/> are null before the account has a stored
/// subscription (it is on the default Free plan). The plan is the one the account is on now: an Expired or Canceled
/// subscription shows its status and the Free plan. <see cref="Version"/> is what a request to end or keep the subscription names;
/// <see cref="Overdue"/> is present only while a payment is owed. <see cref="Managers"/> is who a reader without the right to
/// manage billing turns to.
/// </summary>
public sealed record BillingSubscriptionOverviewDto(
    string PlanCode,
    string PlanName,
    string Tier,
    string Status,
    DateTimeOffset? PeriodStart,
    DateTimeOffset? PeriodEnd,
    DateTimeOffset? TrialEndsAt,
    bool CancelAtPeriodEnd,
    bool PaymentFailing,
    BillingSubscriptionNextChangeDto? NextChange,
    IReadOnlyList<BillingTrialOfferDto> TrialOffers,
    long Version,
    BillingCancellationDto Cancellation,
    BillingOverdueDto? Overdue,
    IReadOnlyList<BillingManagerDto> Managers);

/// <summary>Reads the account's subscription. Only who holds ViewBilling reads it (the Owner; a custom role may add the right).</summary>
public record GetWorkspaceBillingSubscriptionQuery(Guid WorkspaceId)
    : IQuery<Result<BillingSubscriptionOverviewDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public static class BillingSubscriptionNextChange
{
    /// <summary>The next automatic change of a subscription, or null when none is due (past due, unpaid, ended).</summary>
    public static BillingSubscriptionNextChangeDto? Of(Subscription subscription)
    {
        var end = subscription.CurrentPeriodEnd;
        var providerOwned = subscription.ProviderSubscriptionId is not null;
        return subscription.Status switch
        {
            SubscriptionStatus.Trialing => new("TrialEnds", end),
            SubscriptionStatus.Active or SubscriptionStatus.PastDue when subscription.CancelAtPeriodEnd => new("Cancels", end),
            SubscriptionStatus.Active when subscription.Tier == SubscriptionTier.Free || providerOwned => new("Renews", end),
            SubscriptionStatus.Active => new("Ends", end),
            _ => null,
        };
    }
}

public class GetWorkspaceBillingSubscriptionQueryHandler(
    BillingPlanResolver resolver,
    BillingPlanCatalogReader catalog,
    IBillingDbContext context,
    ICurrentRequestContext requestContext,
    BillingStandingReader standing,
    IWorkspaceMemberFacts members,
    ICustomRoleHolderFacts roleHolders,
    IActorLookupService actors)
    : IRequestHandler<GetWorkspaceBillingSubscriptionQuery, Result<BillingSubscriptionOverviewDto>>
{
    private static readonly SubscriptionStatus[] OpenStatuses =
        [SubscriptionStatus.Trialing, SubscriptionStatus.Active, SubscriptionStatus.PastDue, SubscriptionStatus.Unpaid, SubscriptionStatus.Incomplete];

    public async Task<Result<BillingSubscriptionOverviewDto>> Handle(
        GetWorkspaceBillingSubscriptionQuery request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var plan = await resolver.ResolveAsync(accountId, cancellationToken);
        var rows = await context.Subscriptions.AsNoTracking()
            .Where(s => s.AccountId == accountId && s.WorkspaceId == null)
            .OrderByDescending(s => s.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);
        var current = rows.FirstOrDefault();

        // A trial is offered from the Free plan only, and only for a family the account has not trialed before (any past row counts).
        var offers = new List<BillingTrialOfferDto>();
        var canTrial = current is null
            || !OpenStatuses.Contains(current.Status)
            || (current is { Status: SubscriptionStatus.Active, Tier: SubscriptionTier.Free, ProviderSubscriptionId: null });
        if (canTrial)
        {
            var trialed = rows.SelectMany(r => r.TrialedPlanFamilies).ToHashSet(StringComparer.Ordinal);
            offers = (await catalog.ListSellableAsync(cancellationToken))
                .Where(p => BillingTrialPolicy.IsTrialable(p) && !trialed.Contains(p.Code))
                .Select(p => new BillingTrialOfferDto(p.Code, p.Name, BillingTrialPolicy.TrialDays))
                .ToList();
        }

        var status = current?.Status.ToString() ?? SubscriptionStatus.Active.ToString();
        return Result<BillingSubscriptionOverviewDto>.Success(new BillingSubscriptionOverviewDto(
            plan.Code,
            plan.Name,
            plan.Tier.ToString(),
            status,
            current?.CurrentPeriodStart,
            current?.CurrentPeriodEnd,
            current is { Status: SubscriptionStatus.Trialing } ? current.CurrentPeriodEnd : null,
            current?.CancelAtPeriodEnd ?? false,
            current?.Status == SubscriptionStatus.PastDue,
            current is null ? null : BillingSubscriptionNextChange.Of(current),
            offers,
            current?.Version ?? 0,
            await standing.CancellationAsync(current, request.WorkspaceId, cancellationToken),
            await standing.OverdueAsync(current, request.WorkspaceId, cancellationToken),
            await ManagersAsync(request.WorkspaceId, cancellationToken)));
    }

    private async Task<IReadOnlyList<BillingManagerDto>> ManagersAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var owners = await members.ListActiveOwnerIdsAsync(workspaceId, cancellationToken);
        // A role stays assigned while its holder is suspended, so only active members count.
        var delegated = (await roleHolders.ListHoldersAsync(workspaceId, nameof(PermissionAction.ManageBilling), cancellationToken))
            .Intersect(await members.ListActiveColleagueIdsAsync(workspaceId, cancellationToken))
            .Except(owners)
            .ToList();
        var names = (await actors.FindManyAsync([.. owners, .. delegated], cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);
        return owners.Select(id => (Id: id, IsOwner: true))
            .Concat(delegated.Select(id => (Id: id, IsOwner: false)))
            .Where(m => names.ContainsKey(m.Id))
            .Select(m => new BillingManagerDto(m.Id, names[m.Id], m.IsOwner))
            .OrderByDescending(m => m.IsOwner).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
