namespace Notrelix.Application.Features.Billing.Public.Subscription;

/// <summary>
/// Producer-owned subscription decision surface: whether the account has a current active or trialing subscription.
/// Consumers never see a tier, provider status or Billing aggregate; what a plan includes is a capability.
/// </summary>
public interface IBillingSubscriptionFacts
{
    Task<bool> SatisfiesRequirementAsync(Guid accountId, CancellationToken cancellationToken);
}
