using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Domain.Billing.Rules;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Events;

/// <summary>
/// The state of the subscription an event refers to, as read under lock by the store. <see cref="OwesAnotherInvoice"/> is true when
/// an open invoice of the subscription, other than the one the event is about, has a failed payment.
/// <see cref="NewerStateApplied"/> is false only when no subscription event newer than this one was applied: what is ahead of it is
/// then an invoice event, which names no plan and no period.
/// </summary>
public sealed record SubscriptionSnapshot(
    SubscriptionStatus Status,
    DateTimeOffset? LastAppliedProviderCreatedAt,
    string? LastAppliedProviderEventId,
    int LastAppliedProviderEventRank = 0,
    bool OwesAnotherInvoice = false,
    bool NewerStateApplied = true);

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
/// when the transition is allowed by the closed table. One that arrives behind a newer invoice event, but behind no newer
/// subscription event, still gives its plan, period and flag when it is active or trialing; the status stays.</item>
/// <item>customer.subscription.deleted: Canceled, whatever arrived before it: the provider never brings a deleted subscription back,
/// so an end that reads as out of order still ends it.</item>
/// <item>invoice.paid: Active, only from PastDue, Unpaid or Incomplete, and only when no other invoice of the subscription is still
/// owed; otherwise no status change. The provider's own subscription event settles any doubt.</item>
/// <item>invoice.payment_failed: PastDue, only from Active; otherwise no status change (a failed payment on a canceled
/// subscription changes nothing).</item>
/// <item>invoice.finalized, invoice.voided, invoice.marked_uncollectible: the invoice only. Every invoice event also creates or
/// updates the account's invoice (<see cref="Invoice.ApplyProgress"/>), next to what it does to the subscription.</item>
/// </list>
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
        if (type is BillingEventType.InvoiceFinalized or BillingEventType.InvoiceVoided or BillingEventType.InvoiceUncollectible)
            return BillingEventDecision.Fail("The event concerns its invoice only.");
        if (facts.SubscriptionId is null) return BillingEventDecision.Fail("The event does not name a subscription.");
        if (subscription is null) return BillingEventDecision.Park("The subscription is not known yet.");

        var current = subscription.Status;
        var ends = type == BillingEventType.SubscriptionDeleted && current is not (SubscriptionStatus.Canceled or SubscriptionStatus.Expired);
        var late = !ends && IsOlder(type, subscription, providerCreatedAt, providerEventId);
        if (late && (!CarriesState(type) || subscription.NewerStateApplied || current is SubscriptionStatus.Canceled or SubscriptionStatus.Expired
            // An unpaid state may not widen the plan of a row that is Active: once it is paid, the provider reports it again as active.
            || ProviderEventFacts.MapStatus(facts.ProviderStatus) is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing)))
            return BillingEventDecision.Supersede();

        switch (type)
        {
            case BillingEventType.SubscriptionCreated:
            case BillingEventType.SubscriptionUpdated:
                {
                    var target = ProviderEventFacts.MapStatus(facts.ProviderStatus);
                    if (target is null) return BillingEventDecision.Fail($"Unknown provider status '{facts.ProviderStatus ?? "(none)"}'.");
                    if (facts.Period is null) return BillingEventDecision.Fail("The subscription event carries no period.");
                    if (facts.CancelAtPeriodEnd is null) return BillingEventDecision.Fail("The subscription event carries no cancel flag.");
                    // The newer invoice event already settled the status; the plan, the period and the flag come only from here.
                    if (late) return new BillingEventDecision(BillingEventOutcomeKind.Applied, null, facts.Period, facts.CancelAtPeriodEnd, null);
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
                    && !subscription.OwesAnotherInvoice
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

    /// <summary>
    /// How much an event says about its subscription, for events of the same provider second: a created subscription, then an invoice
    /// that only names it, then a subscription event with the whole state, then its end. It is compared by
    /// <see cref="Subscription.IsSupersededBy"/> before the event ids, which carry no order of their own.
    /// </summary>
    public static int RankOf(BillingEventType type) => type switch
    {
        BillingEventType.SubscriptionCreated => 0,
        BillingEventType.SubscriptionUpdated => 2,
        BillingEventType.SubscriptionDeleted => 3,
        _ => 1,
    };

    /// <summary>True for an event with the whole state of a subscription that goes on: its plan, period and cancel flag.</summary>
    public static bool CarriesState(BillingEventType type) =>
        type is BillingEventType.SubscriptionCreated or BillingEventType.SubscriptionUpdated;

    /// <summary>The rule of <see cref="Subscription.IsSupersededBy"/>, on the snapshot.</summary>
    private static bool IsOlder(
        BillingEventType type, SubscriptionSnapshot subscription, DateTimeOffset providerCreatedAt, string providerEventId)
    {
        if (subscription.LastAppliedProviderCreatedAt is not { } last || subscription.LastAppliedProviderEventId is not { } lastId) return false;
        if (providerCreatedAt != last) return providerCreatedAt < last;
        var rank = RankOf(type);
        if (rank != subscription.LastAppliedProviderEventRank) return rank < subscription.LastAppliedProviderEventRank;
        return string.CompareOrdinal(providerEventId, lastId) <= 0;
    }

    /// <summary>True for an event of an invoice, whatever it says about a subscription.</summary>
    public static bool IsInvoiceEvent(BillingEventType type) => type is BillingEventType.InvoiceFinalized
        or BillingEventType.InvoicePaid or BillingEventType.InvoicePaymentFailed
        or BillingEventType.InvoiceVoided or BillingEventType.InvoiceUncollectible;

    /// <summary>
    /// True when the event also moves a subscription. An invoice event does only when a payment settled or failed and the invoice
    /// belongs to a subscription; every other invoice event is about the invoice alone.
    /// </summary>
    public static bool ConcernsSubscription(BillingEventType type, ProviderEventFacts facts) =>
        !IsInvoiceEvent(type)
        || (type is BillingEventType.InvoicePaid or BillingEventType.InvoicePaymentFailed
            && (facts.SubscriptionId is not null || facts.Invoice is null));

    /// <summary>
    /// The outcome of an event that is about its invoice alone. The invoice is recorded for the account of the provider customer;
    /// an account that is not known yet is waited for, like an unknown subscription.
    /// </summary>
    public static BillingEventDecision DecideInvoice(
        BillingEventType type, ProviderEventFacts facts, bool accountKnown, InvoiceChange? change)
    {
        if (facts.Invoice is null || facts.Invoice.StatusFor(type) is null)
            return BillingEventDecision.Fail("The event does not carry an issued invoice.");
        if (!accountKnown) return BillingEventDecision.Park("The billing customer is not known yet.");
        return change == InvoiceChange.Superseded ? BillingEventDecision.Supersede() : Confirm();
    }

    private static BillingEventDecision Confirm() => new(BillingEventOutcomeKind.Applied, null, null, null, null);
}
