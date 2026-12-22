using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Billing.Stripe;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Applies stored provider events to subscription state under the background login. Each event is one unit of work:
/// the receipt row is locked with FOR UPDATE SKIP LOCKED (a concurrent worker skips it), then the account's subscription
/// rows are locked, so two events of one account never interleave. An event that links an unlinked subscription does so
/// only when exactly one open account-level subscription is a candidate; otherwise it is parked.
/// </summary>
internal sealed class BillingEventStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    IOptionsMonitor<StripeBillingOptions> stripe,
    IDateTimeProvider clock,
    ILogger<BillingEventStore> logger) : IBillingEventStore
{
    private static readonly SystemOperationReason ApplyReason =
        new("Billing", "Apply stored provider events to subscription state");

    private static readonly SubscriptionStatus[] LinkableStatuses =
        [SubscriptionStatus.Trialing, SubscriptionStatus.Active, SubscriptionStatus.PastDue, SubscriptionStatus.Unpaid, SubscriptionStatus.Incomplete];

    public async Task<IReadOnlyList<Guid>> ListPendingAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-event.list", ApplyReason);
        await using var read = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var backoff = BillingEventRunner.ParkBackoffSeconds;
        var ids = await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.billing_events
                 WHERE status = 'Received'
                    OR (status = 'Parked' AND updated_at <= {now} - make_interval(secs => park_attempts * {backoff}))
                 ORDER BY received_at, id
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await read.CommitAsync(cancellationToken);
        return ids;
    }

    public async Task<BillingEventOutcomeKind?> ApplyAsync(Guid eventId, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "billing-event.apply", ApplyReason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var claimed = await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.billing_events
                 WHERE id = {eventId} AND status IN ('Received', 'Parked')
                 FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        if (claimed.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var receipt = await context.BillingEvents.SingleAsync(e => e.Id == eventId, cancellationToken);
        var now = clock.UtcNow;
        var facts = ProviderEventFacts.Parse(receipt.RawData.Value);

        var (linked, linkTarget) = await ResolveAsync(facts, cancellationToken);
        var target = linked ?? linkTarget;
        var snapshot = target is null
            ? null
            : new SubscriptionSnapshot(target.Status, target.LastAppliedProviderCreatedAt, target.LastAppliedProviderEventId);
        var decision = BillingEventDecider.Decide(receipt.Type, facts, snapshot, receipt.ProviderCreatedAt, receipt.ProviderEventId);

        // The outcome reported to the runner is the one the receipt ends in: a park that reaches the cap is a failure.
        var outcome = decision.Kind;
        switch (decision.Kind)
        {
            case BillingEventOutcomeKind.Applied:
                {
                    var row = target!;
                    if (linked is null)
                        row.LinkProviderSubscription(facts.SubscriptionId!, null, now);

                    var before = row.Status;
                    var cancel = decision.CancelAtPeriodEnd ?? row.CancelAtPeriodEnd;
                    var changed = row.ApplyProviderState(decision.TargetStatus ?? row.Status, decision.Period, cancel, null, now);
                    row.RecordAppliedProviderEvent(receipt.ProviderCreatedAt, receipt.ProviderEventId, null, now);
                    var planChanged = await ApplyPlanFromPriceAsync(row, facts, now, cancellationToken);
                    receipt.MarkProcessed(null, now);
                    await TrackDeclineAsync(receipt.Type, row.AccountId, now, cancellationToken);

                    if (planChanged)
                    {
                        context.AccountAdminChanges.Add(AccountAdminChange.Record(
                            row.AccountId,
                            AccountAdminChangeKinds.BillingSubscriptionChanged,
                            null,
                            "A provider update moved the subscription to another plan.",
                            now));
                    }
                    else if (changed)
                    {
                        context.AccountAdminChanges.Add(AccountAdminChange.Record(
                            row.AccountId,
                            AccountAdminChangeKinds.BillingSubscriptionChanged,
                            null,
                            before == row.Status
                                ? "A provider update changed the subscription terms."
                                : $"The subscription status changed to {row.Status}.",
                            now));
                    }
                    break;
                }

            case BillingEventOutcomeKind.Superseded:
                receipt.MarkSuperseded(null, now);
                break;

            case BillingEventOutcomeKind.Parked:
                if (receipt.ParkAttempts + 1 >= BillingEventRunner.MaxParkAttempts)
                {
                    receipt.MarkFailed("Parked too long: the subscription was never found.", null, now);
                    outcome = BillingEventOutcomeKind.Failed;
                }
                else
                    receipt.MarkParked(decision.Reason ?? "Parked.", null, now);
                break;

            case BillingEventOutcomeKind.Failed:
                receipt.MarkFailed(decision.Reason ?? "Not applicable.", null, now);
                break;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return outcome;
    }

    /// <summary>
    /// A failed payment marks the account's default card as declined (once per streak, so retries do not repeat the notice); the
    /// next paid invoice clears it. Only an applied event gets here: a superseded or parked one changes nothing.
    /// </summary>
    private async Task TrackDeclineAsync(BillingEventType type, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (type == BillingEventType.InvoicePaymentFailed)
        {
            await context.Database.ExecuteSqlAsync($"""
                UPDATE billing.payment_methods
                   SET declined_at = {now}, updated_at = {now}, version = version + 1
                 WHERE account_id = {accountId} AND is_default AND status = 'Active' AND declined_at IS NULL
                """, cancellationToken);
        }
        else if (type == BillingEventType.InvoicePaid)
        {
            await context.Database.ExecuteSqlAsync($"""
                UPDATE billing.payment_methods
                   SET declined_at = NULL, updated_at = {now}, version = version + 1
                 WHERE account_id = {accountId} AND declined_at IS NOT NULL
                """, cancellationToken);
        }
    }

    /// <summary>
    /// A subscription the provider now bills at a mapped price is on that price's plan family: a checkout that settled moves
    /// a Free row to the paid plan. The plan widens only while the subscription is Active or Trialing, so an unpaid or
    /// incomplete checkout gives nothing; a price with no mapping leaves the plan alone. A row already on a revision of the
    /// family keeps its revision (an older price is never replaced silently); a new family gets the newest active revision.
    /// </summary>
    private async Task<bool> ApplyPlanFromPriceAsync(
        Subscription row, ProviderEventFacts facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (facts.PriceId is not { } priceId || row.Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing))
            return false;
        var family = stripe.CurrentValue.Prices
            .Where(p => string.Equals(p.Value, priceId, StringComparison.Ordinal))
            .Select(p => p.Key.Trim().ToLowerInvariant())
            .FirstOrDefault();
        if (family is null) return false;

        var current = await context.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == row.PlanId, cancellationToken);
        if (current is not null && current.FamilyKey == family) return false;

        var target = await context.Plans.AsNoTracking()
            .Where(p => p.FamilyKey == family && p.Status == PlanStatus.Active)
            .OrderByDescending(p => p.Revision)
            .FirstOrDefaultAsync(cancellationToken);
        return target is not null && row.ApplyProviderPlan(target.Id, target.Tier, now);
    }

    public async Task FailAsync(Guid eventId, string reason, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "billing-event.fail", ApplyReason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var receipt = await context.BillingEvents
            .SingleOrDefaultAsync(e => e.Id == eventId && (e.Status == BillingEventStatus.Received || e.Status == BillingEventStatus.Parked), cancellationToken);
        if (receipt is not null)
        {
            receipt.MarkFailed(reason, null, clock.UtcNow);
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Finds the subscription row the event refers to: by its linked provider id, or (once) by linking the one open account
    /// subscription that has no provider id yet. The account's subscription rows are locked first, so concurrent events of
    /// the account resolve one after the other.
    /// </summary>
    private async Task<(Subscription? Linked, Subscription? LinkTarget)> ResolveAsync(
        ProviderEventFacts facts, CancellationToken cancellationToken)
    {
        if (facts.SubscriptionId is null) return (null, null);

        var accountId = await context.Database
            .SqlQuery<Guid?>($"""
                SELECT account_id AS "Value" FROM billing.subscriptions
                 WHERE provider_subscription_id = {facts.SubscriptionId}
                 LIMIT 1
                """)
            .FirstOrDefaultAsync(cancellationToken);

        if (accountId is null && facts.CustomerId is not null)
        {
            accountId = await context.Database
                .SqlQuery<Guid?>($"""
                    SELECT account_id AS "Value" FROM billing.billing_customers
                     WHERE provider_customer_id = {facts.CustomerId}
                     LIMIT 1
                    """)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (accountId is null) return (null, null);

        await context.Database
            .SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM billing.subscriptions
                 WHERE account_id = {accountId.Value} AND workspace_id IS NULL
                 FOR UPDATE
                """)
            .ToListAsync(cancellationToken);

        var rows = await context.Subscriptions
            .Where(s => s.AccountId == accountId.Value && s.WorkspaceId == null)
            .ToListAsync(cancellationToken);

        var linked = rows.SingleOrDefault(s => s.ProviderSubscriptionId == facts.SubscriptionId);
        if (linked is not null) return (linked, null);

        var candidates = rows
            .Where(s => s.ProviderSubscriptionId is null && LinkableStatuses.Contains(s.Status))
            .ToList();
        return candidates.Count == 1 ? (null, candidates[0]) : (null, null);
    }
}
