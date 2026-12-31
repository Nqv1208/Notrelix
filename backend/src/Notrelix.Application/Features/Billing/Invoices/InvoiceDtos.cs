using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Billing.Invoices;

/// <summary>
/// One invoice of the account in the list. Amounts are in <see cref="Currency"/> units. <see cref="Description"/>, the quantity and
/// the period are those of the first line. <see cref="PaymentPending"/> is true while a payment attempt has no known result; an
/// invoice is <c>Paid</c> only when the provider reported the settlement. <see cref="CanPay"/> is true when the invoice is payable,
/// no attempt is pending, and the reader may manage billing.
/// </summary>
public sealed record InvoiceListItemDto(
    Guid Id,
    string Number,
    string Status,
    bool Overdue,
    DateTimeOffset IssuedAt,
    DateTimeOffset? DueAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? LastPaymentFailedAt,
    bool PaymentPending,
    bool CanPay,
    decimal Total,
    string Currency,
    string? Description,
    decimal? Quantity,
    DateTimeOffset? PeriodStart,
    DateTimeOffset? PeriodEnd,
    int LineCount);

/// <summary>
/// One line as the provider issued it. A quantity or unit price it did not report is null, and the amount can be negative (a
/// credit for an unused period).
/// </summary>
public sealed record InvoiceLineDto(
    string Description, decimal? Quantity, decimal? UnitAmount, decimal Amount, DateTimeOffset? PeriodStart, DateTimeOffset? PeriodEnd);

/// <summary>
/// An invoice as it was issued. <see cref="Tax"/> is what the provider reports, null when it reports none; nothing here is computed.
/// <see cref="AmountDue"/> is what a payment charges: the total after the balance the provider holds for the account.
/// <see cref="LinesTruncated"/> says that the document has more lines than the ones here.
/// </summary>
public sealed record InvoiceDetailDto(
    Guid Id,
    string Number,
    string Status,
    bool Overdue,
    DateTimeOffset IssuedAt,
    DateTimeOffset? DueAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? LastPaymentFailedAt,
    bool PaymentPending,
    bool CanPay,
    string Currency,
    decimal Total,
    decimal AmountDue,
    decimal? Subtotal,
    decimal? Discount,
    decimal? Tax,
    string? BuyerName,
    string? BuyerTaxId,
    IReadOnlyList<InvoiceLineDto> Lines,
    bool LinesTruncated,
    decimal CreditedAmount);

internal static class InvoiceErrors
{
    /// <summary>The one answer for an unknown invoice and for an invoice of another account.</summary>
    public static readonly ApplicationError NotFound = new(
        "billing.invoice.not-found", "The invoice was not found.", ApplicationErrorType.NotFound);
}
