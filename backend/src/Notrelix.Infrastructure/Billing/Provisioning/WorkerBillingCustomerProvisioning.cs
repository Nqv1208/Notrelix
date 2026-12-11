using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Provisioning;

/// <summary>
/// Runs <see cref="BillingCustomerProvisioner"/> under the background login, in one transaction with the RLS session applied.
/// A concurrent creation for the same account is retried once in a fresh transaction, where the winner's reference is read back.
/// </summary>
internal sealed class WorkerBillingCustomerProvisioning(
    IServiceScopeFactory scopes,
    ILogger<WorkerBillingCustomerProvisioning> logger) : IBillingCustomerProvisioning
{
    private static readonly SystemOperationReason Reason =
        new("Billing", "Create the payment provider customer for an account, once, and store its reference");

    public async Task<BillingCustomerRef> EnsureAsync(Guid accountId, CancellationToken cancellationToken)
    {
        try
        {
            return await RunOnceAsync(accountId, cancellationToken);
        }
        catch (ConflictException)
        {
            return await RunOnceAsync(accountId, cancellationToken);
        }
    }

    private async Task<BillingCustomerRef> RunOnceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateWorkerAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        using var system = new SystemContextScope(
            services.GetRequiredService<ICurrentTenantContext>(), logger, "billing-customer-provisioning", Reason);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await services.GetRequiredService<IRlsSessionContext>().ApplyAsync(cancellationToken);
        var reference = await services.GetRequiredService<BillingCustomerProvisioner>().EnsureAsync(accountId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return reference;
    }
}
