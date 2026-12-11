namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>
/// The payment provider, behind a port. The application decides what must exist; the adapter makes the provider call.
/// Every create call carries an idempotency key derived from the operation, so a retry cannot create a second object.
/// Only what the current lane needs is here: later lanes add checkout, portal and subscription reads.
/// </summary>
public interface IBillingProvider
{
    Task<BillingProviderResult<ProviderCustomer>> CreateCustomerAsync(
        CreateProviderCustomer request, CancellationToken cancellationToken);
}

/// <summary>The provider's customer, identified by the provider's own id (never the account id).</summary>
public sealed record ProviderCustomer(string Id);

/// <summary>
/// A customer to create for one account. The key is stable for the account, so a retry of the same operation reaches the
/// same provider object. The account id travels as provider metadata; no personal data is sent.
/// </summary>
public sealed record CreateProviderCustomer(string IdempotencyKey, Guid AccountId);

/// <summary>
/// The outcome of one provider call. <see cref="Retryable"/> is true only when the provider did not settle the request
/// (a conflict with a call still in flight, a timeout, a server error): the caller may retry with the same key.
/// </summary>
public sealed record BillingProviderResult<T>(T? Value, string? ErrorCode, bool Retryable)
{
    public bool Succeeded => ErrorCode is null;

    public static BillingProviderResult<T> Success(T value) => new(value, null, false);

    public static BillingProviderResult<T> Failure(string code, bool retryable) => new(default, code, retryable);
}

public static class BillingProviderErrors
{
    /// <summary>The provider is not configured (no secret key). Every call fails closed with this code.</summary>
    public const string NotConfigured = "billing.provider.not-configured";

    public const string Unavailable = "billing.provider.unavailable";
    public const string Busy = "billing.provider.busy";
    public const string Rejected = "billing.provider.rejected";
    public const string Malformed = "billing.provider.malformed";
}
