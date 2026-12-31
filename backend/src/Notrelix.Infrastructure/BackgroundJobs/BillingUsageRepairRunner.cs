using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// The scheduled check of the usage totals and the rule capacity against their sources, under the background login. A
/// difference is logged and corrected by appending; a failing account never stops the rest.
/// </summary>
public sealed class BillingUsageRepairRunner(
    ApplicationDbContext context, ICurrentTenantContext tenant, IRlsSessionContext rls, IDateTimeProvider clock,
    ILogger<BillingUsageRepairRunner> logger)
{
    private static readonly SystemOperationReason Reason = new("Billing", "Check usage totals against their sources");

    /// <summary>Returns how many differences were corrected.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        // shortcut: every account with usage is checked in each pass (every 6 hours); batch by cursor when that takes minutes.
        var accounts = await InSystemAsync(
            "billing-usage-repair.list",
            () => context.Database
                .SqlQuery<Guid>($"""
                    SELECT account_id AS "Value" FROM billing.usage_metrics
                    UNION SELECT account_id FROM billing.workspace_feature_usages WHERE feature_code = {BillingCapabilityCode.AutomationRule}
                    """)
                .ToListAsync(cancellationToken),
            cancellationToken);

        var corrected = 0;
        foreach (var accountId in accounts)
        {
            try
            {
                var differences = await InSystemAsync(
                    "billing-usage-repair.account",
                    () => context.Database
                        .SqlQuery<UsageDifference>($"""
                            SELECT workspace_id, metric, period_start, stored, expected
                              FROM ops.billing_repair_usage({accountId}, {clock.UtcNow})
                            """)
                        .ToListAsync(cancellationToken),
                    cancellationToken);
                foreach (var difference in differences)
                {
                    logger.LogWarning(
                        "Usage of {Metric} in workspace {WorkspaceId} of account {AccountId} was {Stored}; its source says {Expected}. Corrected.",
                        difference.Metric, difference.WorkspaceId, accountId, difference.Stored, difference.Expected);
                }

                corrected += differences.Count;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The usage of account {AccountId} could not be checked", accountId);
            }
        }

        return corrected;
    }

    private async Task<T> InSystemAsync<T>(string operation, Func<Task<T>> work, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, operation, Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var result = await work();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
