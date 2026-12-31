using System.Net;
using Microsoft.Extensions.Logging;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Tests.Integrations.Connections;

/// <summary>
/// The provider side of a disconnect: the grant is revoked at Google or Slack against a fake HTTP handler (no live call).
/// A token the provider says is already gone counts as revoked; a provider outage is retryable; no token ever reaches a log.
/// </summary>
public class IntegrationProviderGrantRevokerTests
{
    private const string Access = "ya29.access-token-SECRET";
    private const string Refresh = "1//refresh-token-SECRET";

    private sealed record Sent(HttpMethod Method, string Url, string Body, string? Bearer);

    private static async Task<(ProviderCleanupResult Result, List<Sent> Calls, CapturingLogger Log)> Revoke(
        IntegrationProvider provider,
        Func<HttpResponseMessage> answer,
        string? refresh = Refresh,
        Exception? fail = null,
        IntegrationsOptions? options = null)
    {
        var calls = new List<Sent>();
        var handler = new StubHandler(request =>
        {
            calls.Add(new Sent(
                request.Method,
                request.RequestUri!.ToString(),
                request.Content is null ? string.Empty : request.Content.ReadAsStringAsync().GetAwaiter().GetResult(),
                request.Headers.Authorization?.Parameter));
            if (fail is not null) throw fail;
            return answer();
        });
        var log = new CapturingLogger();
        var revoker = new IntegrationProviderGrantRevoker(
            new IntegrationProviderSettings(Microsoft.Extensions.Options.Options.Create(options ?? new IntegrationsOptions())), new HttpClient(handler), log);

        var result = await revoker.RevokeAsync(provider, Access, refresh, CancellationToken.None);
        return (result, calls, log);
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body) };

    [Fact]
    public async Task Google_PostsTheRefreshToken_ToTheRevokeEndpoint()
    {
        var (result, calls, _) = await Revoke(IntegrationProvider.Google, () => Json(HttpStatusCode.OK, "{}"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Success);
        var call = calls.Should().ContainSingle().Which;
        call.Method.Should().Be(HttpMethod.Post);
        call.Url.Should().Be("https://oauth2.googleapis.com/revoke");
        call.Body.Should().Be("token=" + Uri.EscapeDataString(Refresh));
    }

    /// <summary>Deleting the grant instead would cut the same person's connections in other workspaces.</summary>
    [Theory]
    [InlineData(HttpStatusCode.NoContent, ProviderCleanupOutcome.Success)]
    [InlineData(HttpStatusCode.NotFound, ProviderCleanupOutcome.Success)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ProviderCleanupOutcome.Retryable)]
    public async Task GitHub_RevokesOnlyThisToken_NotTheWholeGrant(HttpStatusCode answer, ProviderCleanupOutcome expected)
    {
        var (result, calls, log) = await Revoke(
            IntegrationProvider.Github, () => new HttpResponseMessage(answer), refresh: null,
            options: new IntegrationsOptions
            {
                GitHub = new IntegrationProviderOptions
                {
                    ClientId = "app",
                    ClientSecret = "not-a-secret",
                    ApiEndpoint = "https://api.github.com",
                },
            });

        result.Outcome.Should().Be(expected);
        var call = calls.Should().ContainSingle().Which;
        call.Method.Should().Be(HttpMethod.Delete);
        call.Url.Should().Be("https://api.github.com/applications/app/token");
        call.Body.Should().Contain(Access);
        log.Text.Should().NotContain(Access);
    }

    [Fact]
    public async Task Google_WithoutARefreshToken_RevokesTheAccessToken()
    {
        var (_, calls, _) = await Revoke(IntegrationProvider.Google, () => Json(HttpStatusCode.OK, "{}"), refresh: null);

        calls.Should().ContainSingle().Which.Body.Should().Be("token=" + Uri.EscapeDataString(Access));
    }

    [Fact]
    public async Task Google_InvalidToken_IsAnAlreadyRevokedGrant_AndSucceeds()
    {
        var (result, calls, _) = await Revoke(
            IntegrationProvider.Google, () => Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_token\"}"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Success);
        calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task Google_AnotherClientError_IsTerminal_AndNotRetried()
    {
        var (result, _, _) = await Revoke(
            IntegrationProvider.Google, () => Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_request\"}"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Terminal);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task AServerErrorOrRateLimit_IsRetryable(HttpStatusCode status)
    {
        var (result, _, _) = await Revoke(IntegrationProvider.Google, () => Json(status, "{}"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Retryable);
    }

    [Fact]
    public async Task ANetworkFailure_IsRetryable()
    {
        var (result, _, _) = await Revoke(
            IntegrationProvider.Slack, () => Json(HttpStatusCode.OK, "{}"), fail: new HttpRequestException("connection reset"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Retryable);
    }

    [Fact]
    public async Task Slack_CallsAuthRevoke_WithTheAccessTokenAsBearer()
    {
        var (result, calls, _) = await Revoke(
            IntegrationProvider.Slack, () => Json(HttpStatusCode.OK, "{\"ok\":true,\"revoked\":true}"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Success);
        var call = calls.Should().ContainSingle().Which;
        call.Url.Should().Be("https://slack.com/api/auth.revoke");
        call.Bearer.Should().Be(Access);
        call.Body.Should().NotContain(Access, "the token travels in the header, not in a body that could be logged");
    }

    [Theory]
    [InlineData("invalid_auth")]
    [InlineData("token_revoked")]
    [InlineData("account_inactive")]
    public async Task Slack_ATokenThatIsAlreadyGone_Succeeds(string error)
    {
        var (result, _, _) = await Revoke(
            IntegrationProvider.Slack, () => Json(HttpStatusCode.OK, $"{{\"ok\":false,\"error\":\"{error}\"}}"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Success);
    }

    [Theory]
    [InlineData("ratelimited", ProviderCleanupOutcome.Retryable)]
    [InlineData("service_unavailable", ProviderCleanupOutcome.Retryable)]
    [InlineData("missing_scope", ProviderCleanupOutcome.Terminal)]
    public async Task Slack_OtherErrors_AreClassified(string error, ProviderCleanupOutcome expected)
    {
        var (result, _, _) = await Revoke(
            IntegrationProvider.Slack, () => Json(HttpStatusCode.OK, $"{{\"ok\":false,\"error\":\"{error}\"}}"));

        result.Outcome.Should().Be(expected);
    }

    [Fact]
    public async Task AProviderWithoutAGrantToRevoke_MakesNoCall()
    {
        var (result, calls, _) = await Revoke(IntegrationProvider.Webhook, () => Json(HttpStatusCode.OK, "{}"));

        result.Outcome.Should().Be(ProviderCleanupOutcome.Success);
        calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task NoTokenEverReachesTheLog_OrTheResultDetail(HttpStatusCode status)
    {
        var (result, _, log) = await Revoke(IntegrationProvider.Google, () => Json(status, "{\"error\":\"" + Refresh + "\"}"));

        log.Text.Should().NotContain("SECRET");
        (result.Detail ?? string.Empty).Should().NotContain("SECRET");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private sealed class CapturingLogger : ILogger<IntegrationProviderGrantRevoker>
    {
        private readonly System.Text.StringBuilder _text = new();
        public string Text => _text.ToString();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => _text.AppendLine(formatter(state, exception) + exception);
    }
}
