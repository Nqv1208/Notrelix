using FluentAssertions;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Domain.Tests.Billing.Subscriptions;

public class SubscriptionProviderStateTests
{
    private readonly DateTimeOffset _now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private readonly Guid _account = Guid.NewGuid();
    private readonly Guid _plan = Guid.NewGuid();

    private Subscription Active() =>
        Subscription.Create(_account, _plan, SubscriptionTier.Free, _now.AddDays(-1), _now.AddDays(29), null, _now);

    private static (DateTimeOffset, DateTimeOffset) Period(DateTimeOffset start) => (start, start.AddDays(30));

    [Fact]
    public void LinkProviderSubscription_SetsTheProviderId_AndRefusesAnotherOne()
    {
        var subscription = Active();

        subscription.LinkProviderSubscription("sub_1", null, _now);
        subscription.LinkProviderSubscription("sub_1", null, _now);

        subscription.ProviderSubscriptionId.Should().Be("sub_1");
        var act = () => subscription.LinkProviderSubscription("sub_2", null, _now);
        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void ApplyProviderState_PastDue_ChangesOnlyTheStatus()
    {
        var subscription = Active();
        var end = subscription.CurrentPeriodEnd;

        var changed = subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now);

        changed.Should().BeTrue();
        subscription.Status.Should().Be(SubscriptionStatus.PastDue);
        subscription.CurrentPeriodEnd.Should().Be(end);
    }

    [Fact]
    public void ApplyProviderState_SameValues_ReportsNoChange()
    {
        var subscription = Active();

        var changed = subscription.ApplyProviderState(SubscriptionStatus.Active, null, false, null, _now);

        changed.Should().BeFalse();
    }

    [Fact]
    public void ApplyProviderState_WithNewPeriod_MovesThePeriod()
    {
        var subscription = Active();
        var (start, end) = Period(_now);

        subscription.ApplyProviderState(SubscriptionStatus.Active, (start, end), true, null, _now);

        subscription.CurrentPeriodStart.Should().Be(start);
        subscription.CurrentPeriodEnd.Should().Be(end);
        subscription.CancelAtPeriodEnd.Should().BeTrue();
    }

