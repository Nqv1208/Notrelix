using System.Reflection;
using FluentAssertions;
using Notrelix.Domain.Billing;
using Notrelix.Domain.Billing.Rules;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Domain.Tests.Billing.Subscriptions;

/// <summary>Ending a trial and the worker's null actor, against the closed status table.</summary>
public class SubscriptionTrialEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid FreePlan = Guid.NewGuid();

    [Fact]
    public void EndTrial_MovesTheTrialingSubscriptionToTheFallbackPlanAsActive()
    {
        var sub = SubscriptionIn(SubscriptionStatus.Trialing);
        var version = sub.Version;

        sub.EndTrial(FreePlan, SubscriptionTier.Free, Now, Now.AddMonths(1), null, Now);

        sub.Status.Should().Be(SubscriptionStatus.Active);
        sub.PlanId.Should().Be(FreePlan);
        sub.Tier.Should().Be(SubscriptionTier.Free);
        sub.CurrentPeriodStart.Should().Be(Now);
        sub.CurrentPeriodEnd.Should().Be(Now.AddMonths(1));
        sub.Version.Should().Be(version + 1);
        sub.DomainEvents.Should().ContainSingle(e => e is SubscriptionChangedDomainEvent);
    }

    [Fact]
    public void EndTrial_KeepsTheTrialedFamilies()
    {
        var sub = SubscriptionIn(SubscriptionStatus.Trialing);
        typeof(Subscription).GetProperty(nameof(Subscription.TrialedPlanFamilies))!.GetSetMethod(nonPublic: true)!
            .Invoke(sub, [new[] { "pro" }]);

        sub.EndTrial(FreePlan, SubscriptionTier.Free, Now, Now.AddMonths(1), null, Now);

        sub.TrialedPlanFamilies.Should().Equal("pro");
    }

    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Unpaid)]
    [InlineData(SubscriptionStatus.Incomplete)]
    [InlineData(SubscriptionStatus.Canceled)]
    [InlineData(SubscriptionStatus.Expired)]
    public void EndTrial_FromAnyOtherStatus_IsRefusedAndChangesNothing(SubscriptionStatus status)
    {
        var sub = SubscriptionIn(status);
        var version = sub.Version;
        var plan = sub.PlanId;

        var act = () => sub.EndTrial(FreePlan, SubscriptionTier.Free, Now, Now.AddMonths(1), null, Now);

        act.Should().Throw<BusinessRuleException>().Which.RuleCode.Should().Be(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition);
        sub.Status.Should().Be(status);
        sub.PlanId.Should().Be(plan);
        sub.Version.Should().Be(version);
        sub.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void EndTrial_NeedsAPeriodThatStartsBeforeItEnds()
    {
        var sub = SubscriptionIn(SubscriptionStatus.Trialing);

        var act = () => sub.EndTrial(FreePlan, SubscriptionTier.Free, Now, Now, null, Now);

        act.Should().Throw<BusinessRuleException>().Which.RuleCode.Should().Be(BillingRuleCodes.Billing_Subscription_PeriodStartMustBeBeforeEnd);
    }

    [Fact]
    public void TheWorkerRenewsAndExpiresWithoutAnActor_ButNeverWithAnEmptyOne()
    {
        var renewed = SubscriptionIn(SubscriptionStatus.Active);
        renewed.Renew(Now, Now.AddMonths(1), null, Now);
        renewed.CurrentPeriodEnd.Should().Be(Now.AddMonths(1));
        renewed.DomainEvents.Should().ContainSingle(e => e is SubscriptionRenewedDomainEvent);

        var expired = SubscriptionIn(SubscriptionStatus.Active);
        expired.Expire(null, Now);
        expired.Status.Should().Be(SubscriptionStatus.Expired);

        var act = () => SubscriptionIn(SubscriptionStatus.Active).Expire(Guid.Empty, Now);
        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void ARepeatedExpiryIsANoOp()
    {
        var sub = SubscriptionIn(SubscriptionStatus.Active);
        sub.Expire(null, Now);
        var version = sub.Version;
        ((IHasDomainEvents)sub).ClearDomainEvents();

        sub.Expire(null, Now.AddMinutes(1));

        sub.Version.Should().Be(version);
        sub.DomainEvents.Should().BeEmpty();
    }

    // Trialing has no creation path in the aggregate: only the bounded database function starts a trial. The status is
    // loaded the way persistence restores it, through the private setter.
    private static Subscription SubscriptionIn(SubscriptionStatus status)
    {
        var sub = Subscription.Create(Guid.NewGuid(), Guid.NewGuid(), SubscriptionTier.Pro, Now.AddDays(-14), Now, Guid.NewGuid(), Now.AddDays(-14));
        typeof(Subscription).GetProperty(nameof(Subscription.Status), BindingFlags.Instance | BindingFlags.Public)!
            .GetSetMethod(nonPublic: true)!.Invoke(sub, [status]);
        ((IHasDomainEvents)sub).ClearDomainEvents();
        return sub;
    }
}
