using Notrelix.Domain.Billing.Payments.Events;
using static Notrelix.Domain.Billing.BillingRuleCodes;

namespace Notrelix.Domain.Billing.Payments;

/// <summary>
/// A charge of the account as it was issued. What the invoice says (number, amounts, buyer, lines) is written once, when it is
/// issued, and never rewritten; only its state moves, by facts the payment provider reports. Those facts can arrive twice, late
/// or out of order, so a state only moves forward (see <see cref="IsSupersededBy"/>).
/// </summary>
public class Invoice : AggregateRoot, IAccountScoped
{
    public Guid AccountId { get; private set; }
    public Guid? WorkspaceId { get; private set; }

    /// <summary>The subscription the charge belongs to. Null for a charge that names none, or one Billing does not know.</summary>
    public Guid? SubscriptionId { get; private set; }

    public string Number { get; private set; } = null!;

    /// <summary>The total to pay, in the currency of the invoice. Every other amount of the invoice is in the same currency.</summary>
    public Money Amount { get; private set; } = null!;

    public InvoiceStatus Status { get; private set; }

    /// <summary>The day the payment is due. Null when the provider charges the method on file and sets no due date.</summary>
    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>The provider's id of this invoice. One provider invoice is one row.</summary>
    public string? ProviderInvoiceId { get; private set; }

    /// <summary>What a payment charges: the total after the balance the provider holds for the account. Null when not reported.</summary>
    public decimal? AmountDue { get; private set; }

    /// <summary>The amount before discount and tax.</summary>
    public decimal? Subtotal { get; private set; }
    public decimal? Discount { get; private set; }

    /// <summary>The tax the provider reports on the invoice. Null when it reports none: Billing never computes a rate.</summary>
    public decimal? Tax { get; private set; }

    public string? BuyerName { get; private set; }
    public string? BuyerTaxId { get; private set; }

    /// <summary>The provider sent only the first lines of the invoice; the document it hosts has all of them.</summary>
    public bool LinesTruncated { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>The attempts the provider counted, and when the last one failed. A failed attempt leaves the invoice payable.</summary>
    public int PaymentAttempts { get; private set; }
    public DateTimeOffset? LastPaymentFailedAt { get; private set; }

    /// <summary>The provider event last applied to this invoice, by its provider creation time and its event id.</summary>
    public DateTimeOffset? LastAppliedProviderCreatedAt { get; private set; }
    public string? LastAppliedProviderEventId { get; private set; }

    private readonly List<InvoiceLineItem> _lines = [];
    public IReadOnlyCollection<InvoiceLineItem> Lines => _lines.AsReadOnly();

    /// <summary>What the provider holds as credit against this paid invoice. The issued amounts above do not change.</summary>
    public decimal CreditedAmount { get; private set; }

    /// <summary>The account can still pay it: open, or given up by the provider's automatic collection.</summary>
    public bool IsPayable => Status is InvoiceStatus.Open or InvoiceStatus.Uncollectible;

    /// <summary>Unpaid past its due date. An invoice with no due date is never overdue by itself.</summary>
    public bool IsOverdueAt(DateTimeOffset now) => Status == InvoiceStatus.Open && DueAt < now;

    private Invoice() : base() { }

    public static Invoice Create(Guid accountId, Guid? subscriptionId, string number, Money amount, DateTimeOffset? dueAt, DateTimeOffset createdAt, Guid? workspaceId = null, Guid? createdBy = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotNullOrWhiteSpace(number);
        Guard.NotNull(amount);

        var invoice = new Invoice
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            SubscriptionId = subscriptionId,
            Number = number,
            Amount = amount,
            Status = InvoiceStatus.Draft,
            DueAt = dueAt
        };

        invoice.SetAuditOnCreate(createdBy, createdAt);
        // An invoice with no due date is charged as it is issued.
        invoice.RaiseDomainEvent(new InvoiceCreatedDomainEvent(accountId, invoice.Id, workspaceId, amount, dueAt ?? createdAt, createdAt));
        return invoice;
    }

