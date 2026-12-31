using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>Reads the subscriptions of closed accounts that would still renew, under the background login.</summary>
internal sealed class BillingAccountClosureStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    ILogger<BillingAccountClosureStore> logger) : IBillingAccountClosureStore
{
    private static readonly SystemOperationReason Reason = new("Billing", "Stop the billing of closed accounts");

    public async Task<IReadOnlyList<RenewingClosedSubscription>> ListRenewingAsync(int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-account-closure.list", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var rows = await context.Database
            .SqlQuery<RenewingClosedSubscription>($"""
                SELECT s.id AS subscription_id, s.provider_subscription_id, s.provider_schedule_id
                  FROM billing.subscriptions s
                  JOIN account.accounts a ON a.id = s.account_id
                 WHERE a.status = 'Closed' AND s.provider_subscription_id IS NOT NULL AND NOT s.cancel_at_period_end
                   AND s.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')
                 ORDER BY random()
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return rows;
    }
}
