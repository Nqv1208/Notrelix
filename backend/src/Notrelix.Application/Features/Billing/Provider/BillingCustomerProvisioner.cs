using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Customers;

namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>
/// Creates the provider customer for an account once. The provider call is keyed by the account, so a retry after a crash
/// reaches the same customer. The stored reference is the only thing kept: no card or bank data ever passes through here.
/// A concurrent winner of the unique account index is reported as a conflict; the caller retries and reads the winner back.
/// </summary>
public sealed class BillingCustomerProvisioner(
    IBillingDbContext billing,
    IBillingAccountGateway accounts,
    IBillingProvider provider,
    IDateTimeProvider clock) : IBillingCustomerProvisioning
{
    public const string IdempotencyKeyPrefix = "notrelix-billing-customer-";

    public async Task<BillingCustomerRef> EnsureAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("An account id is required.", nameof(accountId));

        var stored = await FindStoredAsync(accountId, cancellationToken);
        if (stored is not null) return stored;

        if (!await accounts.AccountExistsAsync(accountId, cancellationToken)) throw new NotFoundException("Account", accountId);

        var created = await provider.CreateCustomerAsync(
            new CreateProviderCustomer(IdempotencyKeyPrefix + accountId.ToString("D"), accountId), cancellationToken);
        if (!created.Succeeded) throw new BillingProviderException(created.ErrorCode!, created.Retryable);

        var now = clock.UtcNow;
        billing.BillingCustomers.Add(BillingCustomer.Create(accountId, created.Value!.Id, null, now));
        accounts.RecordBillingCustomerCreated(accountId, now);

        try
        {
            await billing.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // A concurrent call stored the customer first. The same idempotency key made it the same provider object; the
            // caller retries in a new unit of work, where the stored reference is read back.
            throw new ConflictException("The payment customer for this account was created by a concurrent request.");
        }

        return new BillingCustomerRef(accountId, created.Value.Id);
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        (ex.InnerException?.Message ?? ex.Message).Contains("23505", StringComparison.Ordinal)
        || (ex.InnerException?.Message ?? ex.Message).Contains("duplicate key", StringComparison.OrdinalIgnoreCase);

    private async Task<BillingCustomerRef?> FindStoredAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var row = await billing.BillingCustomers.AsNoTracking()
            .Where(c => c.AccountId == accountId)
            .Select(c => new { c.AccountId, c.ProviderCustomerId })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : new BillingCustomerRef(row.AccountId, row.ProviderCustomerId);
    }
}
