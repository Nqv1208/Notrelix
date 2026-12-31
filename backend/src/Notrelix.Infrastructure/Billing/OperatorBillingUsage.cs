using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing;

/// <summary>The operator's calls of 068_billing_usage_repair.sql, on the operator login.</summary>
internal sealed class OperatorBillingUsage(ApplicationDbContext context, IDateTimeProvider clock) : IOperatorBillingUsage
{
    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var result = await work();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<IReadOnlyList<UsageDifference>> RepairAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.Database
            .SqlQuery<UsageDifference>(
                $"""
                SELECT workspace_id, metric, period_start, stored, expected
                  FROM operators.billing_repair_usage({accountId}, {clock.UtcNow})
                """)
            .ToListAsync(cancellationToken);

    public async Task<UsageCorrection> CorrectAsync(
        Guid accountId, Guid factId, int quantity, string reason, Guid operationId, CancellationToken cancellationToken) =>
        (await context.Database
            .SqlQuery<UsageCorrection>(
                $"""
                SELECT outcome, quantity_before, quantity_after
                  FROM operators.billing_correct_usage({accountId}, {factId}, {quantity}, {reason}, {operationId}, {clock.UtcNow})
                """)
            .ToListAsync(cancellationToken))
        .Single();
}
