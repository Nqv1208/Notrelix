using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Webhooks;

/// <summary>
/// Stores a verified delivery under the background login, the only login that may write billing receipts (migration 021 revokes
/// tenant writes; the worker policy admits them). One transaction per delivery: a stored receipt commits, a duplicate rolls back.
/// </summary>
internal sealed class WorkerBillingWebhookReceiptStore(
    IServiceScopeFactory scopes,
    ILogger<WorkerBillingWebhookReceiptStore> logger) : IBillingWebhookReceiptStore
{
    private static readonly SystemOperationReason Reason =
        new("Billing", "Record a verified payment provider delivery as a receipt, once");

    public async Task<BillingReceiptOutcome> StoreAsync(VerifiedBillingEvent verifiedEvent, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateWorkerAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        using var system = new SystemContextScope(
            services.GetRequiredService<ICurrentTenantContext>(), logger, "billing-webhook-receipt", Reason);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await services.GetRequiredService<IRlsSessionContext>().ApplyAsync(cancellationToken);
        var outcome = await services.GetRequiredService<BillingWebhookReceiptRecorder>().RecordAsync(verifiedEvent, cancellationToken);

        if (outcome == BillingReceiptOutcome.Stored) await transaction.CommitAsync(cancellationToken);
        else await transaction.RollbackAsync(cancellationToken);
        return outcome;
    }
}
