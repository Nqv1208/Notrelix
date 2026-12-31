using System.Net.Http.Headers;
using Notrelix.Domain.Integrations.Connections;
using System.Net.Http.Json;
using System.Text.Json;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Integrations.GitHub;

/// <summary>
/// GitHub REST calls. The host is operator configuration and the repository name is validated before it gets here.
/// Neither the token, the webhook secret nor a response body is logged.
/// </summary>
internal sealed class GitHubClient(HttpClient http, IntegrationProviderSettings settings, ILogger<GitHubClient> logger)
    : IGitHubClient
{
    public async Task<string?> FindWritableRepositoryAsync(string token, string repository, CancellationToken cancellationToken)
    {
        using var body = await SendAsync(HttpMethod.Get, token, $"/repos/{repository}", null, cancellationToken);
        if (body is null) return null;
        var root = body.RootElement;
        return root.TryGetProperty("permissions", out var permissions)
            && permissions.TryGetProperty("push", out var push) && push.ValueKind == JsonValueKind.True
                ? root.GetProperty("full_name").GetString()
                : null;
    }

    public async Task<long?> CreateHookAsync(
        string token, string repository, string url, string secret, CancellationToken cancellationToken)
    {
        using var body = await SendAsync(HttpMethod.Post, token, $"/repos/{repository}/hooks", new
        {
            name = "web",
            active = true,
            events = new[] { "issues", "issue_comment" },
            config = new { url, content_type = "json", secret },
        }, cancellationToken);
        return body?.RootElement.GetProperty("id").GetInt64();
    }

    public async Task DeleteHookAsync(string token, string repository, long hookId, CancellationToken cancellationToken)
    {
        using var body = await SendAsync(HttpMethod.Delete, token, $"/repos/{repository}/hooks/{hookId}", null, cancellationToken);
    }

    private async Task<JsonDocument?> SendAsync(
        HttpMethod method, string token, string path, object? payload, CancellationToken cancellationToken)
    {
        var api = settings.For(IntegrationProvider.Github)!.ApiEndpoint.TrimEnd('/');
        using var request = new HttpRequestMessage(method, api + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("User-Agent", "Notrelix");
        if (payload is not null) request.Content = JsonContent.Create(payload);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.NoContent)
            {
                if (!response.IsSuccessStatusCode)
                    logger.LogWarning("GitHub answered {Status} to a {Method} call", (int)response.StatusCode, method);
                return null;
            }

            return await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("GitHub could not be reached ({ExceptionType})", ex.GetType().Name);
            return null;
        }
    }
}
