using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Lifecycle;

/// <summary>What the lifecycle worker does with one subscription whose period has ended.</summary>
public enum BillingLifecycleAction
{
    /// <summary>Nothing: the subscription is not the worker's, or its period has not ended.</summary>
    None,

    /// <summary>A trial nobody converted: the account moves to the default Free plan.</summary>
    EndTrial,

    /// <summary>A Free subscription starts its next period. No money is involved.</summary>
    Renew,

    /// <summary>A paid subscription that nothing renews ends and the account falls to Free limits.</summary>
    Expire,

    /// <summary>A scheduled cancellation reached the end of its period: the subscription is canceled and the account falls to Free.</summary>
    Cancel,
}

/// <summary>The facts the decision needs. Nothing else about a subscription changes what the worker does.</summary>
public sealed record BillingLifecycleSnapshot(
    SubscriptionStatus Status,
    SubscriptionTier Tier,
    DateTimeOffset CurrentPeriodEnd,
    bool CancelAtPeriodEnd,
    bool ProviderLinked,
    bool AccountLevel);

/// <summary>
/// The lifecycle policy of subscriptions the platform manages itself, as one pure function of the subscription and the time.
/// A subscription linked to the payment provider is the provider's: its renewal, its trial end and its cancellation arrive as
/// provider events, and the worker never moves its status or period. A scheduled cancellation is applied first and at the boundary
/// only, whatever the plan: this is where a scheduled plan change joins (it decides before <see cref="BillingLifecycleAction.Renew"/>
/// and <see cref="BillingLifecycleAction.Expire"/>). PastDue, Unpaid and Incomplete follow the delinquency rules.
/// </summary>
public static class BillingLifecycleDecider
{
    /// <summary>The length of a Free period. Free costs nothing, so renewing it needs no payment.</summary>
    public const int FreePeriodMonths = 1;

    public static BillingLifecycleAction Decide(BillingLifecycleSnapshot subscription, DateTimeOffset now)
    {
        if (!subscription.AccountLevel || subscription.ProviderLinked) return BillingLifecycleAction.None;
        if (subscription.CurrentPeriodEnd > now) return BillingLifecycleAction.None;

        return subscription.Status switch
        {
            SubscriptionStatus.Trialing or SubscriptionStatus.Active when subscription.CancelAtPeriodEnd => BillingLifecycleAction.Cancel,
            SubscriptionStatus.Trialing => BillingLifecycleAction.EndTrial,
            SubscriptionStatus.Active when subscription.Tier == SubscriptionTier.Free => BillingLifecycleAction.Renew,
            SubscriptionStatus.Active => BillingLifecycleAction.Expire,
            _ => BillingLifecycleAction.None,
        };
    }

    /// <summary>
    /// The next Free period: it continues from the old end; when the worker was down for longer than one period it starts now,
    /// so a renewal never leaves the account on a period that has already ended.
    /// </summary>
    public static (DateTimeOffset Start, DateTimeOffset End) NextFreePeriod(DateTimeOffset previousEnd, DateTimeOffset now)
    {
        var start = previousEnd;
        var end = start.AddMonths(FreePeriodMonths);
        return end > now ? (start, end) : (now, now.AddMonths(FreePeriodMonths));
    }
}
