using System.Globalization;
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
        // GitHub answers form-encoded unless asked for JSON.
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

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
            var (account, accountName) = provider switch
            {
                IntegrationProvider.Slack => SlackTeam(root),
                IntegrationProvider.Github => await GitHubAccountAsync(options, access, cancellationToken),
                _ => GoogleAccount(root),
            };
            // A GitHub grant that cannot name its account cannot be told apart from another one, so it is not taken.
            if (provider == IntegrationProvider.Github && account is null) return null;
            return new IntegrationOAuthTokens(access, refresh, account, scopes, accountName, ExpiresIn(root));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "The {Provider} token endpoint could not be reached", provider);
            return null;
        }
    }

    /// <summary>
    /// Renews the access token with the refresh token. Google answers 400 invalid_grant for a refresh token that was revoked or expired;
    /// Slack answers 200 with ok=false and the same meaning in `error` (only when token rotation is on for the app). Any other answer is
    /// transient: the connection is left as it is and the worker tries again later.
    /// </summary>
    public async Task<IntegrationTokenRefreshResult> RefreshAsync(
        IntegrationProvider provider, string refreshToken, CancellationToken cancellationToken)
    {
        var options = Require(provider);
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = options.ClientId!,
            ["client_secret"] = options.ClientSecret!,
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, options.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(form),
        };

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            using var body = await ParseOrNullAsync(response, cancellationToken);
            var root = body?.RootElement;
            var error = root is { ValueKind: JsonValueKind.Object } r && r.TryGetProperty("error", out var e) ? e.GetString() : null;

            if (!response.IsSuccessStatusCode)
            {
                var revoked = provider == IntegrationProvider.Google && error == "invalid_grant";
                return Refusal(provider, status, revoked);
            }

            if (provider == IntegrationProvider.Slack
                && !(root is { } slack && slack.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True))
            {
                return Refusal(provider, status, error is not null && SlackRevoked.Contains(error));
            }

            if (root is not { ValueKind: JsonValueKind.Object } payload
                || !payload.TryGetProperty("access_token", out var accessToken)
                || accessToken.GetString() is not { Length: > 0 } access)
            {
                return new IntegrationTokenRefreshResult(IntegrationTokenRefreshOutcome.Transient, Detail: $"{provider} refresh answered {status} without a token");
            }

            // The provider may or may not rotate the refresh token: the one it sends back replaces the stored one, otherwise it stays.
            var rotated = payload.TryGetProperty("refresh_token", out var r2) ? r2.GetString() : null;
            var tokens = new IntegrationOAuthTokens(access, string.IsNullOrEmpty(rotated) ? null : rotated, null, options.Scopes, null, ExpiresIn(payload));
            return new IntegrationTokenRefreshResult(IntegrationTokenRefreshOutcome.Refreshed, tokens, $"{provider} refresh answered {status}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       && !cancellationToken.IsCancellationRequested)
        {
            // The exception text is left out of the log: an HTTP stack may echo request details.
            _logger.LogWarning("The {Provider} token endpoint could not be reached for a refresh ({ExceptionType})", provider, ex.GetType().Name);
            return new IntegrationTokenRefreshResult(IntegrationTokenRefreshOutcome.Transient, Detail: "the provider could not be reached");
        }
    }

    // Slack errors that mean the refresh token is no longer usable (the grant is over), as opposed to a transient Slack error.
    private static readonly HashSet<string> SlackRevoked =
        ["invalid_refresh_token", "invalid_auth", "token_revoked", "token_expired", "account_inactive", "not_authed"];

    private IntegrationTokenRefreshResult Refusal(IntegrationProvider provider, int status, bool grantOver)
    {
        // Only the provider and the status are logged; a refresh token never is.
        _logger.LogWarning(
            "The {Provider} token endpoint refused a refresh with {Status}: {Outcome}",
            provider, status, grantOver ? "grant over" : "retry later");
        return new IntegrationTokenRefreshResult(
            grantOver ? IntegrationTokenRefreshOutcome.Revoked : IntegrationTokenRefreshOutcome.Transient,
            Detail: $"{provider} refresh answered {status}");
    }

    private static int? ExpiresIn(JsonElement root)
        => root.TryGetProperty("expires_in", out var seconds) && seconds.ValueKind == JsonValueKind.Number && seconds.TryGetInt32(out var value)
            ? value
            : null;

    private static async Task<JsonDocument?> ParseOrNullAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<(string? Id, string? Name)> GitHubAccountAsync(
        IntegrationProviderOptions options, string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, options.ApiEndpoint.TrimEnd('/') + "/user");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("User-Agent", "Notrelix");
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return (null, null);
        using var user = await ParseOrNullAsync(response, cancellationToken);
        return user is { RootElement: var root } && root.TryGetProperty("id", out var id) && id.TryGetInt64(out var value)
            ? (value.ToString(CultureInfo.InvariantCulture), root.TryGetProperty("login", out var login) ? login.GetString() : null)
            : (null, null);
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