    [Fact]
    public void ApplyProviderState_PastDue_CountsFromTheFailure_NotFromItsReport_AndNeverFromTheFuture()
    {
        var late = Active();
        late.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now, _now.AddDays(-3));
        late.PastDueSince.Should().Be(_now.AddDays(-3));
        late.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now.AddDays(1), _now.AddDays(-5));
        late.PastDueSince.Should().Be(_now.AddDays(-3), "one overdue period has one start");

        var skewed = Active();
        skewed.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now, _now.AddMinutes(5));
        skewed.PastDueSince.Should().Be(_now);
    }

    [Fact]
    public void ApplyProviderState_FromCanceled_IsRefusedAndChangesNothing()
    {
        var subscription = Active();
        subscription.ApplyProviderState(SubscriptionStatus.Canceled, null, false, null, _now);

        var act = () => subscription.ApplyProviderState(SubscriptionStatus.Active, null, false, null, _now);

        act.Should().Throw<BusinessRuleException>();
        subscription.Status.Should().Be(SubscriptionStatus.Canceled);
    }

    [Fact]
    public void IsSupersededBy_OlderTime_IsSuperseded()
    {
        var subscription = Active();
        subscription.RecordAppliedProviderEvent(_now, "evt_20", null, _now);

        subscription.IsSupersededBy(_now.AddSeconds(-1), "evt_99").Should().BeTrue();
        subscription.IsSupersededBy(_now.AddSeconds(1), "evt_01").Should().BeFalse();
    }

    [Fact]
    public void IsSupersededBy_SameTime_TieBreaksByEventIdOrdinal()
    {
        var subscription = Active();
        subscription.RecordAppliedProviderEvent(_now, "evt_20", null, _now);

        subscription.IsSupersededBy(_now, "evt_10").Should().BeTrue();
        subscription.IsSupersededBy(_now, "evt_30").Should().BeFalse();
        subscription.IsSupersededBy(_now, "evt_20").Should().BeTrue("the same event never applies twice");
    }

    [Fact]
    public void IsSupersededBy_NothingApplied_IsFalse()
    {
        Active().IsSupersededBy(_now.AddYears(-1), "evt_0").Should().BeFalse();
    }

    [Fact]
    public void RecordAppliedProviderEvent_RefusesAnOlderEvent()
    {
        var subscription = Active();
        subscription.RecordAppliedProviderEvent(_now, "evt_20", null, _now);

        var act = () => subscription.RecordAppliedProviderEvent(_now.AddSeconds(-10), "evt_5", null, _now);

        act.Should().Throw<BusinessRuleException>();
        subscription.LastAppliedProviderEventId.Should().Be("evt_20");
    }

    [Fact]
    public void PastDue_SetsTheStartOnce_AndActiveClearsIt()
    {
        var subscription = Active();

        subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now);
        subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now.AddDays(2));
        Assert.Equal(_now, subscription.PastDueSince);

        subscription.ApplyProviderState(SubscriptionStatus.Active, null, false, null, _now.AddDays(3));
        Assert.Null(subscription.PastDueSince);
    }

    [Fact]
    public void PastDue_IgnoresAnIncomingPeriod()
    {
        var subscription = Active();
        var end = subscription.CurrentPeriodEnd;

        subscription.ApplyProviderState(SubscriptionStatus.PastDue, (_now, _now.AddYears(1)), false, null, _now);

        Assert.Equal(end, subscription.CurrentPeriodEnd);
    }

    [Fact]
    public void Active_MayMoveToUnpaid_AndUnpaidKeepsTheRecord()
    {
        var subscription = Active();

        subscription.ApplyProviderState(SubscriptionStatus.Unpaid, null, false, null, _now);

        Assert.Equal(SubscriptionStatus.Unpaid, subscription.Status);
        Assert.Null(subscription.PastDueSince);
        Assert.Equal(_account, subscription.AccountId);
    }

    [Fact]
    public void ASecondThatReportsTheInvoiceAndTheNewPeriod_AppliesTheWholeSubscriptionLast()
    {
        var subscription = Active();
        subscription.RecordAppliedProviderEvent(_now, "evt_90", null, _now, rank: 1);

        subscription.IsSupersededBy(_now, "evt_10", rank: 2).Should().BeFalse("it carries the state the invoice only hints at");
        subscription.RecordAppliedProviderEvent(_now, "evt_10", null, _now, rank: 2);

        subscription.IsSupersededBy(_now, "evt_99", rank: 1).Should().BeTrue("an invoice of the same second says less");
        subscription.IsSupersededBy(_now.AddSeconds(1), "evt_01", rank: 0).Should().BeFalse("time always comes first");
    }

    [Fact]
    public void AScheduledEnd_ItsWithdrawal_AndTheEndItself_AreSeparateFacts_RaisedOnce()
    {
        var subscription = Active();
        ((IHasDomainEvents)subscription).ClearDomainEvents();

        subscription.ApplyProviderState(SubscriptionStatus.Active, null, true, null, _now);
        subscription.ApplyProviderState(SubscriptionStatus.Active, null, true, null, _now.AddMinutes(1));
        subscription.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<SubscriptionCancellationScheduledDomainEvent>()
            .Which.UpdatedBy.Should().BeNull();
        subscription.CancellationChangedAt.Should().Be(_now, "a repeat is not a second request");

        ((IHasDomainEvents)subscription).ClearDomainEvents();
        subscription.ApplyProviderState(SubscriptionStatus.Active, null, false, null, _now.AddMinutes(2));
        subscription.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<SubscriptionCancellationWithdrawnDomainEvent>();

        subscription.ApplyProviderState(SubscriptionStatus.Active, null, true, null, _now.AddMinutes(3));
        ((IHasDomainEvents)subscription).ClearDomainEvents();
        subscription.ApplyProviderState(SubscriptionStatus.Canceled, null, false, null, _now.AddDays(29));
        subscription.DomainEvents.Should().ContainSingle("the end is not also a withdrawal")
            .Which.Should().BeOfType<SubscriptionCanceledDomainEvent>();
    }

    [Fact]
    public void EnteringAndLeavingPastDue_RaiseTheirFactsOnce()
    {
        var subscription = Active();
        ((IHasDomainEvents)subscription).ClearDomainEvents();

        subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now);
        subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now.AddDays(1));
        subscription.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<SubscriptionPastDueDomainEvent>();

        ((IHasDomainEvents)subscription).ClearDomainEvents();
        subscription.ApplyProviderState(SubscriptionStatus.Active, null, false, null, _now.AddDays(2));
        subscription.ApplyProviderState(SubscriptionStatus.Active, null, false, null, _now.AddDays(3));
        subscription.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<SubscriptionActivatedDomainEvent>();
    }

    [Fact]
    public void TheGrace_CoversWholeDays_AndOnlyThenRefusesNewSeats()
    {
        var subscription = Active();
        subscription.PastDueGraceEnd(14).Should().BeNull("nothing is owed");
        subscription.RefusesNewSeats(14, _now).Should().BeFalse();

        subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, _now);

        // Failed on 12 December at 09:00: the last day of the grace is 26 December, so new members stop on the 27th.
        var end = new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);
        subscription.PastDueGraceEnd(14).Should().Be(end);
        subscription.RefusesNewSeats(14, end.AddSeconds(-1)).Should().BeFalse();
        subscription.RefusesNewSeats(14, end).Should().BeTrue();
        subscription.PastDueGraceEnd(0).Should().Be(_now, "no days means no grace");
        subscription.RefusesNewSeats(0, _now).Should().BeTrue();
    }

    [Fact]
    public void AnUnpaidSubscription_RefusesNewSeatsAtOnce_AndAnEndedOneDoesNot()
    {
        var unpaid = Active();
        unpaid.ApplyProviderState(SubscriptionStatus.Unpaid, null, false, null, _now);
        unpaid.RefusesNewSeats(14, _now).Should().BeTrue();

        var ended = Active();
        ended.ApplyProviderState(SubscriptionStatus.Canceled, null, false, null, _now);
        ended.RefusesNewSeats(14, _now).Should().BeFalse("an ended subscription leaves the account on Free, which has its own limit");
    }
}
