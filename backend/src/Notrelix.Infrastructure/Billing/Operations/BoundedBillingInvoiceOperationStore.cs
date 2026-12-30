using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Operations;

/// <summary>
/// Stores a payment attempt or a document link request of an invoice through the owner-defined
/// <c>ops.request_billing_invoice_operation</c> function (migration 051), on the application connection and with the request's
/// session context applied first, so the function sees the account and person of the request and refuses any other.
/// </summary>
internal sealed class BoundedBillingInvoiceOperationStore(
    ApplicationDbContext context, IRlsSessionContext rls, ICorrelationContext correlation, ILogger<BoundedBillingInvoiceOperationStore> logger)
    : IBillingInvoiceOperationStore
{
    private sealed record StoredRow(string Outcome, Guid? OperationId, string? Status);

    public async Task<RecordedInvoiceOperation> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, Guid invoiceId,
        DateTimeOffset at, CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();

        async Task<StoredRow> CallAsync(CancellationToken ct)
        {
            await rls.ApplyAsync(ct);
            return await context.Database
                .SqlQuery<StoredRow>($"""
                    SELECT outcome, operation_id, status
                      FROM ops.request_billing_invoice_operation({accountId}, {workspaceId}, {userId}, {operationId}, {kindName}, {invoiceId}, {at})
                    """)
                .SingleAsync(ct);
        }

        StoredRow row;
        if (context.Database.CurrentTransaction is not null)
        {
            row = await CallAsync(cancellationToken);
        }
        else
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            row = await CallAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation(
            "Billing operation {OperationId} ({Kind}): request {RequestedId} answered {Outcome}, correlation {CorrelationId}",
            row.OperationId, kind, operationId, row.Outcome, correlation.CorrelationId);

        return new RecordedInvoiceOperation(
            Enum.Parse<BillingOperationRequestOutcome>(row.Outcome),
            row.OperationId ?? Guid.Empty,
            row.Status is null ? BillingOperationStatus.Pending : Enum.Parse<BillingOperationStatus>(row.Status));
    }
}
