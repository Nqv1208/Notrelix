using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Abstractions;

/// <summary>Which providers have a client id and secret in configuration (`Integrations:{Provider}:ClientId`/`ClientSecret`).</summary>
public interface IIntegrationProviderSettings
{
    bool IsConfigured(IntegrationProvider provider);
}

/// <summary>
/// What the provider returned for a redeemed code or a refresh. The account is who granted it: an id for identity and a name the member
/// recognizes (null when the provider says neither, and always null for a refresh). `ExpiresInSeconds` is the access token's lifetime
/// as the provider stated it; null when it did not say.
/// </summary>
public sealed record IntegrationOAuthTokens(
    string AccessToken, string? RefreshToken, string? ProviderAccountId, IReadOnlyList<string> Scopes, string? ProviderAccountName = null,
    int? ExpiresInSeconds = null);

public enum IntegrationTokenRefreshOutcome
{
    /// <summary>The provider issued a new access token.</summary>
    Refreshed,

    /// <summary>The provider refused the refresh token (revoked, expired, or the member took the access back): the grant is over.</summary>
    Revoked,

    /// <summary>The provider could not answer now (outage, rate limit, network): nothing has changed and the next attempt may succeed.</summary>
    Transient,
}

/// <summary>What a refresh came to. `Tokens` is set only when `Outcome` is Refreshed. `Detail` names the provider and the status, never a token.</summary>
public sealed record IntegrationTokenRefreshResult(IntegrationTokenRefreshOutcome Outcome, IntegrationOAuthTokens? Tokens = null, string? Detail = null);

/// <summary>The provider side of the OAuth redirect flow. Tokens never leave the backend.</summary>
public interface IIntegrationOAuthClient
{
    string BuildAuthorizeUrl(IntegrationProvider provider, string redirectUri, string state);

    /// <summary>Redeems the authorization code (with the protected `state` it was issued for); null when the provider refuses it.</summary>
    Task<IntegrationOAuthTokens?> ExchangeCodeAsync(
        IntegrationProvider provider, string code, string redirectUri, string state, CancellationToken cancellationToken);

    /// <summary>Renews the access token with the refresh token. Never throws for a provider answer; the outcome says what it meant.</summary>
    Task<IntegrationTokenRefreshResult> RefreshAsync(
        IntegrationProvider provider, string refreshToken, CancellationToken cancellationToken);
}

/// <summary>
/// Revokes the grant at the provider when a connection is disconnected (UC-INT-B04). A token the provider already
/// considers gone is a success; a provider outage is retryable. Never logs or returns a token.
/// </summary>
public interface IIntegrationProviderGrantRevoker
{
    Task<ProviderCleanupResult> RevokeAsync(
        IntegrationProvider provider, string accessToken, string? refreshToken, CancellationToken cancellationToken);
}

/// <summary>`AcceptAccountChange` is set when the member has confirmed connecting a provider account other than the one used before.</summary>
public sealed record IntegrationOAuthState(
    string ProviderKey, Guid WorkspaceId, Guid UserId, string RedirectUri, bool AcceptAccountChange = false);

/// <summary>The `state` of the redirect flow: signed and short-lived, so the callback knows who started it and where.</summary>
public interface IIntegrationOAuthStateProtector
{
    string Protect(IntegrationOAuthState state);

    IntegrationOAuthState? Unprotect(string protectedState);
}

/// <summary>Whether an outgoing webhook may deliver to an address (https only and no private network outside development).</summary>
public interface IWebhookTargetPolicy
{
    /// <summary>Null when the address is acceptable, otherwise the reason it is refused.</summary>
    string? Validate(string url);
}
