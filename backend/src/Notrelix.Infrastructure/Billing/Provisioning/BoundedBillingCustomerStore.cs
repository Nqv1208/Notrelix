using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Provisioning;

/// <summary>
/// Reads and stores the provider customer reference through the owner-defined <c>ops.find_billing_customer</c> and
/// <c>ops.store_billing_customer</c> functions (migration 040), on the application connection. No system scope and no
/// transaction: each function is one statement that is atomic on its own.
/// </summary>
internal sealed class BoundedBillingCustomerStore(ApplicationDbContext context) : IBillingCustomerStore
{
    private sealed record LookupRow(bool AccountExists, string? ProviderCustomerId);

    private sealed record StoredRow(string ProviderCustomerId, bool Created);

    public async Task<BillingCustomerLookup> FindAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var row = await context.Database
            .SqlQuery<LookupRow>($"""
                SELECT account_exists, provider_customer_id
                  FROM ops.find_billing_customer({accountId})
                """)
            .SingleAsync(cancellationToken);
        return new BillingCustomerLookup(row.AccountExists, row.ProviderCustomerId);
    }

    public async Task<StoredBillingCustomer> StoreOnceAsync(
        Guid accountId, string providerCustomerId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        try
        {
            var row = await context.Database
                .SqlQuery<StoredRow>($"""
                    SELECT provider_customer_id, created
                      FROM ops.store_billing_customer({accountId}, {providerCustomerId}, {at})
                    """)
                .SingleAsync(cancellationToken);
            return new StoredBillingCustomer(row.ProviderCustomerId, row.Created);
        }
        catch (PostgresException ex) when (ex.SqlState == "P0002")
        {
            throw new NotFoundException("Account", accountId);
        }
    }
}
