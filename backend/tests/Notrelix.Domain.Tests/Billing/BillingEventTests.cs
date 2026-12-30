using FluentAssertions;
using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Domain.Tests.Billing;

public class BillingEventTests
{
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    private readonly Guid _actor = Guid.NewGuid();

    private BillingEvent Receipt(BillingEventType type = BillingEventType.InvoicePaid, string providerType = "invoice.paid") =>
        BillingEvent.Record("evt_123", providerType, type, JsonValue.EmptyObject(), _now.AddSeconds(-5), "in_1", _now);

    [Fact]
    public void Record_WithValidData_ShouldSucceed()
    {
        var rawData = JsonValue.Create("{\"type\":\"invoice.paid\"}");

        var billingEvent = BillingEvent.Record("evt_123", "invoice.paid", BillingEventType.InvoicePaid, rawData, _now.AddSeconds(-5), "in_1", _now);

        billingEvent.ProviderEventId.Should().Be("evt_123");
        billingEvent.ProviderEventType.Should().Be("invoice.paid");
        billingEvent.Type.Should().Be(BillingEventType.InvoicePaid);
        billingEvent.Status.Should().Be(BillingEventStatus.Received);
        billingEvent.ObjectId.Should().Be("in_1");
        billingEvent.ProviderCreatedAt.Should().Be(_now.AddSeconds(-5));
        billingEvent.RawData.Should().Be(rawData);
        billingEvent.ReceivedAt.Should().Be(_now);
        billingEvent.CreatedAt.Should().Be(_now);
        billingEvent.CreatedBy.Should().BeNull("the system wrote the receipt");
        billingEvent.Error.Should().BeNull();
    }

    [Fact]
    public void Record_WithBlankObjectId_StoresNoObjectId()
    {
        var billingEvent = BillingEvent.Record("evt_123", "customer.created", BillingEventType.Unmapped, JsonValue.EmptyObject(), _now, "  ", _now);

        billingEvent.ObjectId.Should().BeNull();
    }

    [Fact]
    public void Record_WithEmptyProviderEventId_ShouldThrow()
    {
        var act = () => BillingEvent.Record("  ", "invoice.paid", BillingEventType.InvoicePaid, JsonValue.EmptyObject(), _now, null, _now);

        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void Record_WithNullRawData_ShouldThrow()
    {
        var act = () => BillingEvent.Record("evt_123", "invoice.paid", BillingEventType.InvoicePaid, null!, _now, null, _now);

        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void MarkProcessed_WhenReceived_ShouldSucceed()
    {
        var billingEvent = Receipt(BillingEventType.SubscriptionCreated, "customer.subscription.created");

        billingEvent.MarkProcessed(_actor, _now.AddMinutes(1));

        billingEvent.Status.Should().Be(BillingEventStatus.Processed);
        billingEvent.UpdatedBy.Should().Be(_actor);
    }

    [Fact]
    public void MarkProcessed_WhenAlreadyProcessed_ShouldBeIdempotent()
    {
        var billingEvent = Receipt(BillingEventType.SubscriptionCreated, "customer.subscription.created");
        billingEvent.MarkProcessed(_actor, _now.AddMinutes(1));
        var versionAfterFirst = billingEvent.Version;

        billingEvent.MarkProcessed(_actor, _now.AddMinutes(2));

        billingEvent.Status.Should().Be(BillingEventStatus.Processed);
        billingEvent.Version.Should().Be(versionAfterFirst);
    }

    [Fact]
    public void MarkFailed_ShouldSetStatusAndError()
    {
        var billingEvent = Receipt(BillingEventType.InvoicePaymentFailed, "invoice.payment_failed");

        billingEvent.MarkFailed("Processing error", _actor, _now.AddMinutes(1));

        billingEvent.Status.Should().Be(BillingEventStatus.Failed);
        billingEvent.Error.Should().Be("Processing error");
    }

    [Fact]
    public void MarkFailed_WhenAlreadyFailed_ShouldBeIdempotent()
    {
        var billingEvent = Receipt(BillingEventType.InvoicePaymentFailed, "invoice.payment_failed");
        billingEvent.MarkFailed("First error", _actor, _now.AddMinutes(1));
        var versionAfterFirst = billingEvent.Version;

        billingEvent.MarkFailed("Second error", _actor, _now.AddMinutes(2));

        billingEvent.Status.Should().Be(BillingEventStatus.Failed);
        billingEvent.Version.Should().Be(versionAfterFirst);
    }

    [Fact]
    public void MarkIgnored_WithNoActor_WhenReceived_ShouldSucceed()
    {
        var billingEvent = Receipt(BillingEventType.Unmapped, "customer.created");

        billingEvent.MarkIgnored(null, _now.AddMinutes(1));

        billingEvent.Status.Should().Be(BillingEventStatus.Ignored);
        billingEvent.UpdatedBy.Should().BeNull();
        billingEvent.UpdatedAt.Should().Be(_now.AddMinutes(1));
    }

    [Fact]
    public void MarkIgnored_WhenNotReceived_ShouldBeIdempotent()
    {
        var billingEvent = Receipt(BillingEventType.SubscriptionDeleted, "customer.subscription.deleted");
        billingEvent.MarkProcessed(_actor, _now.AddMinutes(1));
        var versionAfterProcess = billingEvent.Version;

        billingEvent.MarkIgnored(null, _now.AddMinutes(2));

        billingEvent.Status.Should().Be(BillingEventStatus.Processed);
        billingEvent.Version.Should().Be(versionAfterProcess);
    }
}
