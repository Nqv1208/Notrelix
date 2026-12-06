namespace Notrelix.Application.Common.Data.Rls;

/// <summary>
/// Applies Row-Level Security session context for tenant isolation.
/// Infrastructure owns the database-specific implementation.
/// </summary>
public interface IRlsSessionContext
{
    /// <summary>Applies the full tenant context (user, account, workspace) of the current request.</summary>
    Task ApplyAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Applies the <c>user</c> scope: the authenticated user and nothing else. Used by Global requests, the
    /// resource locator and bootstrap lookups, which run before (or without) an account or workspace.
    /// Requires an open transaction; the scope ends with it. A no-op when session context is disabled.
    /// </summary>
    Task ApplyUserScopeAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Enters a <c>token</c> scope bound to the account and workspace the database derives from the
    /// presented token digest. Returns the derived binding, or <c>null</c> when no token matches (no scope is
    /// entered then). Requires an open transaction. The entry is logged and counted with its reason; the
    /// token value is never logged.
    /// </summary>
    Task<TokenScopeBinding?> EnterTokenScopeAsync(TokenScopeRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Whether this host sets database session context at all. Bounded scopes are entered only when it is
    /// true; when it is false (an unconstrained connection, in-memory hosts) callers keep their unscoped
    /// lookups.
    /// </summary>
    bool IsSessionContextEnabled { get; }

    /// <summary>The bounded scope this request last entered through this context, or <see cref="RlsBoundedScope.None"/>.</summary>
    RlsBoundedScope ActiveBoundedScope { get; }

    /// <summary>
    /// Binds the person an invitation is accepted by, inside the token scope already entered for that
    /// invitation. Returns false (nothing is bound) when the invitation is not pending and unexpired or its
    /// address is not the person's. Requires an open transaction.
    /// </summary>
    Task<bool> EnterInviteeScopeAsync(Guid userId, SystemOperationReason reason, CancellationToken cancellationToken);

    /// <summary>
    /// Enters the registration scope for one brand-new user (no user with this id exists). Inside a token
    /// scope for a pending invitation the registration also carries the invitation binding. Returns false
    /// when the scope cannot be entered. Requires an open transaction.
    /// </summary>
    Task<bool> EnterRegistrationScopeAsync(Guid userId, SystemOperationReason reason, CancellationToken cancellationToken);

    /// <summary>
    /// Enters the credential scope for the one existing user the database derives from the presented
    /// credential (a normalized address, a refresh token digest, an email-verification digest). Returns the
    /// derived user id, or <c>null</c> when nothing matches (no scope is entered then). Requires an open
    /// transaction. The credential is never logged.
    /// </summary>
    Task<Guid?> EnterCredentialScopeAsync(CredentialScopeRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Enters the form-submit scope: the principal of ONE public form, derived by the database from the form's
    /// public key. Returns the form it is bound to, or <c>null</c> (no scope entered) when no form is open to
    /// the public under the key (private, closed, deleted, board or workspace archived, public links off).
    /// Requires an open transaction. The key is never logged.
    /// </summary>
    Task<FormSubmitBinding?> EnterFormSubmitScopeAsync(string publicKey, SystemOperationReason reason, CancellationToken cancellationToken);

    /// <summary>
    /// The options (id and label) the bound form's mapped choice questions accept, inside the form-submit scope.
    /// The scope has no read of the board or its fields; this is the one thing it may learn about them.
    /// </summary>
    Task<IReadOnlyList<FormSubmitFieldOption>> ReadFormSubmitFieldOptionsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Enters the public-page scope: the principal of ONE page, derived by the database from the digest of a
    /// public page link. Returns the page it is bound to, or <c>null</c> (no scope entered) when no link is open
    /// to the public under the digest (wrong, revoked, expired, public links off, page trashed). It reads that
    /// page and its blocks and nothing else. Requires an open transaction. The digest is never logged.
    /// </summary>
    Task<PublicPageBinding?> EnterPublicPageScopeAsync(string tokenHash, SystemOperationReason reason, CancellationToken cancellationToken);
}

/// <summary>The one page (and its tenant) a public-page scope was bound to by the database.</summary>
public sealed record PublicPageBinding(Guid PageId, Guid AccountId, Guid WorkspaceId);

/// <summary>The one form (and its tenant and board) a form-submit scope was bound to by the database.</summary>
public sealed record FormSubmitBinding(Guid FormId, Guid AccountId, Guid WorkspaceId, Guid BoardId);

/// <summary>What a presented credential identifies the user by.</summary>
public enum CredentialScopeKind
{
    NormalizedEmail,
    RefreshToken,
    EmailVerificationToken,
    OAuthIdentity,
    /// <summary>A company sign-in identity: the credential is the Account id and the provider subject joined by U+001F.</summary>
    SsoIdentity,
}

/// <summary>
/// A credential presented for the credential scope. <paramref name="Credential"/> is a normalized address or a
/// digest, never a raw secret.
/// </summary>
public sealed record CredentialScopeRequest(
    CredentialScopeKind Kind,
    string Credential,
    int HashVersion,
    SystemOperationReason Reason);

/// <summary>The bounded database scopes a request can enter; each ends with its transaction.</summary>
public enum RlsBoundedScope
{
    None,
    User,
    Token,
    Invitee,
    Registration,
    Credential,
}

/// <summary>What a presented one-time token is for; selects the table the database looks the digest up in.</summary>
public enum TokenScopePurpose
{
    WorkspaceInvitation,

    /// <summary>A workspace API token presented as a bearer credential; the scope is bound to that token's account and workspace.</summary>
    ApiToken,
}

/// <summary>A token digest presented for a bounded scope. <paramref name="TokenHash"/> is the digest, never the raw token.</summary>
public sealed record TokenScopeRequest(
    TokenScopePurpose Purpose,
    string TokenHash,
    int HashVersion,
    SystemOperationReason Reason);

/// <summary>The account and workspace a token scope was bound to by the database.</summary>
public sealed record TokenScopeBinding(Guid AccountId, Guid WorkspaceId);

/// <summary>One option of a board field that a question of the bound form fills.</summary>
public sealed record FormSubmitFieldOption(Guid FieldId, Guid OptionId, string Name);
