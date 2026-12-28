namespace Notrelix.Application.Features.Billing.Public.Storage;

/// <summary>
/// Producer-owned storage decision: may an account store this many more bytes? Every path that adds a stored file asks it.
/// Callers never see plans, limits or how much is used. It decides on new bytes only: reading, renaming and deleting a file
/// never ask, so an account over its limit keeps everything it has. Billing that cannot answer throws
/// <see cref="BillingUnavailableException"/>.
/// </summary>
public interface IBillingStorageGate
{
    /// <summary>
    /// An early answer, before any byte is stored, that takes no lock. Two uploads can both pass it, so
    /// <see cref="ReserveAsync"/> still decides.
    /// </summary>
    Task<BillingDecision> PreviewAsync(Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken);

    /// <summary>
    /// The answer that counts. It must run inside the request transaction, right before the file's row is added and after the
    /// bytes were stored: storage admission of one account is serialised until that transaction ends, so two uploads cannot
    /// share the last free bytes, and a long upload never holds the account's lock.
    /// </summary>
    Task<BillingDecision> ReserveAsync(Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken);
}
