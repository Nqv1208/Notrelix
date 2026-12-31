using FluentAssertions;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Domain.Tests.Billing;

public class BillingOperationTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private static BillingOperation Checkout() => BillingOperation.Create(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BillingOperationKind.Checkout, Guid.NewGuid(), "Pro", T0);

    [Fact]
    public void ANewOperation_IsPending_WithoutALink()
    {
        var operation = Checkout();

        operation.Status.Should().Be(BillingOperationStatus.Pending);
        operation.PlanFamily.Should().Be("pro");
        operation.LinkAt(T0).Should().BeNull();
    }

    [Fact]
    public void ACheckout_NeedsAPlan_AndAPortalNeedsNone()
    {
        var checkout = () => BillingOperation.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BillingOperationKind.Checkout, null, null, T0);
        checkout.Should().Throw<Exception>();

        BillingOperation.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BillingOperationKind.Portal, null, null, T0)
            .Status.Should().Be(BillingOperationStatus.Pending);
    }

    [Fact]
    public void AClaim_LeasesTheOperation_SoASecondPassCannotTakeIt()
    {
        var operation = Checkout();

        operation.TryClaim(T0).Should().BeTrue();
        operation.Attempts.Should().Be(1);
        operation.TryClaim(T0.AddSeconds(30)).Should().BeFalse("the lease still holds");
        operation.TryClaim(T0 + BillingOperation.ClaimLease).Should().BeTrue("the lease ran out, so a crashed attempt is taken again");
        operation.Attempts.Should().Be(2);
    }

    [Fact]
    public void ASuccess_HandsTheLinkOnlyWhileItIsFresh()
    {
        var operation = Checkout();
        operation.TryClaim(T0);

        operation.MarkSucceeded("https://checkout.stripe.com/c/pay/cs_test_1", T0);

        operation.Status.Should().Be(BillingOperationStatus.Succeeded);
        operation.LinkAt(T0.AddMinutes(1)).Should().Be("https://checkout.stripe.com/c/pay/cs_test_1");
        operation.LinkAt(T0 + BillingOperation.LinkLifetime).Should().BeNull("an expired link is not handed out");
    }

    [Fact]
    public void ARetryableFailure_WaitsWithAGrowingDelay_AndKeepsTheOperationPending()
    {
        var operation = Checkout();
        operation.TryClaim(T0);
        operation.RetryLater("billing.provider.unavailable", T0);
        var first = operation.LeaseUntil!.Value;

        operation.Status.Should().Be(BillingOperationStatus.Pending);
        operation.TryClaim(T0).Should().BeFalse("it waits before the next attempt");
        operation.TryClaim(first).Should().BeTrue();
        operation.RetryLater("billing.provider.unavailable", first);
        (operation.LeaseUntil!.Value - first).Should().BeGreaterThan(first - T0);
    }

    [Fact]
    public void AfterTheLastAttempt_ANeverSettledOperation_IsUnknown_NotRetriedBlindly()
    {
        var operation = Checkout();
        var now = T0;
        for (var i = 0; i < BillingOperation.MaxAttempts; i++)
        {
            operation.TryClaim(now).Should().BeTrue();
            if (i < BillingOperation.MaxAttempts - 1)
            {
                operation.RetryLater("billing.provider.unavailable", now);
                now = operation.LeaseUntil!.Value;
            }
        }

        operation.RetryLater("billing.provider.unavailable", now);

        operation.Status.Should().Be(BillingOperationStatus.Unknown);
        operation.TryClaim(now.AddDays(1)).Should().BeFalse();
        operation.ErrorCode.Should().Be("billing.provider.unavailable");
    }

    [Fact]
    public void ACrashedLastAttempt_BecomesUnknownAtTheNextClaim()
    {
        var operation = Checkout();
        var now = T0;
        for (var i = 0; i < BillingOperation.MaxAttempts; i++)
        {
            operation.TryClaim(now).Should().BeTrue();
            now += BillingOperation.ClaimLease;
        }

        operation.TryClaim(now).Should().BeFalse();

        operation.Status.Should().Be(BillingOperationStatus.Unknown);
    }

    [Theory]
    [InlineData(BillingOperationKind.InvoicePayment)]
    [InlineData(BillingOperationKind.SubscriptionCancel)]
    public void AnOperationThatMovesMoneyOrTheSubscription_IsNeverGivenUp_AndIsAskedAboutAtMostHourly(BillingOperationKind kind)
    {
        var operation = BillingOperation.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), kind, null, null, T0, Guid.NewGuid(), Guid.NewGuid());
        var now = T0;
        for (var i = 0; i < BillingOperation.MaxAttempts * 6; i++)
        {
            operation.TryClaim(now).Should().BeTrue();
            operation.RetryLater("billing.provider.unavailable", now);
            (operation.LeaseUntil!.Value - now).Should().BeLessThanOrEqualTo(BillingOperation.LongestWait);
            now = operation.LeaseUntil.Value;
        }

        operation.Status.Should().Be(BillingOperationStatus.Pending);
    }

    [Fact]
    public void ASettledOperation_NeverChangesAgain()
    {
        var failed = Checkout();
        failed.TryClaim(T0);
        failed.MarkFailed("billing.provider.rejected", T0);
        failed.MarkSucceeded("https://checkout.stripe.com/x", T0);
        failed.RetryLater("billing.provider.unavailable", T0);
        failed.Status.Should().Be(BillingOperationStatus.Failed);
        failed.LinkAt(T0).Should().BeNull();

        var done = Checkout();
        done.TryClaim(T0);
        done.MarkSucceeded("https://checkout.stripe.com/x", T0);
        done.MarkFailed("billing.provider.rejected", T0);
        done.MarkUnknown(T0);
        done.Status.Should().Be(BillingOperationStatus.Succeeded);
    }

    private static BillingOperation OfInvoice(BillingOperationKind kind) => BillingOperation.Create(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), kind, null, null, T0, Guid.NewGuid());

    [Theory]
    [InlineData(BillingOperationKind.InvoicePayment)]
    [InlineData(BillingOperationKind.InvoiceDocument)]
    public void AnInvoiceOperation_NamesItsInvoice(BillingOperationKind kind)
    {
        var without = () => BillingOperation.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), kind, null, null, T0);
        without.Should().Throw<Exception>();
        OfInvoice(kind).InvoiceId.Should().NotBeNull();
    }

    [Fact]
    public void OnlyAPaymentAttempt_CanSucceedWithoutALink()
    {
        var payment = OfInvoice(BillingOperationKind.InvoicePayment);
        payment.MarkSucceeded(null, T0);
        payment.Status.Should().Be(BillingOperationStatus.Succeeded);
        payment.ExpiresAt.Should().BeNull();

        var document = OfInvoice(BillingOperationKind.InvoiceDocument);
        var act = () => document.MarkSucceeded(null, T0);
        act.Should().Throw<Exception>();
        document.Status.Should().Be(BillingOperationStatus.Pending, "a refused settlement changes nothing");
    }

    [Fact]
    public void APaymentAttempt_AwaitsItsSettlement_UntilAFailureIsReported_OrTheWaitEnds()
    {
        var payment = OfInvoice(BillingOperationKind.InvoicePayment);
        payment.AwaitsSettlement(null, T0.AddDays(1)).Should().BeTrue("an attempt not made yet is always pending");

        payment.MarkSucceeded(null, T0.AddSeconds(5));
        payment.AwaitsSettlement(null, T0.AddMinutes(10)).Should().BeTrue("the provider took it and has not reported the result");
        payment.AwaitsSettlement(T0.AddMinutes(-5), T0.AddMinutes(10)).Should().BeTrue("a failure from before the attempt says nothing about it");
        payment.AwaitsSettlement(T0.AddMinutes(1), T0.AddMinutes(10)).Should().BeFalse();
        payment.AwaitsSettlement(null, T0 + BillingOperation.SettlementWait).Should().BeFalse();
    }

    [Fact]
    public void AnUnknownAttemptIsStillPending_ARefusedOneOrAPageToOpenIsNot()
    {
        var unknown = OfInvoice(BillingOperationKind.InvoicePayment);
        unknown.MarkUnknown(T0);
        unknown.AwaitsSettlement(null, T0.AddMinutes(1)).Should().BeTrue();

        var refused = OfInvoice(BillingOperationKind.InvoicePayment);
        refused.MarkFailed("billing.provider.declined", T0);
        refused.AwaitsSettlement(null, T0.AddMinutes(1)).Should().BeFalse();

        var page = OfInvoice(BillingOperationKind.InvoicePayment);
        page.MarkSucceeded("https://invoice.stripe.com/i/acct_1/test_1", T0);
        page.AwaitsSettlement(null, T0.AddMinutes(1)).Should().BeFalse();

        OfInvoice(BillingOperationKind.InvoiceDocument).AwaitsSettlement(null, T0).Should().BeFalse();
    }

    private static Subscription Billed(bool ending = false)
    {
        var subscription = Subscription.Create(Guid.NewGuid(), Guid.NewGuid(), SubscriptionTier.Pro, T0.AddDays(-1), T0.AddDays(29), null, T0.AddDays(-1));
        if (ending) subscription.ApplyProviderState(SubscriptionStatus.Active, null, true, null, T0.AddHours(-2));
        return subscription;
    }

    private static BillingOperation Change(BillingOperationKind kind, Subscription subscription) => BillingOperation.Create(
        Guid.NewGuid(), subscription.AccountId, Guid.NewGuid(), Guid.NewGuid(), kind, null, null, T0, subscriptionId: subscription.Id);

    [Theory]
    [InlineData(BillingOperationKind.SubscriptionCancel, false)]
    [InlineData(BillingOperationKind.SubscriptionResume, true)]
    public void AChangeOfTheSubscription_AwaitsTheProvidersReport_AndEndsWithIt(BillingOperationKind kind, bool ending)
    {
        var subscription = Billed(ending);
        var change = Change(kind, subscription);
        change.AwaitsCancellationChange(subscription, T0.AddDays(1)).Should().BeTrue("a request not sent yet is always pending");

        change.MarkSucceeded(null, T0.AddSeconds(5));
        change.AwaitsCancellationChange(subscription, T0.AddMinutes(10)).Should().BeTrue("the provider took it and has not reported it");
        change.AwaitsCancellationChange(subscription, T0 + BillingOperation.SettlementWait).Should().BeFalse("nobody waits for ever");

        subscription.ApplyProviderState(SubscriptionStatus.Active, null, !ending, null, T0.AddMinutes(1));
        change.AwaitsCancellationChange(subscription, T0.AddMinutes(10)).Should().BeFalse();

        subscription.ApplyProviderState(SubscriptionStatus.Active, null, ending, null, T0.AddMinutes(2));
        change.AwaitsCancellationChange(subscription, T0.AddMinutes(10)).Should().BeFalse("a later change does not reopen an answered request");
    }

    [Fact]
    public void ARefusedChange_OrOneOfAnotherSubscription_IsNotAwaited()
    {
        var subscription = Billed();
        var refused = Change(BillingOperationKind.SubscriptionCancel, subscription);
        refused.MarkFailed("billing.provider.rejected", T0);
        refused.AwaitsCancellationChange(subscription, T0).Should().BeFalse();

        var unknown = Change(BillingOperationKind.SubscriptionCancel, subscription);
        unknown.MarkUnknown(T0);
        unknown.AwaitsCancellationChange(subscription, T0.AddMinutes(1)).Should().BeTrue("the provider may have taken it");

        Change(BillingOperationKind.SubscriptionCancel, Billed()).AwaitsCancellationChange(subscription, T0).Should().BeFalse();
        OfInvoice(BillingOperationKind.InvoicePayment).AwaitsCancellationChange(subscription, T0).Should().BeFalse();
        var unnamed = () => BillingOperation.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BillingOperationKind.SubscriptionResume, null, null, T0);
        unnamed.Should().Throw<Exception>();
    }
}
