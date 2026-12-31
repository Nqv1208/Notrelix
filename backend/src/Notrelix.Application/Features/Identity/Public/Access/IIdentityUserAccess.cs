namespace Notrelix.Application.Features.Identity.Public.Access;

/// <summary>Where the notice to another person goes, as the caller may already see it; the caller cannot read their identity row.</summary>
public sealed record SecurityNoticeRecipient(string Email, string Name);

/// <summary>How a person's access ends at the Identity level.</summary>
public enum UserAccessEnd
{
    Deactivated,
    Suspended
}

/// <summary>
/// Producer-owned public surface for ending a person's access everywhere. Who may disable whom (an account
/// administrator, SCIM deprovisioning) is an Accounts decision: the caller decides, then calls this in the
/// same transaction, under a scope that may write the person's rows.
/// </summary>
public interface IIdentityUserAccess
{
    /// <summary>
    /// Moves the person to the status, then revokes every session (so no refresh succeeds), every API token in
    /// every workspace, and every access token and realtime connection already issued (a revoked-before
    /// watermark). Disabling a person who is already disabled changes nothing but still finishes any
    /// revocation left over, so a retry is safe. Returns false when no such person exists.
    /// </summary>
    Task<bool> EndAccessAsync(
        Guid userId,
        Guid endedBy,
        UserAccessEnd kind,
        string? reason,
        CancellationToken cancellationToken);

    /// <summary>
    /// Rejects every access token and realtime connection already issued to the person. The caller has revoked the sessions.
    /// </summary>
    Task CutIssuedTokensAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>A password hash no password matches, for a person who is created without one.</summary>
    string UnusablePasswordHash();

    /// <summary>
    /// Removes every second factor and recovery code of the person, ends every session (so a remembered device
    /// cannot refresh), cuts off issued access tokens, records the activity and operator audit lines and mails
    /// the person. The workspace Owner path has spent the step-up proof; who may reset whom is decided again by
    /// the database, from the caller of the request. Returns false when the database refuses.
    /// </summary>
    Task<bool> ResetMfaAsync(Guid workspaceId, Guid userId, SecurityNoticeRecipient recipient, CancellationToken cancellationToken);
}
