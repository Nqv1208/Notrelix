using System.Net;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Tests.Integrations.Connections;

/// <summary>
/// The refresh call and the expiry it reads, against a fake HTTP handler (no live provider call). A refresh token is never
/// logged and never appears in a thrown exception or a result detail, even when the provider or the network fails.
/// </summary>
public class IntegrationOAuthRefreshTests
{
    private const string RefreshToken = "1//refresh-token-that-must-not-leak";
    private const string AccessToken = "ya29.access-token-that-must-not-leak";

    private static readonly IntegrationsOptions Options = new()
    {
        Google = new IntegrationProviderOptions
        {
            ClientId = "google-id",
            ClientSecret = "google-secret",
            AuthorizationEndpoint = "https://accounts.example.test/auth",
            TokenEndpoint = "https://token.example.test/google",
            Scopes = ["calendar"],
        },
        Slack = new IntegrationProviderOptions
        {
            ClientId = "slack-id",
            ClientSecret = "slack-secret",
            AuthorizationEndpoint = "https://slack.example.test/authorize",
            TokenEndpoint = "https://slack.example.test/token",
            Scopes = ["chat:write"],
        },
    };

    private static (IntegrationOAuthClient Client, CapturingLogger<IntegrationOAuthClient> Log, List<string> Bodies) Client(
        Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var bodies = new List<string>();
        var log = new CapturingLogger<IntegrationOAuthClient>();
        var client = new IntegrationOAuthClient(
            new IntegrationProviderSettings(Microsoft.Extensions.Options.Options.Create(Options)),
            new HttpClient(new StubHandler(request =>
            {
                bodies.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                return answer(request);
            })),
            log);
        return (client, log, bodies);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Google_RefreshSendsTheRefreshGrant_AndReadsTheNewLifetime()
    {
        var (client, _, bodies) = Client(_ => Json(HttpStatusCode.OK, $"{{\"access_token\":\"{AccessToken}\",\"expires_in\":3599,\"scope\":\"calendar\"}}"));

        var result = await client.RefreshAsync(IntegrationProvider.Google, RefreshToken, CancellationToken.None);

        result.Outcome.Should().Be(IntegrationTokenRefreshOutcome.Refreshed);
        result.Tokens!.AccessToken.Should().Be(AccessToken);
        result.Tokens.ExpiresInSeconds.Should().Be(3599);
        result.Tokens.RefreshToken.Should().BeNull("Google did not rotate the refresh token, so the stored one stays");
        result.Tokens.ProviderAccountId.Should().BeNull("a refresh names no account");
        var form = QueryHelpers.ParseQuery(bodies.Single()).ToDictionary(p => p.Key, p => p.Value.ToString());
        form["grant_type"].Should().Be("refresh_token");
        form["refresh_token"].Should().Be(RefreshToken);
    }

    [Fact]
    public async Task Google_ARotatedRefreshToken_ReplacesTheStoredOne()
    {
        var (client, _, _) = Client(_ => Json(HttpStatusCode.OK, $"{{\"access_token\":\"{AccessToken}\",\"refresh_token\":\"1//rotated\",\"expires_in\":3600}}"));

        var result = await client.RefreshAsync(IntegrationProvider.Google, RefreshToken, CancellationToken.None);

        result.Tokens!.RefreshToken.Should().Be("1//rotated");
    }

    [Fact]
    public async Task Google_InvalidGrant_IsARevokedGrant()
    {
        var (client, log, _) = Client(_ => Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}"));

        var result = await client.RefreshAsync(IntegrationProvider.Google, RefreshToken, CancellationToken.None);

        result.Outcome.Should().Be(IntegrationTokenRefreshOutcome.Revoked);
        result.Tokens.Should().BeNull();
        log.Messages.Should().ContainSingle().Which.Should().Contain("400");
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}")]
    [InlineData(HttpStatusCode.TooManyRequests, "{}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":\"invalid_client\"}")]
    [InlineData(HttpStatusCode.BadRequest, "not json")]
    public async Task ATransientOrConfigurationAnswer_LeavesTheGrantAlone(HttpStatusCode status, string body)
    {
        var (client, _, _) = Client(_ => Json(status, body));

        var result = await client.RefreshAsync(IntegrationProvider.Google, RefreshToken, CancellationToken.None);

        result.Outcome.Should().Be(IntegrationTokenRefreshOutcome.Transient);
    }

    [Fact]
    public async Task ANetworkFailure_IsTransient_AndNeitherTheLogNorTheDetailCarriesTheToken()
    {
        var (client, log, _) = Client(_ => throw new HttpRequestException($"could not reach the endpoint with {RefreshToken}"));

        var result = await client.RefreshAsync(IntegrationProvider.Google, RefreshToken, CancellationToken.None);

        result.Outcome.Should().Be(IntegrationTokenRefreshOutcome.Transient);
        result.Detail.Should().NotContain(RefreshToken);
        log.AllText.Should().NotContain(RefreshToken);
    }

    [Fact]
    public async Task Slack_TokenRotationOff_NeverAsksForARefresh_BecauseNoLifetimeIsStated()
    {
        var (client, _, _) = Client(_ => Json(HttpStatusCode.OK, $"{{\"ok\":true,\"access_token\":\"{AccessToken}\"}}"));

        var result = await client.RefreshAsync(IntegrationProvider.Slack, RefreshToken, CancellationToken.None);

        result.Outcome.Should().Be(IntegrationTokenRefreshOutcome.Refreshed);
        result.Tokens!.ExpiresInSeconds.Should().BeNull("a non-rotating Slack token has no lifetime, so no expiry is ever scheduled");
    }

    [Fact]
    public async Task Slack_AnInvalidRefreshToken_IsARevokedGrant_AndARateLimit_IsTransient()
    {
        var (revoked, _, _) = Client(_ => Json(HttpStatusCode.OK, "{\"ok\":false,\"error\":\"invalid_refresh_token\"}"));
        var (limited, _, _) = Client(_ => Json(HttpStatusCode.OK, "{\"ok\":false,\"error\":\"ratelimited\"}"));

        (await revoked.RefreshAsync(IntegrationProvider.Slack, RefreshToken, CancellationToken.None)).Outcome
            .Should().Be(IntegrationTokenRefreshOutcome.Revoked);
        (await limited.RefreshAsync(IntegrationProvider.Slack, RefreshToken, CancellationToken.None)).Outcome
            .Should().Be(IntegrationTokenRefreshOutcome.Transient);
    }

    [Fact]
    public async Task TheAuthorizationExchange_KeepsTheStatedLifetime()
    {
        var (client, _, _) = Client(_ => Json(HttpStatusCode.OK, $"{{\"access_token\":\"{AccessToken}\",\"refresh_token\":\"{RefreshToken}\",\"expires_in\":3599,\"scope\":\"calendar\"}}"));

        var tokens = await client.ExchangeCodeAsync(IntegrationProvider.Google, "code", "https://app.test/cb", "state-1", CancellationToken.None);

        tokens!.ExpiresInSeconds.Should().Be(3599);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    /// <summary>Keeps every formatted log line and exception text, so a test can prove a secret never reached them.</summary>
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Messages => _lines;

        public string AllText => string.Join('\n', _lines);

        IDisposable? ILogger.BeginScope<TState>(TState state) => null;

        bool ILogger.IsEnabled(LogLevel logLevel) => true;

        void ILogger.Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => _lines.Add($"{formatter(state, exception)} {exception}");
    }
}
