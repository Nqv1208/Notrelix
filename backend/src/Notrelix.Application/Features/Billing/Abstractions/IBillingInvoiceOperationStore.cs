using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Abstractions;

/// <summary>The stored operation of an invoice (or the one that answered).</summary>
public sealed record RecordedInvoiceOperation(BillingOperationRequestOutcome Outcome, Guid OperationId, BillingOperationStatus Status);

/// <summary>
/// Stores a payment attempt or a document link request of an invoice, with its audit row, through the owner-defined
/// <c>ops.request_billing_invoice_operation</c> function (migration 051) in the request's scope. No provider call is made here; a
/// worker does that later.
/// </summary>
public interface IBillingInvoiceOperationStore
{
    Task<RecordedInvoiceOperation> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, Guid invoiceId,
        DateTimeOffset at, CancellationToken cancellationToken);
}
