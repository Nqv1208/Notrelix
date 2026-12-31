using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Lifecycle;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Billing.Stripe;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Applies stored provider events to subscription and invoice state under the background login. Each event is one unit of work:
/// the receipt row is locked with FOR UPDATE SKIP LOCKED (a concurrent worker skips it), then the account's subscription
/// rows are locked, so two events of one account never interleave. An event that links an unlinked subscription does so
/// only when exactly one open account-level subscription is a candidate; otherwise it is parked. An invoice event first creates
/// or updates the account's invoice, by the invoice's own order, so a settlement is recorded even while the subscription it
/// belongs to is still waited for.
/// </summary>
internal sealed class BillingEventStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    IOptionsMonitor<StripeBillingOptions> stripe,
    ProviderCardSync cards,
    BillingPlanCatalogReader catalog,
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
        // One scope serves a whole pass: a row read for an earlier event would be served again from memory, although another
        // worker may have changed it since.
        context.ChangeTracker.Clear();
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

        var stored = await context.BillingEvents.AsNoTracking().SingleAsync(e => e.Id == eventId, cancellationToken);
        var now = clock.UtcNow;
        var facts = ProviderEventFacts.Parse(stored.RawData.Value);

        var accountId = await ResolveAccountAsync(facts, cancellationToken);
        if (accountId is { } owner && facts.SubscriptionId is { } named && BillingEventDecider.CarriesState(stored.Type))
            await EnsureDefaultSubscriptionAsync(owner, named, now, cancellationToken);
        var receipt = await context.BillingEvents.SingleAsync(e => e.Id == eventId, cancellationToken);
        var (linked, linkTarget) = await ResolveAsync(facts, accountId, cancellationToken);
        var target = linked ?? linkTarget;
        var snapshot = target is null
            ? null
            : new SubscriptionSnapshot(
                target.Status, target.LastAppliedProviderCreatedAt, target.LastAppliedProviderEventId, target.LastAppliedProviderEventRank,
                receipt.Type == BillingEventType.InvoicePaid && await OwesAnotherInvoiceAsync(target, facts, cancellationToken),
                !BillingEventDecider.CarriesState(receipt.Type) || await NewerStateSeenAsync(receipt, facts, cancellationToken));
        var aboutCards = receipt.Type == BillingEventType.PaymentMethodsChanged;
        var concernsSubscription = !aboutCards && BillingEventDecider.ConcernsSubscription(receipt.Type, facts);
        var invoiceChange = await ApplyInvoiceAsync(
            receipt, facts, accountId, linked?.Id ?? (concernsSubscription ? linkTarget?.Id : null), now, cancellationToken);
        var decision = aboutCards
            ? await cards.ApplyAsync(facts, now, cancellationToken)
            : concernsSubscription
                ? BillingEventDecider.Decide(receipt.Type, facts, snapshot, receipt.ProviderCreatedAt, receipt.ProviderEventId)
                : BillingEventDecider.DecideInvoice(receipt.Type, facts, accountId is not null, invoiceChange);

        // The outcome reported to the runner is the one the receipt ends in: a park that reaches the cap is a failure.
        var outcome = decision.Kind;
        switch (decision.Kind)
        {
            case BillingEventOutcomeKind.Applied when !concernsSubscription:
                receipt.MarkProcessed(null, now);
                if (accountId is { } invoiced) await cards.TrackDeclineAsync(receipt.Type, invoiced, now, cancellationToken);
                break;

            case BillingEventOutcomeKind.Applied:
                {
                    var row = target!;
                    if (linked is null)
                        row.LinkProviderSubscription(facts.SubscriptionId!, null, now);

                    var before = (row.Status, row.CancelAtPeriodEnd);
                    var cancel = decision.CancelAtPeriodEnd ?? row.CancelAtPeriodEnd;
                    var changed = row.ApplyProviderState(
                        decision.TargetStatus ?? row.Status, decision.Period, cancel, null, now, receipt.ProviderCreatedAt);
                    var rank = BillingEventDecider.RankOf(receipt.Type);
                    // An end is applied even when it reads as out of order; the order of the row never goes back for it.
                    if (!row.IsSupersededBy(receipt.ProviderCreatedAt, receipt.ProviderEventId, rank))
                        row.RecordAppliedProviderEvent(receipt.ProviderCreatedAt, receipt.ProviderEventId, null, now, rank);
                    var planBefore = row.PlanId;
                    var planChanged = await ApplyPlanFromPriceAsync(row, facts, now, cancellationToken);
                    var scheduleEnd = await FollowScheduleAsync(row, receipt, facts, now, cancellationToken);
                    var billedBefore = row.BilledQuantity;
                    var membersChanged = facts.Quantity is { } quantity && row.ApplyProviderQuantity(quantity, now) && billedBefore is not null;
                    receipt.MarkProcessed(null, now);
                    await cards.TrackDeclineAsync(receipt.Type, row.AccountId, now, cancellationToken);
                    await cards.FollowSubscriptionAsync(row, facts, now, cancellationToken);

                    if (planChanged)
                    {
                        context.AccountAdminChanges.Add(AccountAdminChange.Record(
                            row.AccountId,
                            AccountAdminChangeKinds.BillingSubscriptionChanged,
                            null,
                            $"A provider update moved the subscription from the {await PlanNameAsync(planBefore, cancellationToken)} plan to the {await PlanNameAsync(row.PlanId, cancellationToken)} plan.",
                            now, AccountAdminChangeSources.PaymentProvider));
                    }
                    else if (changed)
                    {
                        context.AccountAdminChanges.Add(AccountAdminChange.Record(
                            row.AccountId,
                            AccountAdminChangeKinds.BillingSubscriptionChanged,
                            null,
                            SummaryOf(before, row),
                            now, AccountAdminChangeSources.PaymentProvider));
                    }

                    if (scheduleEnd is not null)
                    {
                        context.AccountAdminChanges.Add(AccountAdminChange.Record(
                            row.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, null, scheduleEnd, now,
                            AccountAdminChangeSources.PaymentProvider));
                    }

                    if (membersChanged)
                    {
                        context.AccountAdminChanges.Add(AccountAdminChange.Record(
                            row.AccountId,
                            AccountAdminChangeKinds.BillingSubscriptionChanged,
                            null,
                            $"The number of billed members changed from {billedBefore} to {row.BilledQuantity}.",
                            now, AccountAdminChangeSources.PaymentProvider));
                    }
                    break;
                }

            case BillingEventOutcomeKind.Superseded when invoiceChange is not (null or InvoiceChange.Superseded):
                // Too old for the subscription, new for the invoice: a settlement often arrives after a later subscription update.
                // The card follows the invoice, so a late settlement still clears its declined state.
                receipt.MarkProcessed(null, now);
                if (accountId is { } settled) await cards.TrackDeclineAsync(receipt.Type, settled, now, cancellationToken);
                outcome = BillingEventOutcomeKind.Applied;
                break;

            case BillingEventOutcomeKind.Superseded:
                receipt.MarkSuperseded(null, now);
                break;

            case BillingEventOutcomeKind.Parked:
                if (receipt.ParkAttempts + 1 >= BillingEventRunner.MaxParkAttempts)
                {
                    receipt.MarkFailed(
                        aboutCards
                            ? "Parked too long: the cards could not be read from the provider."
                            : concernsSubscription
                                ? "Parked too long: the subscription was never found."
                                : "Parked too long: the billing customer was never found.",
                        null, now);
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
        logger.LogInformation(
            "Billing provider event {ProviderEventId} ({EventType}) settled {Outcome}, operation {OperationId}",
            receipt.ProviderEventId, receipt.ProviderEventType, outcome, BillingOperationTrace.OperationIdOf(receipt.RawData.Value));
        return outcome;
    }

    /// <summary>
    /// Keeps the scheduled plan change in step with what the provider reports: it took effect when the subscription is on that plan,
    /// and it is gone when the subscription ended or a report made after it was confirmed carries no schedule. Returns the words of
    /// the account's history, or null when nothing changed.
    /// </summary>
    private async Task<string?> FollowScheduleAsync(
        Subscription row, BillingEvent receipt, ProviderEventFacts facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ended = row.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired;
        var state = BillingEventDecider.CarriesState(receipt.Type);
        if (row.ScheduledPlanId is not { } scheduled)
        {
            // Released after the change took effect: nothing is left to release.
            if (ended || state && facts.ScheduleId is null) row.ClearScheduledPlan(scheduleGone: true, null, now);
            return null;
        }

        var families = await context.Plans.AsNoTracking()
            .Where(p => p.Id == row.PlanId || p.Id == scheduled)
            .Select(p => p.FamilyKey).Distinct().CountAsync(cancellationToken);
        if (!ended && families == 1)
        {
            row.ClearScheduledPlan(scheduleGone: state && facts.ScheduleId is null, null, now);
            return "The scheduled move to a lower plan took effect.";
        }

        // The report is dated to the second, so one made in the second of the confirmation counts as made before it.
        var withdrawn = state && facts.ScheduleId is null && receipt.ProviderCreatedAt > row.ScheduledPlanSetAt;
        if (!ended && !withdrawn) return null;
        row.ClearScheduledPlan(scheduleGone: true, null, now);
        return "The scheduled move to a lower plan was withdrawn at the payment provider.";
    }

    private Task<string> PlanNameAsync(Guid planId, CancellationToken cancellationToken) =>
        context.Plans.AsNoTracking().Where(p => p.Id == planId).Select(p => p.Name).SingleAsync(cancellationToken);

    /// <summary>What a provider update did to the subscription, in the words of the account's history.</summary>
    private static string SummaryOf((SubscriptionStatus Status, bool CancelAtPeriodEnd) before, Subscription row)
    {
        if (before.Status != row.Status)
        {
            return row.Status switch
            {
                SubscriptionStatus.Canceled => "The subscription ended; the account is on Free limits.",
                SubscriptionStatus.PastDue => "A payment is overdue; the subscription status changed to PastDue.",
                _ => $"The subscription status changed to {row.Status}.",
            };
        }

        if (before.CancelAtPeriodEnd != row.CancelAtPeriodEnd)
        {
            return row.CancelAtPeriodEnd
                ? $"The subscription will end on {row.CurrentPeriodEnd:yyyy-MM-dd} and will not renew."
                : "The scheduled cancellation was withdrawn; the subscription renews.";
        }

        return "A provider update changed the subscription terms.";
    }

    /// <summary>
    /// True when a subscription event newer than this one was already read for the same provider subscription. One that was dropped
    /// counts too: an unpaid state that changed nothing still means that an older paid one is out of date.
    /// </summary>
    private async Task<bool> NewerStateSeenAsync(BillingEvent receipt, ProviderEventFacts facts, CancellationToken cancellationToken)
    {
        var seen = await context.BillingEvents.AsNoTracking()
            .Where(e => e.ObjectId == facts.SubscriptionId
                && (e.Status == BillingEventStatus.Processed || e.Status == BillingEventStatus.Superseded)
                && e.ProviderCreatedAt >= receipt.ProviderCreatedAt
                && (e.Type == BillingEventType.SubscriptionCreated || e.Type == BillingEventType.SubscriptionUpdated
                    || e.Type == BillingEventType.SubscriptionDeleted))
            .Select(e => new { e.ProviderCreatedAt, e.Type, e.ProviderEventId })
            .ToListAsync(cancellationToken);
        var rank = BillingEventDecider.RankOf(receipt.Type);
        return seen.Exists(e => e.ProviderCreatedAt > receipt.ProviderCreatedAt
            || BillingEventDecider.RankOf(e.Type) > rank
            || (BillingEventDecider.RankOf(e.Type) == rank && string.CompareOrdinal(e.ProviderEventId, receipt.ProviderEventId) >= 0));
    }

    /// <summary>True when another issued invoice of the subscription is open after a failed payment.</summary>
    private Task<bool> OwesAnotherInvoiceAsync(Subscription subscription, ProviderEventFacts facts, CancellationToken cancellationToken)
    {
        var paidId = facts.Invoice?.Issued.ProviderInvoiceId;
        return context.Invoices.AnyAsync(
            i => i.AccountId == subscription.AccountId && i.SubscriptionId == subscription.Id
                && i.Status == InvoiceStatus.Open && i.LastPaymentFailedAt != null && i.ProviderInvoiceId != paidId,
            cancellationToken);
    }

    /// <summary>
    /// Creates or updates the account's invoice from an invoice event, once: events of one invoice take one lock, the invoice is
    /// found by the provider's id, and its own order decides whether the event still says something new. Null when the event is
    /// not about an invoice, does not carry an issued one, or its account is not known yet. An overdue and recovery policy starts
    /// from the facts raised here (<c>InvoicePaymentFailed</c>, <c>InvoicePaid</c>).
    /// </summary>
    private async Task<InvoiceChange?> ApplyInvoiceAsync(
        BillingEvent receipt, ProviderEventFacts facts, Guid? accountId, Guid? subscriptionId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!BillingEventDecider.IsInvoiceEvent(receipt.Type)) return null;
        if (facts.Invoice is not { } reported
            || reported.ProgressFor(receipt.Type, receipt.ProviderCreatedAt, receipt.ProviderEventId) is not { } progress)
        {
            logger.LogWarning("Billing event {EventId} does not carry an issued invoice; none was recorded", receipt.Id);
            return null;
        }
        if (accountId is not { } account) return null;

        var providerInvoiceId = reported.Issued.ProviderInvoiceId;
        var lockKey = "billing-invoice:" + providerInvoiceId;
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);

        var invoice = await context.Invoices.SingleOrDefaultAsync(i => i.ProviderInvoiceId == providerInvoiceId, cancellationToken);
        if (invoice is null)
        {
            invoice = Invoice.RecordIssued(account, subscriptionId, reported.Issued, now);
            context.Invoices.Add(invoice);
        }
        else if (invoice.AccountId != account)
        {
            throw new InvalidOperationException("The invoice is recorded for another account.");
        }
        else if (subscriptionId is { } known)
        {
            invoice.NameSubscription(known, now);
        }

        var change = invoice.ApplyProgress(progress, now);
        var summary = change switch
        {
            InvoiceChange.Paid => $"Invoice {invoice.Number} was paid.",
            InvoiceChange.PaymentFailed => $"A payment of invoice {invoice.Number} failed.",
            InvoiceChange.Voided => $"Invoice {invoice.Number} was voided.",
            InvoiceChange.Uncollectible => $"Collection of invoice {invoice.Number} stopped.",
            _ => null,
        };
        if (summary is not null)
        {
            context.AccountAdminChanges.Add(AccountAdminChange.Record(
                account, AccountAdminChangeKinds.BillingInvoiceChanged, null, summary, now, AccountAdminChangeSources.PaymentProvider));
        }

        return change;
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

    public async Task<BillingEventOutcomeKind> RetryLaterAsync(Guid eventId, string reason, CancellationToken cancellationToken)
    {
        var outcome = BillingEventOutcomeKind.Parked;
        await RecordAsync(eventId, (receipt, now) =>
        {
            if (receipt.ParkAttempts + 1 < BillingEventRunner.MaxParkAttempts)
            {
                receipt.MarkParked(reason, null, now);
                return;
            }

            receipt.MarkFailed(reason, null, now);
            outcome = BillingEventOutcomeKind.Failed;
        }, cancellationToken);
        return outcome;
    }

    public Task FailAsync(Guid eventId, string reason, CancellationToken cancellationToken) =>
        RecordAsync(eventId, (receipt, now) => receipt.MarkFailed(reason, null, now), cancellationToken);

    /// <summary>Writes what happened to a still pending receipt, in its own unit of work, after the failed one rolled back.</summary>
    private async Task RecordAsync(Guid eventId, Action<BillingEvent, DateTimeOffset> record, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "billing-event.fail", ApplyReason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var receipt = await context.BillingEvents
            .SingleOrDefaultAsync(e => e.Id == eventId && (e.Status == BillingEventStatus.Received || e.Status == BillingEventStatus.Parked), cancellationToken);
        if (receipt is not null)
        {
            record(receipt, clock.UtcNow);
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>The account an event is about: that of its linked subscription, or else of its provider customer.</summary>
    private async Task<Guid?> ResolveAccountAsync(ProviderEventFacts facts, CancellationToken cancellationToken)
    {
        var accountId = facts.SubscriptionId is null
            ? null
            : await context.Database
                .SqlQuery<Guid?>($"""
                    SELECT account_id AS "Value" FROM billing.subscriptions
                     WHERE provider_subscription_id = {facts.SubscriptionId}
                     LIMIT 1
                    """)
                .FirstOrDefaultAsync(cancellationToken);
        if (accountId is not null || facts.CustomerId is null) return accountId;

        return await context.Database
            .SqlQuery<Guid?>($"""
                SELECT account_id AS "Value" FROM billing.billing_customers
                 WHERE provider_customer_id = {facts.CustomerId}
                 LIMIT 1
                """)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The lifecycle pass gives a new account its Free subscription up to a minute after sign-up, and a purchase does not wait
    /// for it. An event of a live account that has no open subscription row yet gets the row that pass would create, so there
    /// is one to link; a subscription the account already has under this provider id is left to <see cref="ResolveAsync"/>.
    /// </summary>
    private async Task EnsureDefaultSubscriptionAsync(
        Guid accountId, string providerSubscriptionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var missing = await context.Database
            .SqlQuery<Guid>($"""
                SELECT a.id AS "Value" FROM account.accounts a
                 WHERE a.id = {accountId} AND a.status IN ('Active', 'Trialing') AND a.deleted_at IS NULL
                   AND NOT EXISTS (
                       SELECT 1 FROM billing.subscriptions s
                        WHERE s.account_id = a.id AND s.workspace_id IS NULL
                          AND (s.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')
                               OR s.provider_subscription_id = {providerSubscriptionId}))
                """)
            .ToListAsync(cancellationToken);
        if (missing.Count == 0) return;

        var free = await catalog.GetDefaultAsync(cancellationToken);
        var (start, end) = BillingLifecycleDecider.NextFreePeriod(now, now);
        await BillingLifecycleStore.TryAddDefaultSubscriptionAsync(context, accountId, free, start, end, now, cancellationToken);
        // Drops the added row and what its save queued, also when another writer won; every read below is fresh.
        context.ChangeTracker.Clear();
    }

    /// <summary>
    /// Finds the subscription row the event refers to: by its linked provider id, or (once) by linking the one open account
    /// subscription that has no provider id yet. The account's subscription rows are locked first, so concurrent events of
    /// the account resolve one after the other.
    /// </summary>
    private async Task<(Subscription? Linked, Subscription? LinkTarget)> ResolveAsync(
        ProviderEventFacts facts, Guid? accountId, CancellationToken cancellationToken)
    {
        if (facts.SubscriptionId is null || accountId is null) return (null, null);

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
