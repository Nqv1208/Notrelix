using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Billing.PaymentMethods;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Keeps the stored cards equal to the ones the provider keeps, for changes made on the provider's own pages (a checkout, the
/// billing portal, a card the network renewed). An event only says that something changed: the cards and the default are read
/// again from the provider under the account's payment method lock, so late, repeated and out-of-order events all end in the
/// provider's current state, and a change a person makes in the application at the same time is waited for, never overwritten.
/// Runs inside the unit of work of <see cref="BillingEventStore"/>, on the background login.
/// </summary>
internal sealed class ProviderCardSync(
    ApplicationDbContext context, IPaymentMethodProvider provider, ILogger<ProviderCardSync> logger)
{
    /// <summary>Applies one event about a customer's cards.</summary>
    public async Task<BillingEventDecision> ApplyAsync(ProviderEventFacts facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (facts.CustomerId is not { } customerId) return BillingEventDecision.Fail("The event does not name a customer.");

        var accountId = await context.Database
            .SqlQuery<Guid?>($"""
                SELECT account_id AS "Value" FROM billing.billing_customers
                 WHERE provider_customer_id = {customerId}
                 LIMIT 1
                """)
            .FirstOrDefaultAsync(cancellationToken);
        if (accountId is not { } account) return BillingEventDecision.Park("The customer is not known yet.");

        var charged = BoundedPaymentMethodStore.ChargedStatuses;
        var subscriptionId = await context.Subscriptions.AsNoTracking()
            .Where(s => s.AccountId == account && s.WorkspaceId == null
                && s.ProviderSubscriptionId != null && charged.Contains(s.Status))
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => s.ProviderSubscriptionId)
            .FirstOrDefaultAsync(cancellationToken);
        return await RefreshAsync(account, customerId, subscriptionId, now, cancellationToken);
    }

    /// <summary>
    /// After a subscription event was applied: a subscription that now names another card than the stored default (a checkout
    /// that settled) refreshes the cards. The subscription change stands whatever the provider answers; the next event about the
    /// account's cards or subscription repeats a read that failed.
    /// </summary>
    public async Task FollowSubscriptionAsync(
        Subscription subscription, ProviderEventFacts facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (facts.DefaultMethodId is not { } methodId || facts.CustomerId is not { } customerId
            || !BoundedPaymentMethodStore.ChargedStatuses.Contains(subscription.Status)
            || await context.PaymentMethods.AsNoTracking().AnyAsync(
                m => m.AccountId == subscription.AccountId && m.IsDefault && m.ProviderMethodId == methodId, cancellationToken))
            return;

        var outcome = await RefreshAsync(subscription.AccountId, customerId, facts.SubscriptionId, now, cancellationToken);
        if (outcome.Kind != BillingEventOutcomeKind.Applied)
            logger.LogWarning("The cards of account {AccountId} were not refreshed after a subscription event ({Reason})",
                subscription.AccountId, outcome.Reason);
    }

    /// <summary>
    /// A failed payment marks the account's default card as declined (once per streak, so retries do not repeat the notice); the
    /// next paid invoice clears it.
    /// </summary>
    public async Task TrackDeclineAsync(BillingEventType type, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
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

    private async Task<BillingEventDecision> RefreshAsync(
        Guid accountId, string customerId, string? subscriptionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The lock the bounded functions of migration 050 take: one change of an account's cards at a time.
        await context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended('billing-payment-methods:' || {accountId}::text, 0))", cancellationToken);

        var read = await provider.ReadCardsAsync(customerId, subscriptionId, cancellationToken);
        if (!read.Succeeded)
        {
            return read.Retryable
                ? BillingEventDecision.Park("The provider could not be asked for the cards.")
                : BillingEventDecision.Fail($"The provider refused to list the cards ({read.ErrorCode}).");
        }

        // A card kept by the provider was entered for the account; it is filed under the workspace whose person last went to the
        // provider's pages, else the account's first workspace, because its notices go to that workspace's billing managers.
        var workspaceId = await context.Database
            .SqlQuery<Guid?>($"""
                SELECT w.id AS "Value"
                  FROM workspace.workspaces w
                  LEFT JOIN LATERAL (
                       SELECT max(o.requested_at) AS last_visit FROM billing.billing_operations o
                        WHERE o.account_id = w.account_id AND o.origin_workspace_id = w.id) v ON true
                 WHERE w.account_id = {accountId} AND w.deleted_at IS NULL
                 ORDER BY v.last_visit DESC NULLS LAST, w.created_at, w.id
                 LIMIT 1
                """)
            .FirstOrDefaultAsync(cancellationToken);
        if (workspaceId is not { } workspace) return BillingEventDecision.Fail("The account has no workspace.");

        var cards = read.Value!.Cards;
        var changed = 0;
        foreach (var card in cards)
        {
            // A card that was removed stays removed: the provider never attaches a detached card again.
            changed += await context.Database.ExecuteSqlAsync($"""
                INSERT INTO billing.payment_methods AS m (
                    id, account_id, workspace_id, provider, provider_method_id, last4, brand, expiry_month, expiry_year,
                    status, is_default, created_at, version)
                VALUES (
                    {Guid.NewGuid()}, {accountId}, {workspace}, 'Stripe', {card.MethodId}, {card.Last4}, {card.Brand},
                    {card.ExpiryMonth}, {card.ExpiryYear}, 'Active', false, {now}, 1)
                ON CONFLICT (provider, provider_method_id) DO UPDATE
                   SET last4 = EXCLUDED.last4, brand = EXCLUDED.brand, expiry_month = EXCLUDED.expiry_month,
                       expiry_year = EXCLUDED.expiry_year, updated_at = {now}, version = m.version + 1
                 WHERE m.account_id = EXCLUDED.account_id AND m.status <> 'Removed'
                   AND (m.last4, m.brand, m.expiry_month, m.expiry_year)
                       IS DISTINCT FROM (EXCLUDED.last4, EXCLUDED.brand, EXCLUDED.expiry_month, EXCLUDED.expiry_year)
                """, cancellationToken);
        }

        var kept = cards.Select(c => c.MethodId).ToArray();
        changed += await context.Database.ExecuteSqlAsync($"""
            UPDATE billing.payment_methods
               SET status = 'Removed', is_default = false, updated_at = {now}, version = version + 1
             WHERE account_id = {accountId} AND provider = 'Stripe' AND status <> 'Removed' AND NOT (provider_method_id = ANY({kept}))
            """, cancellationToken);

        // The old default is cleared first: the index allows one active default per account.
        var defaultId = read.Value.DefaultMethodId ?? string.Empty;
        changed += await context.Database.ExecuteSqlAsync($"""
            UPDATE billing.payment_methods
               SET is_default = false, updated_at = {now}, version = version + 1
             WHERE account_id = {accountId} AND is_default AND provider_method_id <> {defaultId}
            """, cancellationToken);
        changed += await context.Database.ExecuteSqlAsync($"""
            UPDATE billing.payment_methods
               SET is_default = true, updated_at = {now}, version = version + 1
             WHERE account_id = {accountId} AND NOT is_default AND status = 'Active' AND provider_method_id = {defaultId}
            """, cancellationToken);
        if (changed > 0)
        {
            // Saved with the event's receipt by the caller, so it stands or falls with the card rows.
            context.AccountAdminChanges.Add(AccountAdminChange.Record(
                accountId, AccountAdminChangeKinds.BillingPaymentMethodChanged, null,
                "The payment methods were updated from the payment provider.", now));
        }

        return new BillingEventDecision(BillingEventOutcomeKind.Applied, null, null, null, null);
    }
}
