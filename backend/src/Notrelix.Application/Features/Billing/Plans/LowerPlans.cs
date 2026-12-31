using Notrelix.Application.Features.Billing.Provider;

namespace Notrelix.Application.Features.Billing.Plans;

/// <summary>
/// The paid plans a subscription may move down to: self-serve, with a price at the provider, on a lower tier or cheaper on the
/// same tier. <c>ops.request_billing_plan_change_operation</c> holds the same rule.
/// </summary>
public static class LowerPlans
{
    public static IReadOnlyList<BillingPlanDefinition> Of(
        BillingPlanDefinition current, IEnumerable<BillingPlanDefinition> sellable, IBillingSubscriptionProvider provider) =>
        [.. sellable.Where(p => p.PriceAmount > 0
            && p.Code != BillingPlanCatalogReader.DefaultFamily && p.Code != BillingPlanCatalogReader.ContractFamily
            && p.Code != current.Code
            && (p.Tier < current.Tier || p.Tier == current.Tier && p.PriceAmount < current.PriceAmount)
            && provider.CanSell(p.Code))];
}
