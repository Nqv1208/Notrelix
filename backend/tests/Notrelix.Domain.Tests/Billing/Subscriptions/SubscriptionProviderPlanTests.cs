using FluentAssertions;
using Notrelix.Domain.Billing;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Domain.Tests.Billing.Subscriptions;

public class SubscriptionProviderPlanTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    private static Subscription Free() =>
        Subscription.Create(Guid.NewGuid(), Guid.NewGuid(), SubscriptionTier.Free, Now, Now.AddDays(30), Actor, Now);

    [Fact]
    public void ApplyProviderPlan_MovesThePlanAndTier_BumpsTheVersionOnce_AndRaisesTheChangeFact()
    {
        var sub = Free();
        var pro = Guid.NewGuid();
        var versionBefore = sub.Version;
        var eventsBefore = sub.DomainEvents.Count();

        sub.ApplyProviderPlan(pro, SubscriptionTier.Pro, Now.AddDays(1)).Should().BeTrue();

        sub.PlanId.Should().Be(pro);
        sub.Tier.Should().Be(SubscriptionTier.Pro);
        sub.Version.Should().Be(versionBefore + 1);
        sub.DomainEvents.Count().Should().Be(eventsBefore + 1);
    }

    [Fact]
    public void ApplyProviderPlan_OnTheSamePlan_IsANoOp()
    {
        var sub = Free();
        var versionBefore = sub.Version;

        sub.ApplyProviderPlan(sub.PlanId, SubscriptionTier.Free, Now.AddDays(1)).Should().BeFalse();

        sub.Version.Should().Be(versionBefore);
    }

    [Fact]
    public void ApplyProviderPlan_OnAnEndedSubscription_IsRefusedAndChangesNothing()
    {
        var sub = Free();
        sub.CancelImmediately(Actor, Now.AddDays(1));
        var planBefore = sub.PlanId;

        var act = () => sub.ApplyProviderPlan(Guid.NewGuid(), SubscriptionTier.Pro, Now.AddDays(2));

        act.Should().Throw<BusinessRuleException>()
            .Which.RuleCode.Should().Be(BillingRuleCodes.Billing_Subscription_CannotChangePlanOfInactive);
        sub.PlanId.Should().Be(planBefore);
    }
}
