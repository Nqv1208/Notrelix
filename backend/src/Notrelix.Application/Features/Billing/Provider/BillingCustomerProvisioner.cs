using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>
/// Creates the provider customer for an account once. The stored reference is read first; only when none exists is the
/// provider called, outside any database transaction, with a key derived from the account, so a retry after a crash reaches
/// the same customer. The reference is then stored once: a concurrent creation that stored first wins, and its reference is
/// the one returned. Only the reference is kept: no card or bank data ever passes through here.
/// </summary>
public sealed class BillingCustomerProvisioner(
    IBillingCustomerStore store,
    IBillingProvider provider,
    IDateTimeProvider clock) : IBillingCustomerProvisioning
{
    public const string IdempotencyKeyPrefix = "notrelix-billing-customer-";

    public async Task<BillingCustomerRef> EnsureAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("An account id is required.", nameof(accountId));

        var lookup = await store.FindAsync(accountId, cancellationToken);
        if (!lookup.AccountExists) throw new NotFoundException("Account", accountId);
        if (lookup.ProviderCustomerId is { } stored) return new BillingCustomerRef(accountId, stored);

        var created = await provider.CreateCustomerAsync(
            new CreateProviderCustomer(IdempotencyKeyPrefix + accountId.ToString("D"), accountId), cancellationToken);
        if (!created.Succeeded) throw new BillingProviderException(created.ErrorCode!, created.Retryable);

        var winner = await store.StoreOnceAsync(accountId, created.Value!.Id, clock.UtcNow, cancellationToken);
        return new BillingCustomerRef(accountId, winner.ProviderCustomerId);
    }
}
