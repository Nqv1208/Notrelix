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
        string providerSubscriptionId, int quantity, CancellationToken cancellationToken, string? providerScheduleId = null);

    /// <summary>True when the plan family has a price at the provider, so a subscription can be moved to it.</summary>
    bool CanSell(string planFamily);

    /// <summary>
    /// Asks the provider to bill the family's price from the end of the current period, and nothing before it. Success means the
    /// provider holds that change; asking again for another family replaces it.
    /// </summary>
    Task<BillingProviderResult<ProviderScheduledChange>> SchedulePlanChangeAsync(
        SchedulePlanChange request, CancellationToken cancellationToken);

    /// <summary>Drops the schedule and leaves the subscription as it is now. One that is already over counts as dropped.</summary>
    Task<BillingProviderResult<ProviderScheduleReleased>> ReleaseScheduleAsync(string providerScheduleId, CancellationToken cancellationToken);

    /// <summary>Every subscription the provider holds for the customer, ended ones too, each as the provider describes it.</summary>
    Task<BillingProviderResult<ProviderSubscriptions>> ListSubscriptionsAsync(
        string providerCustomerId, CancellationToken cancellationToken);
}

/// <summary>The provider's subscription objects, as JSON. They name a payment method by id only.</summary>
public sealed record ProviderSubscriptions(IReadOnlyList<string> Objects);

/// <summary>The number of members the provider bills, as it answered.</summary>
public sealed record ProviderSubscriptionQuantity(int Quantity);

/// <summary>A schedule of the subscription is released first: the provider refuses the flag while one is attached.</summary>
public sealed record SetProviderCancellation(
    string IdempotencyKey, string ProviderSubscriptionId, bool CancelAtPeriodEnd, string? ProviderScheduleId = null);

public sealed record SchedulePlanChange(string IdempotencyKey, string ProviderSubscriptionId, string PlanFamily);

/// <summary>The schedule the provider holds the change in, and when the change happens.</summary>
public sealed record ProviderScheduledChange(string ScheduleId, DateTimeOffset EffectiveAt);

public sealed record ProviderScheduleReleased(string ScheduleId);

/// <summary>Whether the subscription ends with its period, as the provider answered.</summary>
public sealed record ProviderSubscriptionTerms(bool CancelAtPeriodEnd);
