using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Infrastructure.Integrations.Connections;

/// <summary>
/// The provider side of the OAuth redirect flow for Google Calendar and Slack. The client id and secret come
/// from configuration; the code is redeemed server to server and the tokens go straight to the secret store.
/// Nothing here logs a token, a code or the client secret.
/// </summary>
internal sealed class IntegrationOAuthClient : IIntegrationOAuthClient
{
    private readonly IntegrationProviderSettings _settings;
    private readonly HttpClient _http;
    private readonly ILogger<IntegrationOAuthClient> _logger;

    public IntegrationOAuthClient(
        IntegrationProviderSettings settings, HttpClient http, ILogger<IntegrationOAuthClient> logger)
    {
        _settings = settings;
        _http = http;
        _logger = logger;
    }

    public string BuildAuthorizeUrl(IntegrationProvider provider, string redirectUri, string state)
    {
        var options = Require(provider);
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = options.ClientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["state"] = state,
        };
        if (provider == IntegrationProvider.Slack)
        {
            query["scope"] = string.Join(',', options.Scopes);
        }
        else
        {
            query["scope"] = string.Join(' ', options.Scopes);
            query["access_type"] = "offline";
            query["prompt"] = "consent";
            query["code_challenge"] = CodeChallenge(CodeVerifier(options, state));
            query["code_challenge_method"] = "S256";
        }

        var separator = options.AuthorizationEndpoint.Contains('?') ? '&' : '?';
        return options.AuthorizationEndpoint + separator + string.Join('&',
            query.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value ?? string.Empty)}"));
    }

    /// <summary>
    /// PKCE (S256) for Google, with no stored state: the verifier is derived (HKDF-SHA256) from the provider client secret
    /// with the protected `state` as salt, so it is the same at the start and at the callback and nobody holding only the
    /// redirect can compute it. Slack is left out on purpose: its PKCE is an app setting that makes the app a public client without a secret,
    /// which is weaker than the secret this flow already sends.
    /// </summary>
    internal static string CodeVerifier(IntegrationProviderOptions options, string state)
        => WebEncoders.Base64UrlEncode(HKDF.DeriveKey(
            HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.ClientSecret!), 32,
            salt: Encoding.UTF8.GetBytes(state), info: "notrelix.integrations.pkce.v1"u8.ToArray()));

    internal static string CodeChallenge(string verifier)
        => WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public async Task<IntegrationOAuthTokens?> ExchangeCodeAsync(
        IntegrationProvider provider, string code, string redirectUri, string state, CancellationToken cancellationToken)
    {
        var options = Require(provider);
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = options.ClientId!,
            ["client_secret"] = options.ClientSecret!,
        };
        if (provider != IntegrationProvider.Slack) form["code_verifier"] = CodeVerifier(options, state);
        using var request = new HttpRequestMessage(HttpMethod.Post, options.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(form),
        };

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "The {Provider} token endpoint answered {Status}: {Outcome}",
                    provider, (int)response.StatusCode, ProviderOutcomes.FromHttpStatus((int)response.StatusCode));
                return null;
            }

            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var root = document.RootElement;
            if (provider == IntegrationProvider.Slack
                && !(root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True))
            {
                _logger.LogWarning("The Slack token endpoint refused the authorization");
                return null;
            }

            if (!root.TryGetProperty("access_token", out var accessToken) || accessToken.GetString() is not { Length: > 0 } access)
            {
                return null;
            }

            var refresh = root.TryGetProperty("refresh_token", out var r) ? r.GetString() : null;
            var scopes = root.TryGetProperty("scope", out var scope) && scope.GetString() is { } granted
                ? granted.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
                : options.Scopes;
            var (account, accountName) = provider == IntegrationProvider.Slack ? SlackTeam(root) : GoogleAccount(root);
            return new IntegrationOAuthTokens(access, refresh, account, scopes, accountName);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "The {Provider} token endpoint could not be reached", provider);
            return null;
        }
    }

    private static (string? Id, string? Name) SlackTeam(JsonElement root)
    {
        if (!root.TryGetProperty("team", out var team) || team.ValueKind != JsonValueKind.Object) return (null, null);
        var id = team.TryGetProperty("id", out var teamId) ? teamId.GetString() : null;
        var name = team.TryGetProperty("name", out var teamName) ? teamName.GetString() : null;
        return (id, name);
    }

    /// <summary>
    /// Who granted a Google authorization: the `sub` and `email` of the id_token that came back from the token endpoint over TLS
    /// (OpenID Connect Core 3.1.3.7 lets a client skip checking the signature of a token it received there). Nothing else of it is kept.
    /// </summary>
    internal static (string? Id, string? Name) GoogleAccount(JsonElement root)
    {
        if (!root.TryGetProperty("id_token", out var idToken) || idToken.GetString()?.Split('.') is not { Length: 3 } parts) return (null, null);
        try
        {
            using var claims = JsonDocument.Parse(WebEncoders.Base64UrlDecode(parts[1]));
            var sub = claims.RootElement.TryGetProperty("sub", out var s) ? s.GetString() : null;
            var email = claims.RootElement.TryGetProperty("email", out var e) ? e.GetString() : null;
            return (sub ?? email, email);
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return (null, null);
        }
    }

    private IntegrationProviderOptions Require(IntegrationProvider provider)
        => _settings.For(provider) is { IsConfigured: true } options
            ? options
            : throw new InvalidOperationException($"Integration provider '{provider}' is not configured.");
}
