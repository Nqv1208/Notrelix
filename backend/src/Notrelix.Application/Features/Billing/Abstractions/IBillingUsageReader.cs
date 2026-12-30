namespace Notrelix.Application.Features.Billing.Abstractions;

/// <summary>Account-wide usage counts that Billing meters.</summary>
public sealed record BillingAccountUsage(int MemberSeats, int GuestSeats, long StorageBytes);

/// <summary>
/// Read-only account-wide usage facts that Billing meters but other contexts own.
/// Counts always sum across every workspace of the account (account-scoped
/// entitlements, account-wide usage) and are only returned to a caller who holds the
/// named workspace, or the account when no workspace is named. A caller without that access gets an
/// exception and never a zero, which would read as "nothing is used". Implemented by Infrastructure.
/// </summary>
public interface IBillingUsageReader
{
    /// <summary>
    /// Distinct active non-guest members, distinct active guests and stored attachment bytes
    /// (not yet purged) across the account's workspaces. A person counts by the seat they really take: a Guest whose
    /// custom role is based on Member or Admin takes a member seat.
    /// </summary>
    Task<BillingAccountUsage> GetAccountUsageAsync(
        Guid accountId, Guid? workspaceId, CancellationToken cancellationToken);

    /// <summary>True when the user already holds the kind of seat in any workspace of the account.</summary>
    Task<bool> HasSeatAsync(
        Guid accountId, Guid? workspaceId, Guid userId, bool guest, CancellationToken cancellationToken);

    /// <summary>
    /// Serialises seat admission for the account until the request transaction ends, so two people
    /// accepted at once cannot both take the last seat. Must run inside the request transaction.
    /// </summary>
    Task LockSeatAdmissionAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// The bytes of every file the account stores, across its workspaces: attachments of items, pages and chat messages. A
    /// deleted file counts until it is erased for good. Same access rule and same failure as <see cref="GetAccountUsageAsync"/>.
    /// </summary>
    Task<long> GetStorageBytesAsync(Guid accountId, Guid? workspaceId, CancellationToken cancellationToken);

    /// <summary>
    /// Serialises storage admission for the account until the request transaction ends, so two uploads cannot both take the
    /// last free bytes. Must run inside the request transaction, after the bytes were stored.
    /// </summary>
    Task LockStorageAdmissionAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>How many non-deleted workspaces the account holds, archived ones included.</summary>
    Task<int> CountWorkspacesAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>How many live (not deleted, not revoked) integration connections the workspace holds, every provider.</summary>
    Task<int> CountConnectionsAsync(Guid workspaceId, CancellationToken cancellationToken);

    /// <summary>
    /// What the account holds of a metered capability (automation rules): the ledger of every workspace that is not deleted.
    /// Same access rule and same failure as <see cref="GetAccountUsageAsync"/>.
    /// </summary>
    Task<decimal> GetCapacityUsedAsync(
        Guid accountId, Guid? workspaceId, string capabilityCode, CancellationToken cancellationToken);

    /// <summary>
    /// Serialises the taking of metered capacity for the account until the request transaction ends, so two workspaces
    /// cannot both take the last slot. Must run inside the request transaction.
    /// </summary>
    Task LockCapacityAdmissionAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>True when the user is an active Owner of the account.</summary>
    Task<bool> IsAccountOwnerAsync(Guid accountId, Guid userId, CancellationToken cancellationToken);
}
