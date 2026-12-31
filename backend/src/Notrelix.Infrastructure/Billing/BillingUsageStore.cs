using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Domain.Billing.Usage;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing;

/// <summary>
/// The usage ledger and its monthly totals (billing.usage_metrics). Recording runs on the worker login; reading goes through
/// the definer function of 067_billing_usage_metering.sql, which reads only the totals, so its cost does not grow with the
/// number of runs.
/// </summary>
public sealed class BillingUsageStore(ApplicationDbContext context, IDateTimeProvider clock) : IBillingUsageStore
{
    public async Task<bool> RecordAsync(MeteredUsage usage, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var period = UsagePeriod.Counting(usage.OccurredAt, now);
        // One statement: the total moves only when the ledger row is new, and concurrent facts of a month add up.
        var changed = await context.Database.ExecuteSqlAsync(
            $"""
            WITH fact AS (
                INSERT INTO billing.feature_usage_ledger
                    (id, account_id, workspace_id, feature_code, delta, logical_operation_id, occurred_at, period_start)
                VALUES ({Guid.CreateVersion7()}, {usage.AccountId}, {usage.WorkspaceId}, {usage.Metric},
                        {usage.Quantity}, {usage.OperationId}, {usage.OccurredAt}, {period.Start})
                ON CONFLICT (logical_operation_id) WHERE logical_operation_id IS NOT NULL DO NOTHING
                RETURNING 1)
            INSERT INTO billing.usage_metrics AS total
                (id, account_id, workspace_id, metric_key, current_value, period_start, period_end, version, created_at)
            SELECT {Guid.CreateVersion7()}, {usage.AccountId}, {usage.WorkspaceId}, {usage.Metric},
                   {usage.Quantity}, {period.Start}, {period.End}, 0, {now}
              FROM fact
            ON CONFLICT (workspace_id, metric_key, period_start)
            DO UPDATE SET current_value = total.current_value + EXCLUDED.current_value,
                          version = total.version + 1, updated_at = EXCLUDED.created_at
            """,
            cancellationToken);
        if (changed > 0) return true;

        var same = await context.Database
            .SqlQuery<bool>(
                $"""
                SELECT EXISTS (
                    SELECT 1 FROM billing.feature_usage_ledger
                     WHERE logical_operation_id = {usage.OperationId} AND account_id = {usage.AccountId}
                       AND workspace_id = {usage.WorkspaceId} AND feature_code = {usage.Metric}
                       AND delta = {(decimal)usage.Quantity}) AS "Value"
                """)
            .SingleAsync(cancellationToken);
        return same
            ? false
            : throw new InvalidOperationException($"Usage operation '{usage.OperationId}' was recorded with another payload.");
    }

    public async Task<IReadOnlyList<WorkspaceUsage>> ReadAsync(
        Guid accountId, Guid workspaceId, string metric, DateTimeOffset periodStart, CancellationToken cancellationToken) =>
        await context.Database
            .SqlQuery<WorkspaceUsage>(
                $"""
                SELECT workspace_id AS "WorkspaceId", name AS "Name", workspace_count AS "WorkspaceCount", used AS "Used",
                       member_count AS "MemberCount", storage_bytes AS "StorageBytes"
                  FROM ops.billing_usage_by_workspace({accountId}, {workspaceId}, {metric}, {periodStart})
                """)
            .ToListAsync(cancellationToken);
}
