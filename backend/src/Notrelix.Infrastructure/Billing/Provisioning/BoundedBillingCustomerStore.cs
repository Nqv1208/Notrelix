using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Provisioning;

/// <summary>
/// Reads and stores the provider customer reference through the owner-defined <c>ops.find_billing_customer</c> and
/// <c>ops.store_billing_customer</c> functions (migration 040), on the application connection. Each call runs in its
/// own short transaction with the request's session context applied first, so the functions see the scope of the
/// account being provisioned and refuse any other. No system scope is used.
/// </summary>
internal sealed class BoundedBillingCustomerStore(ApplicationDbContext context, IRlsSessionContext rls) : IBillingCustomerStore
{
    private sealed record LookupRow(bool AccountExists, string? ProviderCustomerId);

    private sealed record StoredRow(string ProviderCustomerId, bool Created);

    public Task<BillingCustomerLookup> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        InRequestScopeAsync(async ct =>
        {
            var row = await context.Database
                .SqlQuery<LookupRow>($"""
                    SELECT account_exists, provider_customer_id
                      FROM ops.find_billing_customer({accountId})
                    """)
                .SingleAsync(ct);
            return new BillingCustomerLookup(row.AccountExists, row.ProviderCustomerId);
        }, cancellationToken);

    public async Task<StoredBillingCustomer> StoreOnceAsync(
        Guid accountId, string providerCustomerId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        try
        {
            var row = await InRequestScopeAsync(async ct =>
            {
                return await context.Database
                    .SqlQuery<StoredRow>($"""
                        SELECT provider_customer_id, created
                          FROM ops.store_billing_customer({accountId}, {providerCustomerId}, {at})
                        """)
                    .SingleAsync(ct);
            }, cancellationToken);
            return new StoredBillingCustomer(row.ProviderCustomerId, row.Created);
        }
        catch (PostgresException ex) when (ex.SqlState == "P0002")
        {
            throw new NotFoundException("Account", accountId);
        }
    }

    private async Task<T> InRequestScopeAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            await rls.ApplyAsync(cancellationToken);
            return await call(cancellationToken);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var result = await call(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
