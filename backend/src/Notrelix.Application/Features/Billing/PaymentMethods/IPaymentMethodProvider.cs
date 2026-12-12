using Notrelix.Application.Features.Billing.Provider;

namespace Notrelix.Application.Features.Billing.PaymentMethods;

/// <summary>
/// The payment provider's calls for payment methods, behind a port of their own next to <see cref="IBillingProvider"/> (same
/// credentials, same result type, same failure codes). Card details are entered only on the provider's hosted page: nothing
/// here ever carries a card number, an expiry typed by a person or a security code. What comes back is the provider's own
/// reference and the safe facts about the card.
/// </summary>
public interface IPaymentMethodProvider
{
    /// <summary>Creates the hosted page where a person enters a card to keep on file for the customer.</summary>
    Task<BillingProviderResult<ProviderSetupSession>> CreateSetupSessionAsync(
        CreateProviderSetupSession request, CancellationToken cancellationToken);

    /// <summary>Reads how a hosted setup ended: whom it was for and, when it succeeded, the card that was attached.</summary>
    Task<BillingProviderResult<ProviderSetupOutcome>> ReadSetupAsync(string setupSessionId, CancellationToken cancellationToken);

    /// <summary>Makes the method the customer's default for future charges.</summary>
    Task<BillingProviderResult<ProviderDone>> SetDefaultAsync(SetProviderDefaultMethod request, CancellationToken cancellationToken);

    /// <summary>Detaches the method from the customer. A method that is already gone counts as detached.</summary>
    Task<BillingProviderResult<ProviderDone>> DetachAsync(DetachProviderMethod request, CancellationToken cancellationToken);
}

/// <summary>The hosted page of the provider. The URL is short-lived and is never logged.</summary>
public sealed record ProviderSetupSession(string Url);

/// <summary>
/// A hosted setup for an existing provider customer. The return path is relative to the application: the adapter builds the
/// address from configuration, so no address ever comes from a request. The key is stable for the operation.
/// </summary>
public sealed record CreateProviderSetupSession(string IdempotencyKey, Guid AccountId, string ProviderCustomerId, string ReturnPath);

/// <summary>A card kept on file, as the provider reports it: its reference and the safe facts only.</summary>
public sealed record ProviderCard(string MethodId, string Brand, string Last4, int ExpiryMonth, int ExpiryYear);

/// <summary>How a hosted setup ended. <see cref="Card"/> is set only when it <see cref="Completed"/>.</summary>
public sealed record ProviderSetupOutcome(string? CustomerId, bool Completed, ProviderCard? Card);

public sealed record SetProviderDefaultMethod(string IdempotencyKey, string ProviderCustomerId, string MethodId);

public sealed record DetachProviderMethod(string IdempotencyKey, string MethodId);

/// <summary>A provider call that returns nothing but its success.</summary>
public sealed record ProviderDone
{
    public static readonly ProviderDone Instance = new();
}
