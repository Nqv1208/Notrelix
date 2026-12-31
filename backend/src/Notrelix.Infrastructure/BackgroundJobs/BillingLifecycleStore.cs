using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Lifecycle;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Moves platform-managed subscriptions through their lifecycle under the background login. Each subscription is one unit of
/// work: the row is locked with FOR UPDATE SKIP LOCKED (a concurrent worker skips it) and the policy decides again from the
/// locked row, so a repeat run changes nothing. The default Free subscription of an account is guarded by the unique index
/// of one open account-level subscription, so a race with an operator plan change creates one row, never two.
/// </summary>
internal sealed class BillingLifecycleStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    BillingPlanCatalogReader catalog,
    ILogger<BillingLifecycleStore> logger) : IBillingLifecycleStore
{
    private static readonly SystemOperationReason LifecycleReason =
        new("Billing", "Advance platform-managed subscriptions through their lifecycle");

    private static readonly SubscriptionStatus[] ManagedStatuses = [SubscriptionStatus.Trialing, SubscriptionStatus.Active];

    public async Task<int> EnsureDefaultSubscriptionsAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-lifecycle.ensure-default", LifecycleReason);
        await using var read = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var accountIds = await context.Database
            .SqlQuery<Guid>($"""
                SELECT a.id AS "Value" FROM account.accounts a
                 WHERE a.status IN ('Active', 'Trialing') AND a.deleted_at IS NULL
                   AND NOT EXISTS (
                       SELECT 1 FROM billing.subscriptions s
                        WHERE s.account_id = a.id AND s.workspace_id IS NULL
                          AND s.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete'))
                 ORDER BY a.created_at, a.id
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await read.CommitAsync(cancellationToken);
        if (accountIds.Count == 0) return 0;

        var free = await catalog.GetDefaultAsync(cancellationToken);
        var (start, end) = BillingLifecycleDecider.NextFreePeriod(now, now);
        var created = 0;
        foreach (var accountId in accountIds)
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            await rls.ApplyAsync(cancellationToken);
            if (await TryAddDefaultSubscriptionAsync(context, accountId, free, start, end, now, cancellationToken)) created++;
            await transaction.CommitAsync(cancellationToken);
        }

        context.ChangeTracker.Clear();
        return created;
    }

    /// <summary>
    /// Adds the account's default Free subscription in the caller's unit of work. False when another writer created the
    /// account's subscription first: the account has one, which is the goal. The save's savepoint keeps the unit of work usable.
    /// </summary>
    internal static async Task<bool> TryAddDefaultSubscriptionAsync(
        ApplicationDbContext context, Guid accountId, BillingPlanDefinition free, DateTimeOffset start, DateTimeOffset end,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.Subscriptions.Add(Subscription.Create(accountId, free.PlanId, free.Tier, start, end, createdBy: null, now));
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    public async Task<int> ExpireOverridesAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "billing-lifecycle.expire-overrides", LifecycleReason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var due = await context.Entitlements
            .Where(e => e.Source == EntitlementSource.Manual && e.Status == EntitlementStatus.Active && e.ExpiresAt <= now)
            .OrderBy(e => e.ExpiresAt)
            .Take(take)
            .ToListAsync(cancellationToken);
        foreach (var entitlement in due) entitlement.MarkExpired(now);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return due.Count;
    }

    public async Task<(int Operations, int Events)> CountStuckAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-lifecycle.count-stuck", LifecycleReason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var operations = await context.BillingOperations
            .CountAsync(o => o.Status == BillingOperationStatus.Pending && o.RequestedAt < before, cancellationToken);
        var events = await context.BillingEvents
            .CountAsync(e => e.Status == BillingEventStatus.Received && e.ReceivedAt < before, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (operations, events);
    }

    public async Task<IReadOnlyList<Guid>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-lifecycle.list", LifecycleReason);
        await using var read = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var ids = await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.subscriptions
                 WHERE workspace_id IS NULL AND provider_subscription_id IS NULL
                   AND status IN ('Trialing', 'Active') AND current_period_end <= {now}
                 ORDER BY current_period_end, id
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await read.CommitAsync(cancellationToken);
        return ids;
    }

    public async Task<BillingLifecycleOutcome?> ApplyAsync(Guid subscriptionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "billing-lifecycle.apply", LifecycleReason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var claimed = await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.subscriptions WHERE id = {subscriptionId} FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        if (claimed.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var row = await context.Subscriptions.SingleAsync(s => s.Id == subscriptionId, cancellationToken);
        var action = BillingLifecycleDecider.Decide(
            new BillingLifecycleSnapshot(
                row.Status, row.Tier, row.CurrentPeriodEnd, row.CancelAtPeriodEnd, row.ProviderSubscriptionId is not null, row.WorkspaceId is null),
            now);

        BillingLifecycleOutcome outcome;
        switch (action)
        {
            case BillingLifecycleAction.EndTrial:
                {
                    var free = await catalog.GetDefaultAsync(cancellationToken);
                    var (start, end) = BillingLifecycleDecider.NextFreePeriod(now, now);
                    row.EndTrial(free.PlanId, free.Tier, start, end, null, now);
                    context.AccountAdminChanges.Add(AccountAdminChange.Record(
                        row.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, null,
                        "The trial ended without a payment method; the account is on the Free plan.", now));
                    outcome = BillingLifecycleOutcome.TrialEnded;
                    break;
                }

            case BillingLifecycleAction.Renew:
                {
                    var (start, end) = BillingLifecycleDecider.NextFreePeriod(row.CurrentPeriodEnd, now);
                    row.Renew(start, end, null, now);
                    outcome = BillingLifecycleOutcome.Renewed;
                    break;
                }

            case BillingLifecycleAction.Expire:
                row.Expire(null, now);
                context.AccountAdminChanges.Add(AccountAdminChange.Record(
                    row.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, null,
                    "The paid term ended and nothing renewed it; the account is on Free limits.", now));
                outcome = BillingLifecycleOutcome.Expired;
                break;

            case BillingLifecycleAction.Cancel:
                row.CancelImmediately(null, now);
                context.AccountAdminChanges.Add(AccountAdminChange.Record(
                    row.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, null,
                    "The scheduled cancellation took effect at the end of the period; the account is on Free limits.", now));
                outcome = BillingLifecycleOutcome.Canceled;
                break;

            default:
                await transaction.RollbackAsync(cancellationToken);
                return BillingLifecycleOutcome.Unchanged;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return outcome;
    }
}