    /// <summary>
    /// Records an invoice the provider issued: created and issued in one step, with everything it says. The state facts of the
    /// event follow through <see cref="ApplyProgress"/>.
    /// </summary>
    public static Invoice RecordIssued(Guid accountId, Guid? subscriptionId, IssuedInvoiceFacts facts, DateTimeOffset recordedAt)
    {
        Guard.NotNull(facts);
        Guard.NotNullOrWhiteSpace(facts.ProviderInvoiceId);

        var invoice = Create(accountId, subscriptionId, facts.Number, facts.Total, facts.DueAt, recordedAt);
        invoice.ProviderInvoiceId = facts.ProviderInvoiceId;
        invoice.AmountDue = facts.AmountDue;
        invoice.Subtotal = facts.Subtotal;
        invoice.Discount = facts.Discount;
        invoice.Tax = facts.Tax;
        invoice.BuyerName = facts.BuyerName;
        invoice.BuyerTaxId = facts.BuyerTaxId;
        invoice.LinesTruncated = facts.LinesTruncated;
        for (var position = 0; position < facts.Lines.Count; position++)
            invoice._lines.Add(InvoiceLineItem.Record(invoice.Id, position, facts.Lines[position], facts.Total.Currency));

        invoice.Issue(recordedAt);
        invoice.IssuedAt = facts.IssuedAt;
        return invoice;
    }

    /// <summary>
    /// Names the subscription of an invoice that was recorded before Billing knew it (the provider reports the first invoice of a
    /// checkout and its subscription in any order). An invoice that already names one keeps it.
    /// </summary>
    public bool NameSubscription(Guid subscriptionId, DateTimeOffset at)
    {
        Guard.NotEmpty(subscriptionId);
        if (SubscriptionId is not null) return false;
        var pending = PrepareAuditUpdate(null, at);
        SubscriptionId = subscriptionId;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        return true;
    }

