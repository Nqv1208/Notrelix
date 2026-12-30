namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>
/// The payment provider, behind a port. The application decides what must exist; the adapter makes the provider call.
/// Every create call carries an idempotency key derived from the operation, so a retry cannot create a second object.
/// A hosted checkout and a hosted portal session are created here too; payment details are only ever entered on the provider's
/// pages, never in this application. Subscription reads come with the reconciliation lane.
/// </summary>
public interface IBillingProvider
{
    Task<BillingProviderResult<ProviderCustomer>> CreateCustomerAsync(
        CreateProviderCustomer request, CancellationToken cancellationToken);

    Task<BillingProviderResult<ProviderHostedSession>> CreateCheckoutSessionAsync(
        CreateProviderCheckout request, CancellationToken cancellationToken);

    Task<BillingProviderResult<ProviderHostedSession>> CreatePortalSessionAsync(
        CreateProviderPortal request, CancellationToken cancellationToken);
}

/// <summary>A hosted page of the provider. The URL is short-lived and is never logged.</summary>
public sealed record ProviderHostedSession(string Url);

/// <summary>
/// A checkout of one plan family for an existing provider customer. The key is stable for the operation, so a retry reaches the
/// same provider session. The return path is relative to the application; the adapter builds the address from configuration, so
/// no address ever comes from a request. The quantity is the number of members the account pays for.
/// </summary>
public sealed record CreateProviderCheckout(
    string IdempotencyKey, Guid AccountId, string ProviderCustomerId, string PlanFamily, string ReturnPath, int Quantity = 1,
    Guid OperationId = default);

/// <summary>A portal session for an existing provider customer, returning to the given application path.</summary>
public sealed record CreateProviderPortal(string IdempotencyKey, string ProviderCustomerId, string ReturnPath);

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

    /// <summary>The bank or card refused the payment. Another method, or another day, may work.</summary>
    public const string Declined = "billing.provider.declined";

    /// <summary>The provider answered, but the subscription did not change as asked. Its own billing page may still change it.</summary>
    public const string NotApplied = "billing.provider.not-applied";

    /// <summary>The plan family has no price at the provider, so it cannot be bought there.</summary>
    public const string PlanNotMapped = "billing.provider.plan-not-mapped";
}
