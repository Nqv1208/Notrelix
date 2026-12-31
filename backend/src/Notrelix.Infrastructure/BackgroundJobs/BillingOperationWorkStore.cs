using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Claims and settles billing operations under the background login. Every call is its own short transaction, so the provider
/// call the runner makes between a claim and a settle never holds one. A claim locks the row with FOR UPDATE SKIP LOCKED and
/// leases it, so two workers never take the same attempt. The customer reference is stored once: a concurrent pass that stored
/// first wins (the unique index on the account), and the audit entry is written only by the pass that inserted.
/// </summary>
internal sealed class BillingOperationWorkStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    IDateTimeProvider clock,
    ILogger<BillingOperationWorkStore> logger) : IBillingOperationWorkStore
{
    private static readonly SystemOperationReason Reason =
        new("Billing", "Make the provider call of pending billing operations");

    public async Task<IReadOnlyList<Guid>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-operation.list", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var ids = await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.billing_operations
                 WHERE status = 'Pending' AND (lease_until IS NULL OR lease_until <= {now})
                 ORDER BY requested_at, id
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ids;
    }

    public async Task<ClaimedBillingOperation?> ClaimAsync(Guid operationId, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "billing-operation.claim", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var locked = await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.billing_operations
                 WHERE id = {operationId} AND status = 'Pending'
                 FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        if (locked.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var operation = await context.BillingOperations.SingleAsync(o => o.Id == operationId, cancellationToken);
        var claimed = operation.TryClaim(clock.UtcNow);
        var providerInvoiceId = operation.InvoiceId is { } invoiceId
            ? await context.Invoices
                .Where(i => i.Id == invoiceId && i.AccountId == operation.AccountId)
                .Select(i => i.ProviderInvoiceId)
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        var provided = operation.SubscriptionId is { } subscriptionId
            ? await context.Subscriptions
                .Where(s => s.Id == subscriptionId && s.AccountId == operation.AccountId)
                .Select(s => new { s.ProviderSubscriptionId, s.ProviderScheduleId })
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        // The people who take a member seat now are the ones the checkout charges for; an account always pays for at least one.
        var memberSeats = operation.Kind == BillingOperationKind.Checkout
            ? await context.Database
                .SqlQuery<int>($"SELECT GREATEST(member_seats, 1) AS \"Value\" FROM ops.billing_account_usage({operation.AccountId}, NULL)")
                .SingleAsync(cancellationToken)
            : 1;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return claimed
            ? new ClaimedBillingOperation(
                operation.Id, operation.AccountId, operation.OriginWorkspaceId, operation.Kind, operation.PlanFamily, operation.Attempts,
                providerInvoiceId, provided?.ProviderSubscriptionId, memberSeats, provided?.ProviderScheduleId)
            : null;
    }

    public async Task<string?> FindCustomerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-operation.find-customer", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var id = await context.Database
            .SqlQuery<string>($"""
                SELECT provider_customer_id AS "Value" FROM billing.billing_customers WHERE account_id = {accountId}
                """)
            .FirstOrDefaultAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return id;
    }

    public async Task<string> StoreCustomerOnceAsync(
        Guid accountId, string providerCustomerId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "billing-operation.store-customer", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var inserted = await context.Database.ExecuteSqlAsync($"""
            INSERT INTO billing.billing_customers (id, account_id, provider_customer_id, status, created_at, version)
            VALUES (gen_random_uuid(), {accountId}, {providerCustomerId}, 'Active', {at}, 1)
            ON CONFLICT (account_id) DO NOTHING
            """, cancellationToken);
        if (inserted > 0)
        {
            context.AccountAdminChanges.Add(AccountAdminChange.Record(
                accountId, AccountAdminChangeKinds.BillingCustomerCreated, null, "A payment customer was created for this account.", at));
            await context.SaveChangesAsync(cancellationToken);
        }

        var stored = await context.Database
            .SqlQuery<string>($"""
                SELECT provider_customer_id AS "Value" FROM billing.billing_customers WHERE account_id = {accountId}
                """)
            .SingleAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return stored;
    }

    public Task SucceedAsync(Guid operationId, string? url, CancellationToken cancellationToken) =>
        SettleAsync(operationId, "billing-operation.succeed", (operation, now) => operation.MarkSucceeded(url, now), cancellationToken);

    public Task SucceedDowngradeAsync(Guid operationId, ProviderScheduledChange change, CancellationToken cancellationToken) =>
        SettleWithSubscriptionAsync(
            operationId, "billing-operation.downgrade",
            async (operation, subscription, now, ct) =>
            {
                subscription.RecordScheduledPlan(operation.PlanId!.Value, change.EffectiveAt, change.ScheduleId, operation.RequestedBy, now);
                var name = await context.Plans.AsNoTracking().Where(p => p.Id == operation.PlanId).Select(p => p.Name).SingleAsync(ct);
                context.AccountAdminChanges.Add(AccountAdminChange.Record(
                    operation.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, operation.RequestedBy,
                    $"The payment provider scheduled the move to the {name} plan for {change.EffectiveAt:yyyy-MM-dd}.", now));
            },
            cancellationToken);

    public Task SucceedScheduleReleasedAsync(Guid operationId, CancellationToken cancellationToken) =>
        SettleWithSubscriptionAsync(
            operationId, "billing-operation.release",
            (operation, subscription, now, _) =>
            {
                if (subscription.ClearScheduledPlan(scheduleGone: true, operation.RequestedBy, now))
                    context.AccountAdminChanges.Add(AccountAdminChange.Record(
                        operation.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, operation.RequestedBy,
                        "The scheduled move to a lower plan was withdrawn.", now));
                return Task.CompletedTask;
            },
            cancellationToken);

    private async Task SettleWithSubscriptionAsync(
        Guid operationId, string operationName, Func<BillingOperation, Subscription, DateTimeOffset, CancellationToken, Task> apply,
        CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, operationName, Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var operation = await context.BillingOperations.SingleOrDefaultAsync(o => o.Id == operationId, cancellationToken);
        if (operation is { Status: BillingOperationStatus.Pending })
        {
            var now = clock.UtcNow;
            // The provider event of the same change may be applied right now: the rows of the account are taken in turn.
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM billing.subscriptions WHERE id = {operation.SubscriptionId} FOR UPDATE", cancellationToken);
            var subscription = await context.Subscriptions.SingleAsync(
                s => s.Id == operation.SubscriptionId && s.AccountId == operation.AccountId, cancellationToken);
            operation.MarkSucceeded(null, now);
            // An ended subscription has nothing left to schedule or to withdraw.
            if (subscription.Status is not (SubscriptionStatus.Canceled or SubscriptionStatus.Expired))
                await apply(operation, subscription, now, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public Task FailAsync(Guid operationId, string errorCode, CancellationToken cancellationToken) =>
        SettleAsync(operationId, "billing-operation.fail", (operation, now) => operation.MarkFailed(errorCode, now), cancellationToken);

    public Task RetryLaterAsync(Guid operationId, string errorCode, CancellationToken cancellationToken) =>
        SettleAsync(operationId, "billing-operation.retry", (operation, now) => operation.RetryLater(errorCode, now), cancellationToken);

    private async Task SettleAsync(
        Guid operationId, string operationName, Action<BillingOperation, DateTimeOffset> apply, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, operationName, Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        // A settled operation is never changed again: the domain methods do nothing unless it is still pending.
        var operation = await context.BillingOperations.SingleOrDefaultAsync(o => o.Id == operationId, cancellationToken);
        if (operation is not null)
        {
            apply(operation, clock.UtcNow);
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
