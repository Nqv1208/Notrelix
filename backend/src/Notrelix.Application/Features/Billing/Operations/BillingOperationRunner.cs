using Notrelix.Application.Features.Billing.InvoiceProfiles;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Operations;

public sealed record BillingOperationRunSummary(int Succeeded, int Failed, int Retrying, int Skipped)
{
    public int Total => Succeeded + Failed + Retrying + Skipped;
}

/// <summary>
/// Makes the provider call of each pending billing operation, outside any request and outside any database transaction. The
/// operation id is the provider idempotency key, so an attempt repeated after a crash reaches the same provider session. A
/// provider failure never stops the batch; an exception on one operation leaves it pending for the next pass (its lease and its
/// attempt count already bound the retries).
/// </summary>
public sealed class BillingOperationRunner(
    IBillingOperationWorkStore store,
    IBillingProvider provider,
    IBillingInvoiceProvider invoices,
    IBillingSubscriptionProvider subscriptions,
    IDateTimeProvider clock,
    InvoiceProfileSyncRunner invoiceProfiles,
    ILogger<BillingOperationRunner> logger)
{
    public const string OperationKeyPrefix = BillingOperationTrace.KeyPrefix;

    public const string NoCustomerCode = "billing.operation.no-customer";

    public const string NoInvoiceCode = "billing.operation.no-invoice";

    public const string NoSubscriptionCode = "billing.operation.no-subscription";

    /// <summary>The attempt's outcome was not known and the provider shows the invoice unpaid: nothing was charged.</summary>
    public const string NotSettledCode = "billing.operation.payment-not-confirmed";

    /// <summary>The attempts after which an invoice that still reads unpaid is taken as not charged.</summary>
    private const int AsksBeforeGivingUp = 4;

    public async Task<BillingOperationRunSummary> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var ids = await store.ListDueAsync(clock.UtcNow, batchSize, cancellationToken);
        int succeeded = 0, failed = 0, retrying = 0, skipped = 0;

        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var step = await ProcessAsync(id, cancellationToken);
                if (step != Step.Skipped) logger.LogInformation("Billing operation {OperationId}: attempt ended {Result}", id, step);
                switch (step)
                {
                    case Step.Succeeded: succeeded++; break;
                    case Step.Failed: failed++; break;
                    case Step.Retrying: retrying++; break;
                    default: skipped++; break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // The exception text is not logged: it may echo a provider payload or a link.
                logger.LogError("Billing operation {OperationId} could not be processed ({ExceptionType}); it stays pending", id, ex.GetType().Name);
                skipped++;
            }
        }

        return new BillingOperationRunSummary(succeeded, failed, retrying, skipped);
    }

    private enum Step { Skipped, Succeeded, Failed, Retrying }

    private async Task<Step> ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        var claim = await store.ClaimAsync(id, cancellationToken);
        if (claim is null) return Step.Skipped;
        logger.LogInformation("Billing operation {OperationId} ({Kind}): attempt started", id, claim.Kind);

        if (claim.Kind is BillingOperationKind.InvoicePayment or BillingOperationKind.InvoiceDocument)
            return await ProcessInvoiceAsync(claim, cancellationToken);
        if (claim.Kind is BillingOperationKind.SubscriptionCancel or BillingOperationKind.SubscriptionResume)
            return await ProcessSubscriptionAsync(claim, cancellationToken);
        if (claim.Kind is BillingOperationKind.PlanDowngrade or BillingOperationKind.PlanDowngradeCancel)
            return await ProcessDowngradeAsync(claim, cancellationToken);

        var customerId = await store.FindCustomerAsync(claim.AccountId, cancellationToken);
        if (customerId is null)
        {
            if (claim.Kind == BillingOperationKind.Portal)
            {
                await store.FailAsync(id, NoCustomerCode, cancellationToken);
                return Step.Failed;
            }

            var created = await provider.CreateCustomerAsync(
                new CreateProviderCustomer(BillingCustomerProvisioner.IdempotencyKeyPrefix + claim.AccountId.ToString("D"), claim.AccountId),
                cancellationToken);
            if (!created.Succeeded) return await SettleFailureAsync(id, created.ErrorCode!, created.Retryable, cancellationToken);

            customerId = await store.StoreCustomerOnceAsync(claim.AccountId, created.Value!.Id, clock.UtcNow, cancellationToken);
        }

        // The first invoice of a purchase carries the invoice details. A provider that refuses them does not block the purchase.
        if (claim.Kind == BillingOperationKind.Checkout
            && await invoiceProfiles.SendForAccountAsync(claim.AccountId, cancellationToken) is { Succeeded: false, Retryable: true } unsent)
            return await SettleFailureAsync(id, unsent.ErrorCode!, retryable: true, cancellationToken);

        var returnPath = $"/workspaces/{claim.WorkspaceId:D}/billing";
        var key = OperationKeyPrefix + id.ToString("D");
        var session = claim.Kind == BillingOperationKind.Checkout
            ? await provider.CreateCheckoutSessionAsync(
                new CreateProviderCheckout(
                    // The provider refuses a key it saw with other values, and the members may change between two attempts.
                    claim.MemberSeats > 1 ? $"{key}-{claim.MemberSeats}" : key,
                    claim.AccountId, customerId, claim.PlanFamily!, returnPath, claim.MemberSeats, id),
                cancellationToken)
            : await provider.CreatePortalSessionAsync(new CreateProviderPortal(key, customerId, returnPath), cancellationToken);

        if (!session.Succeeded) return await SettleFailureAsync(id, session.ErrorCode!, session.Retryable, cancellationToken);

        await store.SucceedAsync(id, session.Value!.Url, cancellationToken);
        return Step.Succeeded;
    }

    /// <summary>
    /// A payment attempt or a document link of an invoice the provider issued. The invoice is not marked paid here, whatever the
    /// provider answers: the settlement is recorded once, from the provider's own event.
    /// </summary>
    private async Task<Step> ProcessInvoiceAsync(ClaimedBillingOperation claim, CancellationToken cancellationToken)
    {
        if (claim.ProviderInvoiceId is not { } providerInvoiceId)
        {
            await store.FailAsync(claim.Id, NoInvoiceCode, cancellationToken);
            return Step.Failed;
        }

        string? url;
        if (claim.Kind == BillingOperationKind.InvoicePayment && claim.Attempt > 1)
        {
            // An earlier attempt may have reached the provider: the money action is not sent again, the provider is asked.
            return await ResolveInvoicePaymentAsync(claim, providerInvoiceId, cancellationToken);
        }

        if (claim.Kind == BillingOperationKind.InvoicePayment)
        {
            var paid = await invoices.PayInvoiceAsync(
                new PayProviderInvoice(OperationKeyPrefix + claim.Id.ToString("D"), providerInvoiceId), cancellationToken);
            if (!paid.Succeeded) return await SettleFailureAsync(claim.Id, paid.ErrorCode!, paid.Retryable, cancellationToken);
            url = paid.Value!.ActionUrl;
        }
        else
        {
            var document = await invoices.GetInvoiceDocumentAsync(providerInvoiceId, cancellationToken);
            if (!document.Succeeded) return await SettleFailureAsync(claim.Id, document.ErrorCode!, document.Retryable, cancellationToken);
            url = document.Value!.Url;
        }

        await store.SucceedAsync(claim.Id, url, cancellationToken);
        return Step.Succeeded;
    }

    private async Task<Step> ResolveInvoicePaymentAsync(
        ClaimedBillingOperation claim, string providerInvoiceId, CancellationToken cancellationToken)
    {
        var state = await invoices.GetInvoiceStateAsync(providerInvoiceId, cancellationToken);
        if (!state.Succeeded) return await SettleFailureAsync(claim.Id, state.ErrorCode!, state.Retryable, cancellationToken);

        if (state.Value!.Paid)
        {
            await store.SucceedAsync(claim.Id, null, cancellationToken);
            return Step.Succeeded;
        }

        // An open invoice may still be settling at the provider for a moment.
        return await SettleFailureAsync(
            claim.Id, NotSettledCode, retryable: state.Value.Status == "open" && claim.Attempt < AsksBeforeGivingUp, cancellationToken);
    }

    /// <summary>
    /// The end of a subscription with its period, or its withdrawal. The subscription does not change here, whatever the provider
    /// answers: its cancel flag follows the provider's own event, like a change made on the provider's billing page.
    /// </summary>
    private async Task<Step> ProcessSubscriptionAsync(ClaimedBillingOperation claim, CancellationToken cancellationToken)
    {
        if (claim.ProviderSubscriptionId is not { } providerSubscriptionId)
        {
            await store.FailAsync(claim.Id, NoSubscriptionCode, cancellationToken);
            return Step.Failed;
        }

        var changed = await subscriptions.SetCancelAtPeriodEndAsync(
            new SetProviderCancellation(
                OperationKeyPrefix + claim.Id.ToString("D"), providerSubscriptionId, claim.Kind == BillingOperationKind.SubscriptionCancel,
                claim.ProviderScheduleId),
            cancellationToken);
        if (!changed.Succeeded) return await SettleFailureAsync(claim.Id, changed.ErrorCode!, changed.Retryable, cancellationToken);

        if (claim.ProviderScheduleId is null) await store.SucceedAsync(claim.Id, null, cancellationToken);
        else await store.SucceedScheduleReleasedAsync(claim.Id, cancellationToken);
        return Step.Succeeded;
    }

    /// <summary>
    /// A move to a lower plan at the period end, or its withdrawal. The plan does not change here; the subscription records only the
    /// scheduled change the provider confirmed, and moves when the provider reports the new price.
    /// </summary>
    private async Task<Step> ProcessDowngradeAsync(ClaimedBillingOperation claim, CancellationToken cancellationToken)
    {
        if (claim.ProviderSubscriptionId is not { } providerSubscriptionId)
        {
            await store.FailAsync(claim.Id, NoSubscriptionCode, cancellationToken);
            return Step.Failed;
        }

        if (claim.Kind == BillingOperationKind.PlanDowngrade)
        {
            var scheduled = await subscriptions.SchedulePlanChangeAsync(
                new SchedulePlanChange(OperationKeyPrefix + claim.Id.ToString("D"), providerSubscriptionId, claim.PlanFamily!),
                cancellationToken);
            if (!scheduled.Succeeded) return await SettleFailureAsync(claim.Id, scheduled.ErrorCode!, scheduled.Retryable, cancellationToken);

            await store.SucceedDowngradeAsync(claim.Id, scheduled.Value!, cancellationToken);
            return Step.Succeeded;
        }

        if (claim.ProviderScheduleId is { } scheduleId)
        {
            var released = await subscriptions.ReleaseScheduleAsync(scheduleId, cancellationToken);
            if (!released.Succeeded) return await SettleFailureAsync(claim.Id, released.ErrorCode!, released.Retryable, cancellationToken);
        }

        await store.SucceedScheduleReleasedAsync(claim.Id, cancellationToken);
        return Step.Succeeded;
    }

    private async Task<Step> SettleFailureAsync(Guid id, string code, bool retryable, CancellationToken cancellationToken)
    {
        logger.LogWarning("Billing operation {OperationId}: the provider call failed with {ErrorCode}, retryable {Retryable}", id, code, retryable);
        if (retryable)
        {
            await store.RetryLaterAsync(id, code, cancellationToken);
            return Step.Retrying;
        }

        await store.FailAsync(id, code, cancellationToken);
        return Step.Failed;
    }
}
