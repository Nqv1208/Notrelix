namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>
/// Makes sure an account has its provider customer. Run by the system, never by a tenant request. Calling it again for an
/// account that already has one returns the stored reference and makes no provider call.
/// </summary>
public interface IBillingCustomerProvisioning
{
    Task<BillingCustomerRef> EnsureAsync(Guid accountId, CancellationToken cancellationToken);
}

/// <summary>The stored link from an account to its provider customer.</summary>
public sealed record BillingCustomerRef(Guid AccountId, string ProviderCustomerId);
