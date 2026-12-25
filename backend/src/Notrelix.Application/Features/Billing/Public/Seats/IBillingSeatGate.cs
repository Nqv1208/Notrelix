namespace Notrelix.Application.Features.Billing.Public.Seats;

/// <summary>
/// Producer-owned seat decision. Every path that makes a person an active member or guest of a workspace, or moves them
/// between the two, asks it before it writes. Callers never see plans or limits. A person who already holds the same kind of
/// seat anywhere in the account needs no new seat. An account whose payment is overdue past its grace takes nobody new.
/// </summary>
public interface IBillingSeatGate
{
    /// <summary>
    /// Must run inside the request transaction: seat admission of one account is serialised until that transaction ends, so
    /// two people cannot both take the last seat. Billing that cannot answer throws <see cref="BillingUnavailableException"/>.
    /// </summary>
    /// <param name="workspaceId">The workspace the person joins; null while a workspace is being created.</param>
    Task<BillingDecision> AdmitAsync(
        Guid accountId,
        Guid? workspaceId,
        Guid userId,
        bool asGuest,
        CancellationToken cancellationToken);
}
