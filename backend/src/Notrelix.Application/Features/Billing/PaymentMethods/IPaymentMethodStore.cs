namespace Notrelix.Application.Features.Billing.PaymentMethods;

/// <summary>One payment method of the account as the store reports it (never removed ones).</summary>
public sealed record StoredPaymentMethod(
    Guid Id, string Brand, string Last4, int ExpiryMonth, int ExpiryYear, bool IsDefault, DateTimeOffset? DeclinedAt, long Version);

public sealed record RecordedPaymentMethod(Guid Id, bool Created, bool IsDefault);

public enum PaymentMethodDefaultOutcome { Set, AlreadyDefault, NotFound, Conflict }

public sealed record PaymentMethodDefaultResult(PaymentMethodDefaultOutcome Outcome, string? ProviderMethodId);

public enum PaymentMethodRemoveOutcome { Removed, AlreadyRemoved, NotFound, LastPaid }

/// <summary>
/// <see cref="ProviderMethodId"/> is the reference to detach at the provider; <see cref="NewDefaultProviderMethodId"/> is the
/// reference of the method that took over as default, when the removed one was the default and another remained.
/// </summary>
public sealed record PaymentMethodRemoveResult(
    PaymentMethodRemoveOutcome Outcome, string? ProviderMethodId, string? NewDefaultProviderMethodId);

/// <summary>
/// Reads and writes the account's payment methods through the owner-defined functions of migration 050, on the application
/// connection and in the request's scope. The application login has no write on the table.
/// </summary>
public interface IPaymentMethodStore
{
    Task<IReadOnlyList<StoredPaymentMethod>> ListAsync(Guid accountId, Guid workspaceId, CancellationToken cancellationToken);

    Task<RecordedPaymentMethod> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, ProviderCard card, DateTimeOffset at, CancellationToken cancellationToken);

    Task<PaymentMethodDefaultResult> SetDefaultAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid methodId, long? expectedVersion, DateTimeOffset at,
        CancellationToken cancellationToken);

    Task<PaymentMethodRemoveResult> RemoveAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid methodId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>The provider's id of the account subscription it still charges, or null when the provider bills nothing.</summary>
    Task<string?> FindChargedSubscriptionAsync(Guid accountId, CancellationToken cancellationToken);
}
