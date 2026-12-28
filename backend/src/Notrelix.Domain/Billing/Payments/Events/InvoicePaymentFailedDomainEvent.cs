using Notrelix.Domain.Billing.Common;
namespace Notrelix.Domain.Billing.Payments.Events;

/// <summary>
/// A payment attempt of an invoice failed; the invoice is still payable. This and <see cref="InvoicePaidDomainEvent"/> are the
/// facts an overdue and recovery policy starts from.
/// </summary>
[EventName("billing.invoice-payment-failed")]
public sealed record InvoicePaymentFailedDomainEvent(
    Guid AccountId,
    Guid InvoiceId,
    Guid? WorkspaceId,
    DateTimeOffset OccurredAt
) : BillingAccountScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
