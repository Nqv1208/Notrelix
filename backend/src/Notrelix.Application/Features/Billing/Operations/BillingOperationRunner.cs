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
    IDateTimeProvider clock,
    ILogger<BillingOperationRunner> logger)
{
    public const string OperationKeyPrefix = "notrelix-billing-operation-";

    public const string NoCustomerCode = "billing.operation.no-customer";

    public async Task<BillingOperationRunSummary> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var ids = await store.ListDueAsync(clock.UtcNow, batchSize, cancellationToken);
        int succeeded = 0, failed = 0, retrying = 0, skipped = 0;

        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                switch (await ProcessAsync(id, cancellationToken))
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

        var returnPath = $"/workspaces/{claim.WorkspaceId:D}/billing";
        var key = OperationKeyPrefix + id.ToString("D");
        var session = claim.Kind == BillingOperationKind.Checkout
            ? await provider.CreateCheckoutSessionAsync(
                new CreateProviderCheckout(key, claim.AccountId, customerId, claim.PlanFamily!, returnPath), cancellationToken)
            : await provider.CreatePortalSessionAsync(new CreateProviderPortal(key, customerId, returnPath), cancellationToken);

        if (!session.Succeeded) return await SettleFailureAsync(id, session.ErrorCode!, session.Retryable, cancellationToken);

        await store.SucceedAsync(id, session.Value!.Url, cancellationToken);
        return Step.Succeeded;
    }

    private async Task<Step> SettleFailureAsync(Guid id, string code, bool retryable, CancellationToken cancellationToken)
    {
        if (retryable)
        {
            await store.RetryLaterAsync(id, code, cancellationToken);
            return Step.Retrying;
        }

        await store.FailAsync(id, code, cancellationToken);
        return Step.Failed;
    }
}
