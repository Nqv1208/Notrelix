using System.Net.Http.Headers;
using System.Text.Json;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Infrastructure.Integrations.Connections;

/// <summary>
/// Revokes a Google or Slack grant at the provider. Google: POST the refresh token (or the access token when there is
/// none) to the revoke endpoint. Slack: <c>auth.revoke</c> with the access token as bearer. A token the provider says is
/// already revoked or expired is a success, so the call is safe to repeat. Only the provider and the status code are
/// logged; a token never is, and never appears in the result detail.
/// </summary>
internal sealed class IntegrationProviderGrantRevoker : IIntegrationProviderGrantRevoker
{
    // Slack answers 200 with ok=false; these errors mean the token is already unusable, so the grant is gone.
    private static readonly HashSet<string> SlackAlreadyGone =
        ["invalid_auth", "token_revoked", "token_expired", "account_inactive", "not_authed"];

    private static readonly HashSet<string> SlackTransient =
        ["ratelimited", "service_unavailable", "internal_error", "fatal_error", "request_timeout"];

    private readonly IntegrationProviderSettings _settings;
    private readonly HttpClient _http;
    private readonly ILogger<IntegrationProviderGrantRevoker> _logger;

    public IntegrationProviderGrantRevoker(
        IntegrationProviderSettings settings, HttpClient http, ILogger<IntegrationProviderGrantRevoker> logger)
    {
        _settings = settings;
        _http = http;
        _logger = logger;
    }

    public async Task<ProviderCleanupResult> RevokeAsync(
        IntegrationProvider provider, string accessToken, string? refreshToken, CancellationToken cancellationToken)
    {
        if (provider == IntegrationProvider.Github && _settings.For(provider) is { IsConfigured: true } github)
            return await RevokeGitHubAsync(github, accessToken, cancellationToken);

        if (provider is not (IntegrationProvider.Google or IntegrationProvider.Slack)
            || _settings.For(provider) is not { RevokeEndpoint.Length: > 0 } options)
        {
            return new ProviderCleanupResult(ProviderCleanupOutcome.Success, "the provider has no grant to revoke");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, options.RevokeEndpoint);
        if (provider == IntegrationProvider.Slack)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Content = new FormUrlEncodedContent([]);
        }
        else
        {
            request.Content = new FormUrlEncodedContent(
                new Dictionary<string, string> { ["token"] = string.IsNullOrEmpty(refreshToken) ? accessToken : refreshToken });
        }

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            if (ProviderOutcomes.FromHttpStatus(status).MayRetry()) return Outcome(provider, status, ProviderCleanupOutcome.Retryable);

            if (provider == IntegrationProvider.Slack)
            {
                if (!response.IsSuccessStatusCode) return Outcome(provider, status, ProviderCleanupOutcome.Terminal);
                using var document = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                var root = document.RootElement;
                if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
                {
                    return Outcome(provider, status, ProviderCleanupOutcome.Success);
                }

                var error = root.TryGetProperty("error", out var e) ? e.GetString() : null;
                return Outcome(provider, status, error switch
                {
                    not null when SlackAlreadyGone.Contains(error) => ProviderCleanupOutcome.Success,
                    not null when SlackTransient.Contains(error) => ProviderCleanupOutcome.Retryable,
                    _ => ProviderCleanupOutcome.Terminal,
                });
            }

            if (response.IsSuccessStatusCode) return Outcome(provider, status, ProviderCleanupOutcome.Success);

            // Google answers 400 invalid_token for a token that is already revoked or expired.
            using var body = await ParseOrNullAsync(response, cancellationToken);
            var googleError = body is not null && body.RootElement.ValueKind == JsonValueKind.Object
                && body.RootElement.TryGetProperty("error", out var ge) ? ge.GetString() : null;
            return Outcome(provider, status, googleError == "invalid_token" ? ProviderCleanupOutcome.Success : ProviderCleanupOutcome.Terminal);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       && !cancellationToken.IsCancellationRequested)
        {
            // The exception text is left out of the log: an HTTP stack may echo request details.
            _logger.LogWarning("The {Provider} revoke endpoint could not be reached ({ExceptionType})", provider, ex.GetType().Name);
            return new ProviderCleanupResult(ProviderCleanupOutcome.Retryable, "the provider could not be reached");
        }
    }

    private async Task<ProviderCleanupResult> RevokeGitHubAsync(
        IntegrationProviderOptions options, string accessToken, CancellationToken cancellationToken)
    {
        // Only this token: deleting the grant would also cut the same person's connections in other workspaces.
        using var request = new HttpRequestMessage(
            HttpMethod.Delete, $"{options.ApiEndpoint.TrimEnd('/')}/applications/{Uri.EscapeDataString(options.ClientId!)}/token")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { access_token = accessToken }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.ClientId}:{options.ClientSecret}")));
        request.Headers.TryAddWithoutValidation("User-Agent", "Notrelix");
        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            var status = (int)response.StatusCode;
            if (ProviderOutcomes.FromHttpStatus(status).MayRetry())
                return Outcome(IntegrationProvider.Github, status, ProviderCleanupOutcome.Retryable);
            // 404 and 422 are what GitHub answers for a token that is already gone.
            return Outcome(IntegrationProvider.Github, status, response.IsSuccessStatusCode || status is 404 or 422
                ? ProviderCleanupOutcome.Success
                : ProviderCleanupOutcome.Terminal);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("The GitHub revoke endpoint could not be reached ({ExceptionType})", ex.GetType().Name);
            return new ProviderCleanupResult(ProviderCleanupOutcome.Retryable, "the provider could not be reached");
        }
    }

    private ProviderCleanupResult Outcome(IntegrationProvider provider, int status, ProviderCleanupOutcome outcome)
    {
        if (outcome != ProviderCleanupOutcome.Success)
        {
            _logger.LogWarning("The {Provider} revoke endpoint answered {Status} ({Outcome})", provider, status, outcome);
        }

        return new ProviderCleanupResult(outcome, $"{provider} revoke answered {status}");
    }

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
}
