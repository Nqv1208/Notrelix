namespace Notrelix.Application.Common.Requests.Gates;

/// <summary>
/// Marker for requests that require an active subscription. The access-facts provider resolves the decision through the
/// Billing-owned <c>IBillingSubscriptionFacts</c> seam into <c>AccessFacts.SubscriptionRequirementSatisfied</c>. It names no
/// tier: what a plan includes is asked as a capability, with <see cref="IRequireFeature"/>.
/// </summary>
public interface IRequireSubscription
{
}
