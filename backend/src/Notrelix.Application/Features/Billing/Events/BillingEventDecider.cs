using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Rules;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Events;

/// <summary>The state of the subscription an event refers to, as read under lock by the store.</summary>
public sealed record SubscriptionSnapshot(
    SubscriptionStatus Status,
    DateTimeOffset? LastAppliedProviderCreatedAt,
    string? LastAppliedProviderEventId);

public enum BillingEventOutcomeKind
{
    /// <summary>Applied. The status may be unchanged (an event that confirms the current state).</summary>
    Applied,

    /// <summary>Older than the last applied event of its subscription. Changes nothing.</summary>
    Superseded,

    /// <summary>The object it refers to is not known yet. Retried later, with a cap.</summary>
    Parked,

    /// <summary>Cannot be applied (unknown status, missing period, a transition the table forbids). Recorded, not retried.</summary>
    Failed,
}

/// <summary>What the store must do with one event. <see cref="TargetStatus"/> null means the status does not change.</summary>
public sealed record BillingEventDecision(
    BillingEventOutcomeKind Kind,
    SubscriptionStatus? TargetStatus,
    (DateTimeOffset Start, DateTimeOffset End)? Period,
    bool? CancelAtPeriodEnd,
    string? Reason)
{
    public static BillingEventDecision Park(string reason) => new(BillingEventOutcomeKind.Parked, null, null, null, reason);
    public static BillingEventDecision Fail(string reason) => new(BillingEventOutcomeKind.Failed, null, null, null, reason);
    public static BillingEventDecision Supersede() => new(BillingEventOutcomeKind.Superseded, null, null, null, null);
}

/// <summary>
/// The rules that map a provider event to a change of subscription state. Pure: no database, no clock. The store calls it
/// under lock with the subscription it found, and applies what it returns.
/// </summary>
/// <remarks>
/// Event to state change:
/// <list type="bullet">
/// <item>customer.subscription.created, customer.subscription.updated: the provider status, period and cancel flag are applied
/// when the transition is allowed by the closed table.</item>
/// <item>customer.subscription.deleted: Canceled.</item>
/// <item>invoice.paid: Active, only from PastDue, Unpaid or Incomplete; otherwise no status change.</item>
/// <item>invoice.payment_failed: PastDue, only from Active; otherwise no status change (a failed payment on a canceled
/// subscription changes nothing).</item>
/// </list>
/// Plan changes are not applied from events: the provider's price to plan mapping does not exist yet.
/// </remarks>
public static class BillingEventDecider
{
    public static BillingEventDecision Decide(
        BillingEventType type,
        ProviderEventFacts facts,
        SubscriptionSnapshot? subscription,
        DateTimeOffset providerCreatedAt,
        string providerEventId)
    {
        if (type == BillingEventType.Unmapped) return BillingEventDecision.Fail("The event type has no mapping.");
        if (facts.SubscriptionId is null) return BillingEventDecision.Fail("The event does not name a subscription.");
        if (subscription is null) return BillingEventDecision.Park("The subscription is not known yet.");

        if (subscription.LastAppliedProviderCreatedAt is { } last && subscription.LastAppliedProviderEventId is { } lastId)
        {
            var older = providerCreatedAt != last
                ? providerCreatedAt < last
                : string.CompareOrdinal(providerEventId, lastId) <= 0;
            if (older) return BillingEventDecision.Supersede();
        }

        var current = subscription.Status;
        switch (type)
        {
            case BillingEventType.SubscriptionCreated:
            case BillingEventType.SubscriptionUpdated:
                {
                    var target = ProviderEventFacts.MapStatus(facts.ProviderStatus);
                    if (target is null) return BillingEventDecision.Fail($"Unknown provider status '{facts.ProviderStatus ?? "(none)"}'.");
                    if (facts.Period is null) return BillingEventDecision.Fail("The subscription event carries no period.");
                    if (facts.CancelAtPeriodEnd is null) return BillingEventDecision.Fail("The subscription event carries no cancel flag.");
                    if (!SubscriptionStatusTransitions.CanTransition(current, target.Value))
                        return BillingEventDecision.Fail($"The provider moves the subscription from '{current}' to '{target}', which is not allowed.");
                    return new BillingEventDecision(BillingEventOutcomeKind.Applied, target, facts.Period, facts.CancelAtPeriodEnd, null);
                }

            case BillingEventType.SubscriptionDeleted:
                if (!SubscriptionStatusTransitions.CanTransition(current, SubscriptionStatus.Canceled))
                    return BillingEventDecision.Fail($"The provider deletes a subscription that is '{current}'.");
                return new BillingEventDecision(BillingEventOutcomeKind.Applied, SubscriptionStatus.Canceled, null, false, null);

            case BillingEventType.InvoicePaid:
                return current is SubscriptionStatus.PastDue or SubscriptionStatus.Unpaid or SubscriptionStatus.Incomplete
                    ? new BillingEventDecision(BillingEventOutcomeKind.Applied, SubscriptionStatus.Active, null, null, null)
                    : Confirm();

            case BillingEventType.InvoicePaymentFailed:
                return current == SubscriptionStatus.Active
                    ? new BillingEventDecision(BillingEventOutcomeKind.Applied, SubscriptionStatus.PastDue, null, null, null)
                    : Confirm();

            default:
                return BillingEventDecision.Fail("The event type has no mapping.");
        }
    }

    private static BillingEventDecision Confirm() => new(BillingEventOutcomeKind.Applied, null, null, null, null);
}
