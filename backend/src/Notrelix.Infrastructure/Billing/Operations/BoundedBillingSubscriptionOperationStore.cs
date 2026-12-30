using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Operations;

/// <summary>
/// Stores a request to end or keep the subscription through the owner-defined <c>ops.request_billing_subscription_operation</c>
/// function (migration 052), on the application connection and with the request's session context applied first, so the function
/// sees the account and person of the request and refuses any other.
/// </summary>
internal sealed class BoundedBillingSubscriptionOperationStore(
    ApplicationDbContext context, IRlsSessionContext rls, ICorrelationContext correlation, ILogger<BoundedBillingSubscriptionOperationStore> logger)
    : IBillingSubscriptionOperationStore
{
    private sealed record StoredRow(string Outcome, Guid? OperationId, string? Status);

    public async Task<RecordedSubscriptionOperation> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, long expectedVersion,
        DateTimeOffset at, CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();

        async Task<StoredRow> CallAsync(CancellationToken ct)
        {
            await rls.ApplyAsync(ct);
            return await context.Database
                .SqlQuery<StoredRow>($"""
                    SELECT outcome, operation_id, status
                      FROM ops.request_billing_subscription_operation({accountId}, {workspaceId}, {userId}, {operationId}, {kindName}, {expectedVersion}, {at})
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

        return new RecordedSubscriptionOperation(
            Enum.Parse<BillingOperationRequestOutcome>(row.Outcome),
            row.OperationId,
            row.Status is null ? BillingOperationStatus.Pending : Enum.Parse<BillingOperationStatus>(row.Status));
    }
}
