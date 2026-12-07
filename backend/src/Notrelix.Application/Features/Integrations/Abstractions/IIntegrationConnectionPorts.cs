using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Abstractions;

/// <summary>Which providers have a client id and secret in configuration (`Integrations:{Provider}:ClientId`/`ClientSecret`).</summary>
public interface IIntegrationProviderSettings
{
    bool IsConfigured(IntegrationProvider provider);
}

/// <summary>What the provider returned for a redeemed code. The account is who granted it: an id for identity and a name the member recognizes (null when the provider says neither).</summary>
public sealed record IntegrationOAuthTokens(
    string AccessToken, string? RefreshToken, string? ProviderAccountId, IReadOnlyList<string> Scopes, string? ProviderAccountName = null);

/// <summary>The provider side of the OAuth redirect flow. Tokens never leave the backend.</summary>
public interface IIntegrationOAuthClient
{
    string BuildAuthorizeUrl(IntegrationProvider provider, string redirectUri, string state);

    /// <summary>Redeems the authorization code (with the protected `state` it was issued for); null when the provider refuses it.</summary>
    Task<IntegrationOAuthTokens?> ExchangeCodeAsync(
        IntegrationProvider provider, string code, string redirectUri, string state, CancellationToken cancellationToken);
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
