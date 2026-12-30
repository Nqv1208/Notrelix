namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>What the payment provider does with a subscription it bills: end it with its period, keep it, or bill another number of members.</summary>
public interface IBillingSubscriptionProvider
{
    /// <summary>
    /// Asks the provider to end the subscription when its current period ends, or to take that back, once per key. Success means
    /// the provider took the change. The account's own subscription follows the event the provider then sends, never this answer.
    /// </summary>
    Task<BillingProviderResult<ProviderSubscriptionTerms>> SetCancelAtPeriodEndAsync(
        SetProviderCancellation request, CancellationToken cancellationToken);

    /// <summary>
    /// Makes the provider bill this number of members from now on; the rest of the period is prorated on the next invoice. Asks for
    /// nothing when the provider already bills that number, so a repeat is harmless.
    /// </summary>
    Task<BillingProviderResult<ProviderSubscriptionQuantity>> SetQuantityAsync(
        string providerSubscriptionId, int quantity, CancellationToken cancellationToken);

    /// <summary>Every subscription the provider holds for the customer, ended ones too, each as the provider describes it.</summary>
    Task<BillingProviderResult<ProviderSubscriptions>> ListSubscriptionsAsync(
        string providerCustomerId, CancellationToken cancellationToken);
}

/// <summary>The provider's subscription objects, as JSON. They name a payment method by id only.</summary>
public sealed record ProviderSubscriptions(IReadOnlyList<string> Objects);

/// <summary>The number of members the provider bills, as it answered.</summary>
public sealed record ProviderSubscriptionQuantity(int Quantity);

public sealed record SetProviderCancellation(string IdempotencyKey, string ProviderSubscriptionId, bool CancelAtPeriodEnd);

/// <summary>Whether the subscription ends with its period, as the provider answered.</summary>
public sealed record ProviderSubscriptionTerms(bool CancelAtPeriodEnd);
