using FluentAssertions;
using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Domain.Tests.Billing.BillingEvents;

public class BillingEventApplicationStateTests
{
    private readonly DateTimeOffset _now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private BillingEvent Receipt() =>
        BillingEvent.Record("evt_1", "invoice.paid", BillingEventType.InvoicePaid, JsonValue.Create("{}"), _now.AddSeconds(-5), "in_1", _now);

    [Fact]
    public void MarkParked_CountsEachPark()
    {
        var receipt = Receipt();

        receipt.MarkParked("not known yet", null, _now);
        receipt.MarkParked("still not known", null, _now);

        receipt.Status.Should().Be(BillingEventStatus.Parked);
        receipt.ParkAttempts.Should().Be(2);
        receipt.Error.Should().Be("still not known");
    }

    [Fact]
    public void MarkParked_ThenProcessed_IsApplied()
    {
        var receipt = Receipt();
        receipt.MarkParked("not known yet", null, _now);

        receipt.MarkProcessed(null, _now);

        receipt.Status.Should().Be(BillingEventStatus.Processed);
    }

    [Fact]
    public void MarkSuperseded_FromReceived_KeepsTheReceipt()
    {
        var receipt = Receipt();

        receipt.MarkSuperseded(null, _now);

        receipt.Status.Should().Be(BillingEventStatus.Superseded);
    }

    [Fact]
    public void MarkFailed_NeverOverwritesAnAppliedEvent()
    {
        var receipt = Receipt();
        receipt.MarkProcessed(null, _now);

        receipt.MarkFailed("late failure", null, _now);

        receipt.Status.Should().Be(BillingEventStatus.Processed);
        receipt.Error.Should().BeNull();
    }

    [Fact]
    public void MarkSuperseded_OnAnAppliedEvent_IsRefused()
    {
        var receipt = Receipt();
        receipt.MarkProcessed(null, _now);

        receipt.MarkSuperseded(null, _now);

        receipt.Status.Should().Be(BillingEventStatus.Processed);
    }
}
