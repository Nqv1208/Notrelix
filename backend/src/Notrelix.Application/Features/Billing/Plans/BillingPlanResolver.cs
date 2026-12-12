using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Plans;

/// <summary>
/// Resolves the plan an account is on: the revision the newest Active or PastDue account-level subscription
/// references while it is inside its period, otherwise the platform default plan.
/// </summary>
public sealed class BillingPlanResolver
{
    private readonly IBillingDbContext _context;
    private readonly IDateTimeProvider _clock;
    private readonly BillingPlanCatalogReader _catalog;

    public BillingPlanResolver(IBillingDbContext context, IDateTimeProvider clock, BillingPlanCatalogReader catalog)
    {
        _context = context;
        _clock = clock;
        _catalog = catalog;
    }

    public async Task<BillingPlanDefinition> ResolveAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (await ResolveSubscriptionAsync(accountId, cancellationToken) is { } subscription
            && await _catalog.FindByIdAsync(subscription.PlanId, cancellationToken) is { } subscribed)
            return subscribed;

        return await _catalog.GetDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The account-level subscription the plan comes from: the newest one that is Active or PastDue and inside its period.
    /// A PastDue subscription keeps its plan until the period ends (no silent downgrade on a failed payment; the length of
    /// that grace is an open owner decision).
    /// </summary>
    public async Task<Subscription?> ResolveSubscriptionAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var subscriptions = await _context.Subscriptions
            .Where(s => s.AccountId == accountId
                && s.WorkspaceId == null
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.PastDue)
                && s.CurrentPeriodEnd > now)
            .OrderByDescending(s => s.CreatedAt)
            .Take(1)
            .ToListAsync(cancellationToken);

        return subscriptions.Count == 1 ? subscriptions[0] : null;
    }
}
