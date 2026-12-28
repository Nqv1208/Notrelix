using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Compares the billed quantity with the member seats under the background login. The seats come from the same function that
/// admits a new member, so a person is billed exactly when they take a member seat; an account always pays for at least one.
/// </summary>
internal sealed class BillingSeatQuantityStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    ILogger<BillingSeatQuantityStore> logger) : IBillingSeatQuantityStore
{
    private static readonly SystemOperationReason Reason = new("Billing", "Bill each subscription for the members of its account");

    public async Task<IReadOnlyList<SeatQuantityMismatch>> ListMismatchedAsync(int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-seat-quantity.list", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        // shortcut: counts the seats of every paying account on each pass, keep a count per account past a few thousand of them
        var rows = await context.Database
            .SqlQuery<SeatQuantityMismatch>($"""
                SELECT s.id AS "SubscriptionId", s.provider_subscription_id AS "ProviderSubscriptionId",
                       GREATEST(u.member_seats, 1) AS "MemberSeats"
                  FROM billing.subscriptions s
                 CROSS JOIN LATERAL ops.billing_account_usage(s.account_id, NULL) u
                 WHERE s.workspace_id IS NULL AND s.provider_subscription_id IS NOT NULL
                   AND s.status IN ('Trialing', 'Active', 'PastDue')
                   AND s.billed_quantity IS DISTINCT FROM GREATEST(u.member_seats, 1)
                 ORDER BY random()
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return rows;
    }
}
