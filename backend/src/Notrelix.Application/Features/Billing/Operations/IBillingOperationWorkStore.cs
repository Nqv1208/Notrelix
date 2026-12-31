using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.Operations;


namespace Notrelix.Application.Features.Billing.Operations;

/// <summary>
/// An operation taken for one provider attempt, with the provider's id of the invoice or subscription it is about, if any. A checkout
/// carries the number of members the account pays for now.
/// </summary>
public sealed record ClaimedBillingOperation(
    Guid Id, Guid AccountId, Guid WorkspaceId, BillingOperationKind Kind, string? PlanFamily, int Attempt, string? ProviderInvoiceId = null,
    string? ProviderSubscriptionId = null, int MemberSeats = 1, string? ProviderScheduleId = null);

/// <summary>
/// The worker side of billing operations. Each call is its own short unit of work: no call holds a database transaction across the
/// provider call that the runner makes between <see cref="ClaimAsync"/> and a settle call.
/// </summary>
public interface IBillingOperationWorkStore
{
    /// <summary>Ids of pending operations that no pass holds now, oldest first.</summary>
    Task<IReadOnlyList<Guid>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    /// <summary>Takes one operation for an attempt, or null when it is settled, leased elsewhere, or just given up as Unknown.</summary>
    Task<ClaimedBillingOperation?> ClaimAsync(Guid operationId, CancellationToken cancellationToken);

    /// <summary>The stored provider customer reference of the account, or null.</summary>
    Task<string?> FindCustomerAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Stores the reference once. A reference stored first by a concurrent pass is returned instead.</summary>
    Task<string> StoreCustomerOnceAsync(Guid accountId, string providerCustomerId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Settles the operation. The link is null only for a payment attempt or a subscription change the provider took with nothing left to open.</summary>
    Task SucceedAsync(Guid operationId, string? url, CancellationToken cancellationToken);

    /// <summary>Settles a plan downgrade and records on the subscription the change the provider confirmed, in one transaction.</summary>
    Task SucceedDowngradeAsync(Guid operationId, ProviderScheduledChange change, CancellationToken cancellationToken);

    /// <summary>
    /// Settles a request after which the provider holds no plan change any more (the downgrade was cancelled, or the subscription
    /// was set to end) and forgets the scheduled change in the same transaction.
    /// </summary>
    Task SucceedScheduleReleasedAsync(Guid operationId, CancellationToken cancellationToken);

    Task FailAsync(Guid operationId, string errorCode, CancellationToken cancellationToken);

    /// <summary>The provider did not settle the attempt. The operation waits, then is tried again with the same key, or becomes Unknown after the last attempt.</summary>
    Task RetryLaterAsync(Guid operationId, string errorCode, CancellationToken cancellationToken);
}
