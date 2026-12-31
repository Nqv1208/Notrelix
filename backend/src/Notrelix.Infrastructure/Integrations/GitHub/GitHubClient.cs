using System.Net;
using System.Net.Http.Headers;
using Notrelix.Domain.Integrations.Connections;
using System.Net.Http.Json;
using System.Text.Json;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Repositories.Sync;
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

    public async Task<GitHubWrite> UpdateIssueAsync(
        string token, string repository, int number, string? title, string? body, bool? closed, CancellationToken cancellationToken)
    {
        var change = new Dictionary<string, string>();
        if (title is not null) change["title"] = title;
        if (body is not null) change["body"] = body;
        if (closed is { } isClosed) change["state"] = isClosed ? "closed" : "open";
        var answer = await CallAsync(
            HttpMethod.Patch, token, $"/repos/{repository}/issues/{number}", change, cancellationToken);
        using var document = answer.Body;
        var updated = document is not null && document.RootElement.TryGetProperty("updated_at", out var at)
            && at.TryGetDateTimeOffset(out var parsed) ? parsed.ToUniversalTime() : default;
        return new GitHubWrite(answer.Outcome, updated, answer.RetryAt);
    }

    private const int IssuesPerPage = 50;

    public async Task<GitHubIssuePage> ListIssuesAsync(
        string token, string repository, int page, CancellationToken cancellationToken)
    {
        // Oldest first: issues opened while the import runs land after the pages already read.
        var answer = await CallAsync(
            HttpMethod.Get, token,
            $"/repos/{repository}/issues?state=all&sort=created&direction=asc&per_page={IssuesPerPage}&page={page}",
            null, cancellationToken);
        using var document = answer.Body;
        if (answer.Outcome != GitHubOutcome.Done || document is null || document.RootElement.ValueKind != JsonValueKind.Array)
        {
            var outcome = answer.Outcome == GitHubOutcome.Done ? GitHubOutcome.Unreachable : answer.Outcome;
            return new GitHubIssuePage(outcome, [], RetryAt: answer.RetryAt);
        }

        var issues = document.RootElement.EnumerateArray().Take(IssuesPerPage)
            .Select(RepositoryIssueText.Issue).OfType<RepositoryIssue>().ToList();
        return new GitHubIssuePage(GitHubOutcome.Done, issues, document.RootElement.GetArrayLength() < IssuesPerPage);
    }

    private async Task<JsonDocument?> SendAsync(
        HttpMethod method, string token, string path, object? payload, CancellationToken cancellationToken)
        => (await CallAsync(method, token, path, payload, cancellationToken)).Body;

    private async Task<(GitHubOutcome Outcome, JsonDocument? Body, DateTimeOffset RetryAt)> CallAsync(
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
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("GitHub answered {Status} to a {Method} call", (int)response.StatusCode, method);
                if (RetryAt(response) is { } retry) return (GitHubOutcome.RateLimited, null, retry);
                return (response.StatusCode switch
                {
                    HttpStatusCode.Gone => GitHubOutcome.Gone,
                    >= HttpStatusCode.InternalServerError => GitHubOutcome.Unreachable,
                    _ => GitHubOutcome.Refused,
                }, null, default);
            }

            if (response.StatusCode == HttpStatusCode.NoContent) return (GitHubOutcome.Done, null, default);
            return (GitHubOutcome.Done, await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken), default);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("GitHub could not be reached ({ExceptionType})", ex.GetType().Name);
            return (GitHubOutcome.Unreachable, null, default);
        }
    }

    /// <summary>GitHub's own waiting time, bounded to an hour; null when the answer is not about a rate limit.</summary>
    private static DateTimeOffset? RetryAt(HttpResponseMessage response)
    {
        var now = DateTimeOffset.UtcNow;
        DateTimeOffset? at = null;
        if (response.Headers.RetryAfter is { } after)
            at = after.Delta is { } delta ? now + delta : after.Date;
        else if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.FirstOrDefault() == "0")
            at = response.Headers.TryGetValues("X-RateLimit-Reset", out var reset) && long.TryParse(reset.FirstOrDefault(), out var epoch)
                && epoch is > 0 and < 253402300800 ? DateTimeOffset.FromUnixTimeSeconds(epoch) : now.AddMinutes(1);
        else if (response.StatusCode == HttpStatusCode.TooManyRequests)
            at = now.AddMinutes(1);
        if (at is not { } value) return null;
        return value > now.AddHours(1) ? now.AddHours(1) : value;
    }
}
