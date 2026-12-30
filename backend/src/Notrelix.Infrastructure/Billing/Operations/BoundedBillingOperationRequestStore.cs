using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Operations;

/// <summary>
/// Stores a billing operation through the owner-defined <c>ops.request_billing_operation</c> function (migration 044), on the
/// application connection. The call runs with the request's session context applied first, so the function sees the account and
/// person of the request and refuses any other. The application login has no INSERT on the table.
/// </summary>
internal sealed class BoundedBillingOperationRequestStore(
    ApplicationDbContext context, IRlsSessionContext rls, ICorrelationContext correlation, ILogger<BoundedBillingOperationRequestStore> logger)
    : IBillingOperationRequestStore
{
    private sealed record StoredRow(string Outcome, Guid? OperationId, string? Status, string? PlanFamily);

    public async Task<RecordedBillingOperation> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, string? planCode,
        DateTimeOffset at, CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();

        async Task<StoredRow> CallAsync(CancellationToken ct)
        {
            await rls.ApplyAsync(ct);
            return await context.Database
                .SqlQuery<StoredRow>($"""
                    SELECT outcome, operation_id, status, plan_family
                      FROM ops.request_billing_operation({accountId}, {workspaceId}, {userId}, {operationId}, {kindName}, {planCode}, {at})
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

        return new RecordedBillingOperation(
            Enum.Parse<BillingOperationRequestOutcome>(row.Outcome),
            row.OperationId ?? Guid.Empty,
            row.Status is null ? BillingOperationStatus.Pending : Enum.Parse<BillingOperationStatus>(row.Status),
            row.PlanFamily);
    }
}