    public void Issue(DateTimeOffset issuedAt)
    {
        if (Status != InvoiceStatus.Draft)
            throw new BusinessRuleException(Billing_Invoice_CannotIssueUnlessDraft, "Only draft invoices can be issued.");
        var pending = PrepareAuditUpdate(null, issuedAt);
        Status = InvoiceStatus.Open;
        IssuedAt = issuedAt;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new InvoiceIssuedDomainEvent(AccountId, Id, WorkspaceId, Amount, issuedAt));
    }

    /// <summary>
    /// True when a fact about this invoice is not newer than what was already applied. A paid or void invoice is final. Otherwise
    /// the state decides first, then the attempt the provider counted, then the provider time and the event id: two events of one
    /// invoice often carry the same second, and the one further along is the later one whatever its id.
    /// </summary>
    public bool IsSupersededBy(InvoiceProgress progress)
    {
        Guard.NotNull(progress);
        if (Status is InvoiceStatus.Paid or InvoiceStatus.Void) return true;
        if (LastAppliedProviderCreatedAt is not { } last || LastAppliedProviderEventId is null) return false;

        var step = Step(progress.Status).CompareTo(Step(Status));
        if (step != 0) return step < 0;
        if (progress.PaymentAttempts != PaymentAttempts) return progress.PaymentAttempts < PaymentAttempts;
        if (progress.ProviderCreatedAt != last) return progress.ProviderCreatedAt < last;
        return string.CompareOrdinal(progress.ProviderEventId, LastAppliedProviderEventId) <= 0;
    }

    /// <summary>
    /// Applies one fact of the provider about this invoice, once. A superseded fact changes nothing. A failed payment is recorded
    /// and leaves the invoice payable: only the provider giving up makes it uncollectible.
    /// </summary>
    public InvoiceChange ApplyProgress(InvoiceProgress progress, DateTimeOffset recordedAt)
    {
        if (IsSupersededBy(progress)) return InvoiceChange.Superseded;

        var change = InvoiceChange.None;
        switch (progress.Status)
        {
            case InvoiceStatus.Paid:
                MarkPaid(progress.PaidAt ?? progress.ProviderCreatedAt, recordedAt);
                change = InvoiceChange.Paid;
                break;
            case InvoiceStatus.Void:
                Void(recordedAt);
                change = InvoiceChange.Voided;
                break;
            case InvoiceStatus.Uncollectible when Status != InvoiceStatus.Uncollectible:
                MarkFailed("The payment provider stopped collecting this invoice.", recordedAt);
                change = InvoiceChange.Uncollectible;
                break;
        }

        if (progress.PaymentFailed && progress.Status != InvoiceStatus.Paid && progress.Status != InvoiceStatus.Void)
        {
            RecordPaymentFailure(progress.ProviderCreatedAt, recordedAt);
            if (change == InvoiceChange.None) change = InvoiceChange.PaymentFailed;
        }

        var pending = PrepareAuditUpdate(null, recordedAt);
        PaymentAttempts = Math.Max(PaymentAttempts, progress.PaymentAttempts);
        LastAppliedProviderCreatedAt = progress.ProviderCreatedAt;
        LastAppliedProviderEventId = progress.ProviderEventId;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        return change;
    }

    /// <summary>Records the settlement. <paramref name="recordedAt"/> is when Billing learned it, when that differs from the payment time.</summary>
    public void MarkPaid(DateTimeOffset paidAt, DateTimeOffset? recordedAt = null)
    {
        if (Status == InvoiceStatus.Void)
            throw new BusinessRuleException(Billing_Invoice_CannotMarkVoidAsPaid, "Cannot mark a void invoice as paid.");
        if (Status == InvoiceStatus.Paid) return;

        var pending = PrepareAuditUpdate(null, recordedAt ?? paidAt);
        Status = InvoiceStatus.Paid;
        PaidAt = paidAt;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new InvoicePaidDomainEvent(AccountId, Id, WorkspaceId, paidAt));
    }

    public void MarkFailed(string reason, DateTimeOffset failedAt)
    {
        if (Status == InvoiceStatus.Paid)
            throw new BusinessRuleException(Billing_Invoice_CannotFailPaid, "Cannot fail a paid invoice.");
        if (Status == InvoiceStatus.Void)
            throw new BusinessRuleException(Billing_Invoice_CannotFailVoid, "Cannot fail a void invoice.");

        var pending = PrepareAuditUpdate(null, failedAt);
        Status = InvoiceStatus.Uncollectible;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new InvoiceFailedDomainEvent(AccountId, Id, WorkspaceId, reason, failedAt));
    }

    public void Void(DateTimeOffset voidedAt)
    {
        if (Status == InvoiceStatus.Paid)
            throw new BusinessRuleException(Billing_Invoice_CannotVoidPaid, "Cannot void a paid invoice.");
        if (Status == InvoiceStatus.Void) return;

        var pending = PrepareAuditUpdate(null, voidedAt);
        Status = InvoiceStatus.Void;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new InvoiceVoidedDomainEvent(AccountId, Id, WorkspaceId, voidedAt));
    }

    /// <summary>Records the total credit the provider now holds for this invoice.</summary>
    public void RecordCredit(decimal total, DateTimeOffset at)
    {
        if (Status != InvoiceStatus.Paid)
            throw new BusinessRuleException(Billing_Invoice_CannotCreditUnpaid, "Only a paid invoice can be credited.");
        if (total < 0 || total > Amount.Amount) throw new ArgumentOutOfRangeException(nameof(total));
        if (total == CreditedAmount) return;

        var pending = PrepareAuditUpdate(null, at);
        CreditedAmount = total;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    private void RecordPaymentFailure(DateTimeOffset failedAt, DateTimeOffset recordedAt)
    {
        var pending = PrepareAuditUpdate(null, recordedAt);
        LastPaymentFailedAt = failedAt;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new InvoicePaymentFailedDomainEvent(AccountId, Id, WorkspaceId, failedAt));
    }

    private static int Step(InvoiceStatus status) => status switch
    {
        InvoiceStatus.Draft => 0,
        InvoiceStatus.Open => 1,
        InvoiceStatus.Uncollectible => 2,
        _ => 3,
    };
}
