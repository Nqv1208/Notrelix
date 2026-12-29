namespace Notrelix.Application.Features.Billing.Abstractions;

/// <summary>What the store reports about an account: whether it exists, and its stored provider customer reference, if any.</summary>
public sealed record BillingCustomerLookup(bool AccountExists, string? ProviderCustomerId);

/// <summary>The stored provider customer reference of an account, and whether this call created it.</summary>
public sealed record StoredBillingCustomer(string ProviderCustomerId, bool Created);

/// <summary>
/// Reads and stores the provider customer reference of an account through the owner-defined database functions of
/// migration 040. Each call is one statement on the application connection; no caller holds a transaction across the
/// provider call that precedes <see cref="StoreOnceAsync"/>.
/// </summary>
public interface IBillingCustomerStore
{
    Task<BillingCustomerLookup> FindAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Stores the reference once. A reference already stored is returned instead, with <c>Created</c> false.</summary>
    Task<StoredBillingCustomer> StoreOnceAsync(
        Guid accountId, string providerCustomerId, DateTimeOffset at, CancellationToken cancellationToken);
}
