using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Trials;

/// <summary>
/// The trial rule (product section 28): 14 days, no card, one per account per plan family, only on a paid self-serve plan. A
/// contract-priced plan (Enterprise) is sold by sales and has no trial; Free needs none.
/// </summary>
public static class BillingTrialPolicy
{
    public const int TrialDays = 14;

    public static bool IsTrialable(BillingPlanDefinition plan) => plan.Tier == SubscriptionTier.Pro;
}

/// <summary>How a trial start ended in the store.</summary>
public enum BillingTrialStartOutcome
{
    /// <summary>The account is now Trialing on the plan.</summary>
    Started,

    /// <summary>The account is already Trialing on this plan family: a repeat of the same request changes nothing.</summary>
    AlreadyTrialing,

    /// <summary>The account already had its one trial of this plan family.</summary>
    TrialUsed,

    /// <summary>The account is on a paid plan, or its subscription is not in a state that can start a trial.</summary>
    NotEligible,
}

public sealed record BillingTrialStartResult(BillingTrialStartOutcome Outcome, DateTimeOffset? TrialEndsAt);

/// <summary>
/// Starts a trial through one owner-defined database function. The tenant login has no write on subscriptions, so the function
/// is the only tenant path that moves a subscription, and it checks the request scope itself.
/// </summary>
public interface IBillingTrialStore
{
    Task<BillingTrialStartResult> StartAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid planId, string planFamily, int trialDays, DateTimeOffset at,
        CancellationToken cancellationToken);
}
