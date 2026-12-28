using Notrelix.Application.Features.Billing.Events;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Tests.Features.Billing.Events;

public class BillingEventDeciderTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly (DateTimeOffset, DateTimeOffset) Period = (Created, Created.AddDays(30));

    private static ProviderEventFacts Subscription(string status, bool cancel = false) =>
        new("cus_1", "sub_1", status, Period, cancel);

    private static ProviderEventFacts Invoice() => new("cus_1", "sub_1", null, null, null);

    private static SubscriptionSnapshot Current(SubscriptionStatus status, DateTimeOffset? lastAt = null, string? lastId = null) =>
        new(status, lastAt, lastId);

    [Fact]
    public void UnknownSubscription_IsParked_NotDropped()
    {
        var decision = BillingEventDecider.Decide(BillingEventType.SubscriptionCreated, Subscription("active"), null, Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Parked);
    }

    [Fact]
    public void EventWithoutSubscriptionObject_Fails()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.InvoicePaid, new ProviderEventFacts("cus_1", null, null, null, null), Current(SubscriptionStatus.Active), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Failed);
    }

    [Fact]
    public void SubscriptionCreated_Active_AppliesStatusPeriodAndFlag()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.SubscriptionCreated, Subscription("active", cancel: true), Current(SubscriptionStatus.Trialing), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().Be(SubscriptionStatus.Active);
        decision.Period.Should().Be(Period);
        decision.CancelAtPeriodEnd.Should().BeTrue();
    }

    [Fact]
    public void SubscriptionUpdated_UnknownProviderStatus_Fails()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.SubscriptionUpdated, Subscription("paused"), Current(SubscriptionStatus.Active), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Failed);
    }

    [Fact]
    public void SubscriptionUpdated_ReactivatingACanceledSubscription_Fails_AndStaysCanceled()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.SubscriptionUpdated, Subscription("active"), Current(SubscriptionStatus.Canceled), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Failed);
        decision.TargetStatus.Should().BeNull();
    }

    [Fact]
    public void SubscriptionDeleted_Cancels()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.SubscriptionDeleted, Subscription("canceled"), Current(SubscriptionStatus.Active), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().Be(SubscriptionStatus.Canceled);
    }

    [Fact]
    public void InvoicePaid_FromPastDue_ReturnsToActive()
    {
        var decision = BillingEventDecider.Decide(BillingEventType.InvoicePaid, Invoice(), Current(SubscriptionStatus.PastDue), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().Be(SubscriptionStatus.Active);
    }

    [Fact]
    public void InvoicePaid_OnActive_ConfirmsWithoutStatusChange()
    {
        var decision = BillingEventDecider.Decide(BillingEventType.InvoicePaid, Invoice(), Current(SubscriptionStatus.Active), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().BeNull();
    }

    [Fact]
    public void InvoicePaymentFailed_OnActive_MarksPastDue()
    {
        var decision = BillingEventDecider.Decide(BillingEventType.InvoicePaymentFailed, Invoice(), Current(SubscriptionStatus.Active), Created, "evt_1");

        decision.TargetStatus.Should().Be(SubscriptionStatus.PastDue);
    }

    [Fact]
    public void InvoicePaymentFailed_OnCanceled_ChangesNothing()
    {
        var decision = BillingEventDecider.Decide(BillingEventType.InvoicePaymentFailed, Invoice(), Current(SubscriptionStatus.Canceled), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().BeNull();
    }

    [Fact]
    public void OlderThanLastApplied_IsSuperseded_AndChangesNothing()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.InvoicePaymentFailed, Invoice(),
            Current(SubscriptionStatus.Active, Created, "evt_20"), Created.AddSeconds(-1), "evt_99");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Superseded);
        decision.TargetStatus.Should().BeNull();
    }

    [Fact]
    public void SameTimeAndKind_TieBreaksByEventIdOrdinal()
    {
        var afterAnInvoice = Current(SubscriptionStatus.Active, Created, "evt_20") with
        {
            LastAppliedProviderEventRank = BillingEventDecider.RankOf(BillingEventType.InvoicePaid)
        };
        var lower = BillingEventDecider.Decide(BillingEventType.InvoicePaymentFailed, Invoice(), afterAnInvoice, Created, "evt_10");
        var higher = BillingEventDecider.Decide(BillingEventType.InvoicePaymentFailed, Invoice(), afterAnInvoice, Created, "evt_30");

        lower.Kind.Should().Be(BillingEventOutcomeKind.Superseded);
        higher.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        higher.TargetStatus.Should().Be(SubscriptionStatus.PastDue);
    }

    [Fact]
    public void UnmappedType_Fails_AndNeverChangesState()
    {
        var decision = BillingEventDecider.Decide(BillingEventType.Unmapped, Invoice(), Current(SubscriptionStatus.Active), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Failed);
    }

    [Fact]
    public void SubscriptionUpdated_Unpaid_FromActive_IsApplied()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.SubscriptionUpdated, Subscription("unpaid"), Current(SubscriptionStatus.Active), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().Be(SubscriptionStatus.Unpaid);
    }

    [Fact]
    public void AnOlderActiveEvent_CannotResurrectAnUnpaidSubscription()
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.SubscriptionUpdated, Subscription("active"),
            Current(SubscriptionStatus.Unpaid, Created, "evt_50"), Created.AddSeconds(-30), "evt_10");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Superseded);
        decision.TargetStatus.Should().BeNull();
    }

    private static ProviderEventFacts OfInvoice(string? subscriptionId, InvoiceStatus? status) =>
        new("cus_1", subscriptionId, null, null, null, Invoice: new ProviderInvoiceFacts(
            new IssuedInvoiceFacts("in_1", "NTX-1", Money.Create(1m, "VND"), 1m, 1m, null, null, Created, null, null, null, [], false), status, 0, null));

    [Theory]
    [InlineData(BillingEventType.InvoiceFinalized, "sub_1", false)]
    [InlineData(BillingEventType.InvoiceVoided, "sub_1", false)]
    [InlineData(BillingEventType.InvoiceUncollectible, "sub_1", false)]
    [InlineData(BillingEventType.InvoicePaid, "sub_1", true)]
    [InlineData(BillingEventType.InvoicePaymentFailed, "sub_1", true)]
    [InlineData(BillingEventType.InvoicePaid, null, false)]
    [InlineData(BillingEventType.InvoicePaymentFailed, null, false)]
    [InlineData(BillingEventType.SubscriptionUpdated, "sub_1", true)]
    public void OnlyASettledOrFailedPaymentOfASubscriptionInvoice_ConcernsTheSubscription(BillingEventType type, string? subscriptionId, bool expected) =>
        BillingEventDecider.ConcernsSubscription(type, OfInvoice(subscriptionId, InvoiceStatus.Open)).Should().Be(expected);

    [Fact]
    public void AnInvoiceEvent_WaitsForItsAccount_ThenFollowsTheInvoice()
    {
        var facts = OfInvoice(null, InvoiceStatus.Open);

        BillingEventDecider.DecideInvoice(BillingEventType.InvoiceFinalized, facts, accountKnown: false, null).Kind
            .Should().Be(BillingEventOutcomeKind.Parked);
        BillingEventDecider.DecideInvoice(BillingEventType.InvoiceFinalized, facts, accountKnown: true, InvoiceChange.None).Kind
            .Should().Be(BillingEventOutcomeKind.Applied);
        BillingEventDecider.DecideInvoice(BillingEventType.InvoiceFinalized, facts, accountKnown: true, InvoiceChange.Superseded).Kind
            .Should().Be(BillingEventOutcomeKind.Superseded);
    }

    [Fact]
    public void AnInvoiceEvent_WithoutAnIssuedInvoice_Fails()
    {
        BillingEventDecider.DecideInvoice(BillingEventType.InvoiceFinalized, Invoice(), accountKnown: true, null).Kind
            .Should().Be(BillingEventOutcomeKind.Failed);
        BillingEventDecider.DecideInvoice(BillingEventType.InvoiceFinalized, OfInvoice(null, InvoiceStatus.Draft), accountKnown: true, null).Kind
            .Should().Be(BillingEventOutcomeKind.Failed, "a draft is not issued");
    }

    [Fact]
    public void ASubscriptionUpdate_OfTheSameSecondAsThePaidInvoice_IsApplied_WhateverTheirIds()
    {
        // One renewal reports both in one second. The invoice event was applied first and its id sorts last.
        var afterInvoice = new SubscriptionSnapshot(
            SubscriptionStatus.Active, Created, "evt_9", BillingEventDecider.RankOf(BillingEventType.InvoicePaid));

        var decision = BillingEventDecider.Decide(BillingEventType.SubscriptionUpdated, Subscription("active"), afterInvoice, Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.Period.Should().Be(Period, "without it a paying account would stay on the period that ended");

        var afterUpdate = afterInvoice with { LastAppliedProviderEventId = "evt_1", LastAppliedProviderEventRank = BillingEventDecider.RankOf(BillingEventType.SubscriptionUpdated) };
        BillingEventDecider.Decide(BillingEventType.InvoicePaymentFailed, Invoice(), afterUpdate, Created, "evt_9")
            .Kind.Should().Be(BillingEventOutcomeKind.Superseded);
    }

    [Theory]
    [InlineData(BillingEventType.SubscriptionCreated, SubscriptionStatus.Active)]
    [InlineData(BillingEventType.SubscriptionUpdated, SubscriptionStatus.PastDue)]
    public void ASubscriptionState_BehindOnlyAnInvoiceEvent_IsApplied_AndKeepsTheStatusOfTheInvoice(
        BillingEventType type, SubscriptionStatus current)
    {
        var afterInvoice = new SubscriptionSnapshot(
            current, Created, "evt_9", BillingEventDecider.RankOf(BillingEventType.InvoicePaid), NewerStateApplied: false);

        var decision = BillingEventDecider.Decide(type, Subscription("active"), afterInvoice, Created.AddSeconds(-1), "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied, "only this event carries the plan and the period");
        decision.Period.Should().Be(Period);
        decision.TargetStatus.Should().BeNull("the invoice event is newer and already settled the status");

        BillingEventDecider.Decide(type, Subscription("active"), afterInvoice with { NewerStateApplied = true }, Created.AddSeconds(-1), "evt_1")
            .Kind.Should().Be(BillingEventOutcomeKind.Superseded);
        BillingEventDecider.Decide(
                type, Subscription("active"), afterInvoice with { Status = SubscriptionStatus.Canceled }, Created.AddSeconds(-1), "evt_1")
            .Kind.Should().Be(BillingEventOutcomeKind.Superseded, "an ended subscription does not change");
        foreach (var unpaid in new[] { "incomplete", "past_due", "unpaid" })
            BillingEventDecider.Decide(type, Subscription(unpaid), afterInvoice, Created.AddSeconds(-1), "evt_1")
                .Kind.Should().Be(BillingEventOutcomeKind.Superseded, "an unpaid state never opens a plan late");
    }

    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Unpaid)]
    public void AnEnd_IsAppliedEvenWhenALaterEventWasAppliedFirst(SubscriptionStatus current)
    {
        var decision = BillingEventDecider.Decide(
            BillingEventType.SubscriptionDeleted, Subscription("canceled"), Current(current, Created.AddMinutes(5), "evt_9"), Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().Be(SubscriptionStatus.Canceled);
    }

    [Fact]
    public void ARepeatedEnd_ChangesNothing() =>
        BillingEventDecider.Decide(
                BillingEventType.SubscriptionDeleted, Subscription("canceled"),
                new SubscriptionSnapshot(SubscriptionStatus.Canceled, Created, "evt_9", BillingEventDecider.RankOf(BillingEventType.SubscriptionDeleted)),
                Created, "evt_1")
            .Kind.Should().Be(BillingEventOutcomeKind.Superseded);

    [Theory]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Unpaid)]
    public void APaidInvoice_DoesNotEndTheOverdueState_WhileAnotherOneIsOwed(SubscriptionStatus current)
    {
        var owing = new SubscriptionSnapshot(current, null, null, OwesAnotherInvoice: true);

        var decision = BillingEventDecider.Decide(BillingEventType.InvoicePaid, Invoice(), owing, Created, "evt_1");

        decision.Kind.Should().Be(BillingEventOutcomeKind.Applied);
        decision.TargetStatus.Should().BeNull("the overdue invoice is still open");
        BillingEventDecider.Decide(BillingEventType.InvoicePaid, Invoice(), owing with { OwesAnotherInvoice = false }, Created, "evt_1")
            .TargetStatus.Should().Be(SubscriptionStatus.Active);
    }
}
