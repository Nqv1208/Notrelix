using FluentAssertions;
using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Domain.Tests.Billing;

public class PaymentMethodTests
{
    [Fact]
    public void Create_ShouldSucceed_AndRaiseEvent()
    {
        var method = PaymentMethod.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            PaymentProvider.Stripe,
            "pm_123",
            "4242",
            "Visa", 8, 2028, Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            isDefault: true);

        method.Provider.Should().Be(PaymentProvider.Stripe);
        method.Last4.Should().Be("4242");
        method.Brand.Should().Be("Visa");
        method.IsDefault.Should().BeTrue();
        method.Status.Should().Be(PaymentMethodStatus.Active);
        method.DomainEvents.Should().ContainSingle(e => e is PaymentMethodAddedDomainEvent);
    }

    [Fact]
    public void Create_WithEmptyProviderMethodId_ShouldThrow()
    {
        var act = () => PaymentMethod.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            PaymentProvider.PayPal,
            "",
            "0000",
            "Unknown", 8, 2028, Guid.NewGuid(),
            DateTimeOffset.UtcNow);
        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void SetAsDefault_ShouldSetFlag_WhenNotDefault()
    {
        var method = PaymentMethod.Create(Guid.NewGuid(), Guid.NewGuid(), PaymentProvider.Stripe, "pm_1", "4242", "Visa", 8, 2028, Guid.NewGuid(), DateTimeOffset.UtcNow, isDefault: false);
        method.IsDefault.Should().BeFalse();

        method.SetAsDefault(Guid.NewGuid(), DateTimeOffset.UtcNow);

        method.IsDefault.Should().BeTrue();
    }

    [Fact]
    public void UnsetAsDefault_ShouldClearFlag_WhenDefault()
    {
        var method = PaymentMethod.Create(Guid.NewGuid(), Guid.NewGuid(), PaymentProvider.Stripe, "pm_1", "4242", "Visa", 8, 2028, Guid.NewGuid(), DateTimeOffset.UtcNow, isDefault: true);
        method.IsDefault.Should().BeTrue();

        method.UnsetAsDefault(Guid.NewGuid(), DateTimeOffset.UtcNow);

        method.IsDefault.Should().BeFalse();
    }

    [Fact]
    public void Deactivate_ShouldExpireMethod()
    {
        var method = PaymentMethod.Create(Guid.NewGuid(), Guid.NewGuid(), PaymentProvider.Stripe, "pm_1", "4242", "Visa", 8, 2028, Guid.NewGuid(), DateTimeOffset.UtcNow);
        method.Status.Should().Be(PaymentMethodStatus.Active);

        method.Deactivate(Guid.NewGuid(), DateTimeOffset.UtcNow);

        method.Status.Should().Be(PaymentMethodStatus.Expired);
    }

    [Fact]
    public void Reactivate_ShouldRestoreMethod_WhenExpired()
    {
        var method = PaymentMethod.Create(Guid.NewGuid(), Guid.NewGuid(), PaymentProvider.Stripe, "pm_1", "4242", "Visa", 8, 2028, Guid.NewGuid(), DateTimeOffset.UtcNow);
        method.Deactivate(Guid.NewGuid(), DateTimeOffset.UtcNow);

        method.Reactivate(Guid.NewGuid(), DateTimeOffset.UtcNow);

        method.Status.Should().Be(PaymentMethodStatus.Active);
    }

    [Fact]
    public void Remove_KeepsTheRow_AsRemoved_AndNeverDefault()
    {
        var method = PaymentMethod.Create(Guid.NewGuid(), Guid.NewGuid(), PaymentProvider.Stripe, "pm_1", "4242", "Visa", 8, 2028, Guid.NewGuid(), DateTimeOffset.UtcNow, isDefault: true);

        method.Remove(Guid.NewGuid(), DateTimeOffset.UtcNow);

        method.Status.Should().Be(PaymentMethodStatus.Removed);
        method.IsDefault.Should().BeFalse();
        method.WarningAt(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)).Should().Be(PaymentMethodWarning.None);
    }

    [Theory]
    [InlineData(2026, 11, 30, PaymentMethodWarning.None)] // two months before the expiry month
    [InlineData(2026, 12, 1, PaymentMethodWarning.ExpiringSoon)] // the month before the expiry month (January 2027)
    [InlineData(2027, 1, 31, PaymentMethodWarning.ExpiringSoon)] // valid through the end of the expiry month
    [InlineData(2027, 2, 1, PaymentMethodWarning.Expired)]
    public void Warning_FollowsTheExpiryMonth(int year, int month, int day, PaymentMethodWarning expected) =>
        PaymentMethodWarnings.Evaluate(1, 2027, null, new DateTimeOffset(year, month, day, 12, 0, 0, TimeSpan.Zero))
            .Should().Be(expected);

    [Fact]
    public void Warning_ADeclinedChargeOutranksTheExpiry()
    {
        var at = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
        PaymentMethodWarnings.Evaluate(8, 2028, at, at).Should().Be(PaymentMethodWarning.Declined);
        PaymentMethodWarnings.NoticeKey(PaymentMethodWarning.Declined, 8, 2028, at).Should().Be("declined:20261212000000");
        PaymentMethodWarnings.NoticeKey(PaymentMethodWarning.ExpiringSoon, 1, 2027, null).Should().Be("expiring:2027-01");
    }
}
