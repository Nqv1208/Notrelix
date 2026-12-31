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

    public Task<RecordedSubscriptionOperation> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, long expectedVersion,
        DateTimeOffset at, CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();
        return StoreAsync(
            $"""
            SELECT outcome, operation_id, status
              FROM ops.request_billing_subscription_operation({accountId}, {workspaceId}, {userId}, {operationId}, {kindName}, {expectedVersion}, {at})
            """,
            kind, operationId, cancellationToken);
    }

    public Task<RecordedSubscriptionOperation> RecordPlanChangeAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, string? planCode,
        long expectedVersion, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();
        var plan = planCode ?? string.Empty;
        return StoreAsync(
            $"""
            SELECT outcome, operation_id, status
              FROM ops.request_billing_plan_change_operation({accountId}, {workspaceId}, {userId}, {operationId}, {kindName}, {plan}, {expectedVersion}, {at})
            """,
            kind, operationId, cancellationToken);
    }

    private async Task<RecordedSubscriptionOperation> StoreAsync(
        FormattableString call, BillingOperationKind kind, Guid operationId, CancellationToken cancellationToken)
    {
        async Task<StoredRow> CallAsync(CancellationToken ct)
        {
            await rls.ApplyAsync(ct);
            return await context.Database.SqlQuery<StoredRow>(call).SingleAsync(ct);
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
