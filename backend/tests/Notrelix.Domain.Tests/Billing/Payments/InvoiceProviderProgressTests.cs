using FluentAssertions;
using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Domain.Tests.Billing;

/// <summary>An issued invoice written once, and its state moved by provider facts that arrive twice, late or out of order.</summary>
public class InvoiceProviderProgressTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Account = Guid.Parse("3f1c2a4e-5b6d-4e7f-8a9b-0c1d2e3f4a5b");

    private static IssuedInvoiceFacts Facts(params IssuedInvoiceLine[] lines) => new(
        "in_1", "NTX-0001", Money.Create(1_068_000m, "VND"), 1_000_000m, 1_068_000m, null, 0m, T0, null, "Lumen Co", "0312345678",
        lines.Length > 0 ? lines : [new IssuedInvoiceLine("12 x Pro", 12, 89_000m, 1_068_000m, T0, T0.AddDays(30))], false);

    private static Invoice Recorded()
    {
        var invoice = Invoice.RecordIssued(Account, null, Facts(), T0.AddMinutes(1));
        ((IHasDomainEvents)invoice).ClearDomainEvents();
        return invoice;
    }

    private static InvoiceProgress At(
        InvoiceStatus status, int seconds, string eventId, int attempts = 0, bool failed = false, DateTimeOffset? paidAt = null) =>
        new(status, attempts, failed, paidAt, T0.AddSeconds(seconds), eventId);

    [Fact]
    public void RecordIssued_KeepsEverythingTheInvoiceSays_AndIsOpen()
    {
        var invoice = Invoice.RecordIssued(Account, null, Facts(
            new IssuedInvoiceLine("Unused time on Free", null, null, -20_000m, T0, null),
            new IssuedInvoiceLine("  12 x Pro  ", 12, 89_000m, 1_088_000m, T0, T0.AddDays(30))), T0.AddMinutes(1));

        invoice.Status.Should().Be(InvoiceStatus.Open);
        invoice.ProviderInvoiceId.Should().Be("in_1");
        invoice.IssuedAt.Should().Be(T0, "the provider's issue time, not the time it was learned");
        invoice.DueAt.Should().BeNull();
        invoice.AmountDue.Should().Be(1_000_000m);
        invoice.Tax.Should().Be(0m);
        invoice.Discount.Should().BeNull();
        invoice.BuyerName.Should().Be("Lumen Co");
        invoice.Lines.Select(l => (l.Position, l.Description, l.Quantity, l.UnitAmount, l.Amount, l.Currency)).Should().Equal(
            (0, "Unused time on Free", null, null, -20_000m, "VND"),
            (1, "12 x Pro", 12m, 89_000m, 1_088_000m, "VND"));
        invoice.DomainEvents.Select(e => e.GetType()).Should().Equal(typeof(InvoiceCreatedDomainEvent), typeof(InvoiceIssuedDomainEvent));
    }

    [Fact]
    public void APaidFact_SettlesOnce_AndNothingAfterItChangesTheInvoice()
    {
        var invoice = Recorded();

        invoice.ApplyProgress(At(InvoiceStatus.Paid, 10, "evt_2", 1, paidAt: T0.AddSeconds(9)), T0.AddMinutes(2)).Should().Be(InvoiceChange.Paid);
        invoice.PaidAt.Should().Be(T0.AddSeconds(9));
        var version = invoice.Version;

        invoice.ApplyProgress(At(InvoiceStatus.Paid, 10, "evt_2", 1), T0.AddMinutes(3)).Should().Be(InvoiceChange.Superseded);
        invoice.ApplyProgress(At(InvoiceStatus.Open, 99, "evt_9", 2, failed: true), T0.AddMinutes(3)).Should().Be(InvoiceChange.Superseded);
        invoice.ApplyProgress(At(InvoiceStatus.Void, 99, "evt_9"), T0.AddMinutes(3)).Should().Be(InvoiceChange.Superseded);

        invoice.Status.Should().Be(InvoiceStatus.Paid);
        invoice.Version.Should().Be(version);
        invoice.LastPaymentFailedAt.Should().BeNull();
        invoice.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<InvoicePaidDomainEvent>();
    }

    [Fact]
    public void AFailedPayment_LeavesTheInvoicePayable_AndRaisesTheFailureOnce()
    {
        var invoice = Recorded();
        var failure = At(InvoiceStatus.Open, 5, "evt_1", 1, failed: true);

        invoice.ApplyProgress(failure, T0.AddMinutes(2)).Should().Be(InvoiceChange.PaymentFailed);
        invoice.ApplyProgress(failure, T0.AddMinutes(3)).Should().Be(InvoiceChange.Superseded);

        invoice.Status.Should().Be(InvoiceStatus.Open);
        invoice.IsPayable.Should().BeTrue();
        invoice.PaymentAttempts.Should().Be(1);
        invoice.LastPaymentFailedAt.Should().Be(T0.AddSeconds(5));
        invoice.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<InvoicePaymentFailedDomainEvent>();
    }

    [Fact]
    public void AManualAttemptThatFails_IsRecorded_ThoughTheProviderDoesNotCountIt()
    {
        var invoice = Recorded();
        invoice.ApplyProgress(At(InvoiceStatus.Open, 5, "evt_1", 1, failed: true), T0.AddMinutes(2));

        invoice.ApplyProgress(At(InvoiceStatus.Open, 60, "evt_0", 1, failed: true), T0.AddMinutes(3)).Should().Be(InvoiceChange.PaymentFailed);

        invoice.LastPaymentFailedAt.Should().Be(T0.AddSeconds(60));
        invoice.PaymentAttempts.Should().Be(1);
    }

    [Theory]
    [InlineData("evt_a", "evt_b")]
    [InlineData("evt_b", "evt_a")]
    public void TwoFactsOfTheSameSecond_AreOrderedByHowFarTheInvoiceIs_NotByEventId(string finalizedId, string failedId)
    {
        var finalized = At(InvoiceStatus.Open, 1, finalizedId);
        var failed = At(InvoiceStatus.Open, 1, failedId, 1, failed: true);

        var late = Recorded();
        late.ApplyProgress(failed, T0.AddMinutes(2));
        late.ApplyProgress(finalized, T0.AddMinutes(3)).Should().Be(InvoiceChange.Superseded);
        late.PaymentAttempts.Should().Be(1);

        var inOrder = Recorded();
        inOrder.ApplyProgress(finalized, T0.AddMinutes(2)).Should().Be(InvoiceChange.None);
        inOrder.ApplyProgress(failed, T0.AddMinutes(3)).Should().Be(InvoiceChange.PaymentFailed);
    }

    [Fact]
    public void AnUncollectibleInvoice_CanStillBePaid_ButDoesNotOpenAgain()
    {
        var invoice = Recorded();
        invoice.ApplyProgress(At(InvoiceStatus.Uncollectible, 100, "evt_5", 4), T0.AddMinutes(5)).Should().Be(InvoiceChange.Uncollectible);

        invoice.ApplyProgress(At(InvoiceStatus.Open, 200, "evt_6", 4), T0.AddMinutes(6)).Should().Be(InvoiceChange.Superseded);
        invoice.Status.Should().Be(InvoiceStatus.Uncollectible);
        invoice.IsPayable.Should().BeTrue();

        invoice.ApplyProgress(At(InvoiceStatus.Paid, 50, "evt_4", 5), T0.AddMinutes(7)).Should().Be(InvoiceChange.Paid, "money received is never refused as late");
        invoice.IsPayable.Should().BeFalse();
    }

    [Fact]
    public void AVoidedInvoice_IsFinal()
    {
        var invoice = Recorded();
        invoice.ApplyProgress(At(InvoiceStatus.Void, 10, "evt_2"), T0.AddMinutes(2)).Should().Be(InvoiceChange.Voided);

        invoice.ApplyProgress(At(InvoiceStatus.Paid, 20, "evt_3"), T0.AddMinutes(3)).Should().Be(InvoiceChange.Superseded);
        invoice.Status.Should().Be(InvoiceStatus.Void);
    }

    [Fact]
    public void TheSubscription_IsNamedOnce()
    {
        var invoice = Recorded();
        var first = Guid.NewGuid();

        invoice.NameSubscription(first, T0.AddMinutes(2)).Should().BeTrue();
        invoice.NameSubscription(Guid.NewGuid(), T0.AddMinutes(3)).Should().BeFalse();
        invoice.SubscriptionId.Should().Be(first);
    }

    [Fact]
    public void Overdue_NeedsADueDate_AndEndsWithThePayment()
    {
        var charged = Recorded();
        charged.IsOverdueAt(T0.AddYears(1)).Should().BeFalse("the provider charges it and sets no due date");

        var invoice = Invoice.RecordIssued(Account, null, Facts() with { DueAt = T0.AddDays(7) }, T0);
        invoice.IsOverdueAt(T0.AddDays(7)).Should().BeFalse();
        invoice.IsOverdueAt(T0.AddDays(8)).Should().BeTrue();
        invoice.ApplyProgress(At(InvoiceStatus.Paid, 10, "evt_2"), T0.AddDays(8));
        invoice.IsOverdueAt(T0.AddDays(9)).Should().BeFalse();
    }
}
