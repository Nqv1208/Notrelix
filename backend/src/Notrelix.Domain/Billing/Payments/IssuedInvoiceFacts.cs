namespace Notrelix.Domain.Billing.Payments;

/// <summary>What an issued invoice says, as the payment provider reports it. Amounts are in the currency of <see cref="Total"/>.</summary>
public sealed record IssuedInvoiceFacts(
    string ProviderInvoiceId,
    string Number,
    Money Total,
    decimal? AmountDue,
    decimal Subtotal,
    decimal? Discount,
    decimal? Tax,
    DateTimeOffset IssuedAt,
    DateTimeOffset? DueAt,
    string? BuyerName,
    string? BuyerTaxId,
    IReadOnlyList<IssuedInvoiceLine> Lines,
    bool LinesTruncated);

/// <summary>One line of an issued invoice. The amount is the provider's own: a prorated or credited line is not quantity times price.</summary>
public sealed record IssuedInvoiceLine(
    string Description,
    decimal? Quantity,
    decimal? UnitAmount,
    decimal Amount,
    DateTimeOffset? PeriodStart,
    DateTimeOffset? PeriodEnd);

/// <summary>Where the provider says an invoice stands, with the event that says it.</summary>
public sealed record InvoiceProgress(
    InvoiceStatus Status,
    int PaymentAttempts,
    bool PaymentFailed,
    DateTimeOffset? PaidAt,
    DateTimeOffset ProviderCreatedAt,
    string ProviderEventId);

/// <summary>What applying a provider fact did to an invoice.</summary>
public enum InvoiceChange
{
    /// <summary>Older than what was applied, or the invoice is final. Nothing changed.</summary>
    Superseded,

    /// <summary>Applied, and it confirmed the state the invoice was in.</summary>
    None,

    Paid,

    /// <summary>A payment attempt failed. The invoice stays payable.</summary>
    PaymentFailed,

    Voided,
    Uncollectible
}
