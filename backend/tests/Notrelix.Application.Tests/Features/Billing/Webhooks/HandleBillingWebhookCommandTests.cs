using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Application.Tests.Features.Billing.Webhooks;

public class HandleBillingWebhookCommandTests
{
    private static readonly VerifiedBillingEvent Verified = new(
        "evt_1", "invoice.paid", DateTimeOffset.UnixEpoch.AddDays(1), "in_1", "{\"id\":\"evt_1\"}");

    private sealed class FixedVerifier(BillingWebhookVerification verification) : IBillingWebhookVerifier
    {
        public BillingWebhookVerification Verify(string rawBody, string? signatureHeader) => verification;
    }

    private sealed class RecordingStore : IBillingWebhookReceiptStore
    {
        public List<VerifiedBillingEvent> Stored { get; } = [];

        public Task<BillingReceiptOutcome> StoreAsync(VerifiedBillingEvent verifiedEvent, CancellationToken cancellationToken)
        {
            Stored.Add(verifiedEvent);
            return Task.FromResult(BillingReceiptOutcome.Stored);
        }
    }

    private static Task<Notrelix.Application.Common.Models.Result> SendAsync(BillingWebhookVerification verification, RecordingStore store) =>
        new HandleBillingWebhookCommandHandler(new FixedVerifier(verification), store)
            .Handle(new HandleBillingWebhookCommand("{}", "t=1,v1=aa"), CancellationToken.None);

    [Fact]
    public async Task WhenNoSecretIsConfigured_TheDeliveryIsRefusedAsNotConfigured_AndNothingIsStored()
    {
        var store = new RecordingStore();

        var result = await SendAsync(new BillingWebhookVerification(BillingWebhookStatus.NotConfigured, null), store);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(HandleBillingWebhookCommandHandler.NotConfigured);
        store.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task AnUnverifiedDelivery_IsRefused_WithTheSameAnswerAsAnyOtherRefusal_AndNothingIsStored()
    {
        var store = new RecordingStore();

        var result = await SendAsync(new BillingWebhookVerification(BillingWebhookStatus.Rejected, null), store);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Contain(HandleBillingWebhookCommandHandler.Rejected);
        store.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task AVerifiedDelivery_IsStoredOnce_AndSucceeds()
    {
        var store = new RecordingStore();

        var result = await SendAsync(new BillingWebhookVerification(BillingWebhookStatus.Verified, Verified), store);

        result.Succeeded.Should().BeTrue();
        store.Stored.Should().ContainSingle().Which.ProviderEventId.Should().Be("evt_1");
    }

    [Fact]
    public async Task AnEmptyBody_IsRefusedAfterTheNotConfiguredCheck_AndNothingIsStored()
    {
        var store = new RecordingStore();
        var handler = new HandleBillingWebhookCommandHandler(new FixedVerifier(new BillingWebhookVerification(BillingWebhookStatus.NotConfigured, null)), store);

        var result = await handler.Handle(new HandleBillingWebhookCommand(string.Empty, null), CancellationToken.None);

        result.Errors.Should().Contain(HandleBillingWebhookCommandHandler.NotConfigured, "a missing secret is answered before the body is judged");
        store.Stored.Should().BeEmpty();
    }

    [Fact]
    public void AnEmptyBody_PassesValidation_SoTheVerifierDecidesIt()
    {
        var validator = new HandleBillingWebhookCommandValidator();

        validator.Validate(new HandleBillingWebhookCommand(string.Empty, "t=1,v1=aa")).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("customer.subscription.created", BillingEventType.SubscriptionCreated)]
    [InlineData("customer.subscription.updated", BillingEventType.SubscriptionUpdated)]
    [InlineData("customer.subscription.deleted", BillingEventType.SubscriptionDeleted)]
    [InlineData("invoice.paid", BillingEventType.InvoicePaid)]
    [InlineData("invoice.finalized", BillingEventType.InvoiceFinalized)]
    [InlineData("invoice.voided", BillingEventType.InvoiceVoided)]
    [InlineData("invoice.marked_uncollectible", BillingEventType.InvoiceUncollectible)]
    [InlineData("invoice.payment_failed", BillingEventType.InvoicePaymentFailed)]
    public void AKnownProviderEventType_MapsToItsBillingType(string providerType, BillingEventType expected) =>
        BillingEventTypeMap.Map(providerType).Should().Be(expected);

    [Theory]
    [InlineData("customer.created")]
    [InlineData("charge.refunded")]
    [InlineData("")]
    public void AnUnknownProviderEventType_HasNoMapping(string providerType) =>
        BillingEventTypeMap.Map(providerType).Should().BeNull();
}
