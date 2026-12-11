using FluentAssertions;
using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Domain.Tests.Billing.BillingEvents;

public class BillingEventImmutabilityTests
{
    private static BillingEvent Receipt(string id = "evt_1", JsonValue? data = null) =>
        BillingEvent.Record(id, "customer.subscription.created", BillingEventType.SubscriptionCreated, data ?? JsonValue.EmptyObject(), DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow);

    [Fact]
    public void Record_ShouldSetReceivedStatus()
    {
        Receipt().Status.Should().Be(BillingEventStatus.Received);
    }

    [Fact]
    public void Record_ShouldStoreRawData()
    {
        var data = JsonValue.EmptyObject();
        Receipt(data: data).RawData.Should().Be(data);
    }

    [Fact]
    public void MarkProcessed_ShouldTransition()
    {
        var evt = Receipt();
        evt.MarkProcessed(Guid.NewGuid(), DateTimeOffset.UtcNow);
        evt.Status.Should().Be(BillingEventStatus.Processed);
    }

    [Fact]
    public void MarkProcessed_NoOp_ShouldNotIncrementVersion()
    {
        var evt = Receipt();
        evt.MarkProcessed(Guid.NewGuid(), DateTimeOffset.UtcNow);
        var before = evt.Version;
        evt.MarkProcessed(Guid.NewGuid(), DateTimeOffset.UtcNow);
        evt.Version.Should().Be(before);
    }

    [Fact]
    public void MarkFailed_ShouldTransition()
    {
        var evt = Receipt();
        evt.MarkFailed("error", Guid.NewGuid(), DateTimeOffset.UtcNow);
        evt.Status.Should().Be(BillingEventStatus.Failed);
        evt.Error.Should().Be("error");
    }

    [Fact]
    public void MarkIgnored_ShouldTransition()
    {
        var evt = Receipt();
        evt.MarkIgnored(null, DateTimeOffset.UtcNow);
        evt.Status.Should().Be(BillingEventStatus.Ignored);
    }

    [Fact]
    public void Create_WithEmptyProviderEventId_ShouldThrow()
    {
        var act = () => Receipt(id: "");
        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void Create_WithNullRawData_ShouldThrow()
    {
        var act = () => BillingEvent.Record("evt_1", "customer.subscription.created", BillingEventType.SubscriptionCreated, null!, DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow);
        act.Should().Throw<BusinessRuleException>();
    }
}
