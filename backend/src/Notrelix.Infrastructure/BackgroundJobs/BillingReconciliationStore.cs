using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Billing.Stripe;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>Reads what billing holds about paying accounts, and stores what the provider says instead, under the background login.</summary>
internal sealed class BillingReconciliationStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    IOptionsMonitor<StripeBillingOptions> stripe,
    ILogger<BillingReconciliationStore> logger) : IBillingReconciliationStore
{
    private static readonly SystemOperationReason Reason = new("Billing", "Compare subscriptions with the payment provider");

    private sealed record Row(
        Guid AccountId, string ProviderCustomerId, Guid SubscriptionId, string? ProviderSubscriptionId, string Status,
        bool CancelAtPeriodEnd, DateTimeOffset CurrentPeriodStart, DateTimeOffset CurrentPeriodEnd, int? BilledQuantity,
        string? PlanFamily, DateTimeOffset? LastAppliedProviderCreatedAt, string? ProviderScheduleId, bool HasScheduledPlan);

    public async Task<IReadOnlyList<ReconciliationCandidate>> ListAsync(Guid afterAccountId, int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-reconcile.list", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var rows = await context.Database
            .SqlQuery<Row>($"""
                SELECT DISTINCT ON (s.account_id)
                       s.account_id, c.provider_customer_id, s.id AS subscription_id, s.provider_subscription_id, s.status,
                       s.cancel_at_period_end, s.current_period_start, s.current_period_end, s.billed_quantity,
                       p.family_key AS plan_family, s.last_applied_provider_created_at,
                       s.provider_schedule_id, s.scheduled_plan_id IS NOT NULL AS has_scheduled_plan
                  FROM billing.subscriptions s
                  JOIN billing.billing_customers c ON c.account_id = s.account_id
                  LEFT JOIN billing.plans p ON p.id = s.plan_id
                 WHERE s.workspace_id IS NULL AND s.account_id > {afterAccountId}
                   AND s.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')
                 ORDER BY s.account_id, (s.provider_subscription_id IS NULL), s.created_at DESC
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return rows.ConvertAll(r => new ReconciliationCandidate(
            r.AccountId, r.ProviderCustomerId, r.SubscriptionId, r.ProviderSubscriptionId,
            Enum.Parse<SubscriptionStatus>(r.Status), r.CancelAtPeriodEnd, r.CurrentPeriodStart, r.CurrentPeriodEnd,
            r.BilledQuantity, r.PlanFamily, r.LastAppliedProviderCreatedAt, r.ProviderScheduleId, r.HasScheduledPlan));
    }

    public string? FamilyOfPrice(string priceId) => stripe.CurrentValue.Prices
        .Where(p => string.Equals(p.Value, priceId, StringComparison.Ordinal))
        .Select(p => p.Key.Trim().ToLowerInvariant())
        .FirstOrDefault();

    public async Task<bool> RecordAsync(BillingEvent receipt, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "billing-reconcile.record", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var waiting = await context.BillingEvents.AnyAsync(
            e => e.ObjectId == receipt.ObjectId
                && (e.Status == BillingEventStatus.Received || e.Status == BillingEventStatus.Parked),
            cancellationToken);
        if (!waiting)
        {
            context.BillingEvents.Add(receipt);
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return !waiting;
    }
}
