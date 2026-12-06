using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Tests.Integrations.Connections;

/// <summary>
/// The provider side of the authorization redirect, against a fake HTTP handler (no live call): Google carries a PKCE
/// S256 challenge that the code exchange proves with the matching verifier; Slack keeps the client secret and no PKCE.
/// </summary>
public class IntegrationOAuthClientTests
{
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

    private static IntegrationOAuthClient Client(Func<HttpRequestMessage, HttpResponseMessage> answer, List<string>? bodies = null)
        => new(
            new IntegrationProviderSettings(Microsoft.Extensions.Options.Options.Create(Options)),
            new HttpClient(new StubHandler(request =>
            {
                bodies?.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                return answer(request);
            })),
            NullLogger<IntegrationOAuthClient>.Instance);

    private static Dictionary<string, string> Query(string url)
        => QueryHelpers.ParseQuery(new Uri(url).Query).ToDictionary(p => p.Key, p => p.Value.ToString());

    private static Dictionary<string, string> Form(string body)
        => QueryHelpers.ParseQuery(body).ToDictionary(p => p.Key, p => p.Value.ToString());

    private static string ChallengeOf(string verifier)
        => WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static HttpResponseMessage Tokens() => new(HttpStatusCode.OK)
    {
        Content = new StringContent("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"scope\":\"calendar\"}"),
    };

    [Fact]
    public void TheGoogleAuthorizeUrl_CarriesAnS256Challenge()
    {
        var query = Query(Client(_ => Tokens()).BuildAuthorizeUrl(IntegrationProvider.Google, "https://app.test/cb", "state-1"));

        query["code_challenge_method"].Should().Be("S256");
        query["code_challenge"].Should().HaveLength(43, "a SHA-256 digest in base64url");
        query["state"].Should().Be("state-1");
    }

    [Fact]
    public async Task TheGoogleCodeExchange_ProvesTheChallengeWithTheMatchingVerifier()
    {
        var bodies = new List<string>();
        var client = Client(_ => Tokens(), bodies);
        var challenge = Query(client.BuildAuthorizeUrl(IntegrationProvider.Google, "https://app.test/cb", "state-1"))["code_challenge"];

        var tokens = await client.ExchangeCodeAsync(IntegrationProvider.Google, "code", "https://app.test/cb", "state-1", CancellationToken.None);

        tokens.Should().NotBeNull();
        var form = Form(bodies.Should().ContainSingle().Which);
        ChallengeOf(form["code_verifier"]).Should().Be(challenge);
        form["code_verifier"].Length.Should().BeInRange(43, 128);
    }

    [Fact]
    public async Task ADifferentState_GivesADifferentVerifier_SoACodeIssuedForAnotherFlowCannotBeRedeemed()
    {
        var bodies = new List<string>();
        var client = Client(_ => Tokens(), bodies);
        var challenge = Query(client.BuildAuthorizeUrl(IntegrationProvider.Google, "https://app.test/cb", "state-1"))["code_challenge"];

        await client.ExchangeCodeAsync(IntegrationProvider.Google, "code", "https://app.test/cb", "state-2", CancellationToken.None);

        ChallengeOf(Form(bodies.Single())["code_verifier"]).Should().NotBe(challenge);
    }

    [Fact]
    public async Task Slack_SendsNoPkce_AndKeepsTheClientSecret()
    {
        var bodies = new List<string>();
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":true,\"access_token\":\"a\",\"team\":{\"id\":\"T1\"}}"),
        }, bodies);

        Query(client.BuildAuthorizeUrl(IntegrationProvider.Slack, "https://app.test/cb", "state-1")).Should().NotContainKey("code_challenge");
        await client.ExchangeCodeAsync(IntegrationProvider.Slack, "code", "https://app.test/cb", "state-1", CancellationToken.None);

        var form = Form(bodies.Single());
        form.Should().NotContainKey("code_verifier");
        form["client_secret"].Should().Be("slack-secret");
    }

    private static string IdToken(string claimsJson)
        => "e30." + WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(claimsJson)) + ".sig";

    [Fact]
    public async Task Google_NamesTheAccountThatGrantedIt_FromTheIdToken()
    {
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"access_token\":\"a\",\"id_token\":\"" + IdToken("{\"sub\":\"1234\",\"email\":\"ketoan@minhan.vn\"}") + "\"}"),
        });

        var tokens = await client.ExchangeCodeAsync(IntegrationProvider.Google, "code", "https://app.test/cb", "state-1", CancellationToken.None);

        tokens!.ProviderAccountId.Should().Be("1234", "the identity is the stable subject");
        tokens.ProviderAccountName.Should().Be("ketoan@minhan.vn");
    }

    [Theory]
    [InlineData("{\"access_token\":\"a\"}")]
    [InlineData("{\"access_token\":\"a\",\"id_token\":\"not-a-jwt\"}")]
    [InlineData("{\"access_token\":\"a\",\"id_token\":\"e30.!!!.sig\"}")]
    public async Task Google_WithoutAReadableIdToken_NamesNoAccount_AndStillGivesTheTokens(string answer)
    {
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer) });

        var tokens = await client.ExchangeCodeAsync(IntegrationProvider.Google, "code", "https://app.test/cb", "state-1", CancellationToken.None);

        tokens!.AccessToken.Should().Be("a");
        tokens.ProviderAccountId.Should().BeNull();
        tokens.ProviderAccountName.Should().BeNull();
    }

    [Fact]
    public async Task Slack_NamesTheTeam()
    {
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":true,\"access_token\":\"a\",\"team\":{\"id\":\"T1\",\"name\":\"Minh An Workspace\"}}"),
        });

        var tokens = await client.ExchangeCodeAsync(IntegrationProvider.Slack, "code", "https://app.test/cb", "state-1", CancellationToken.None);

        tokens!.ProviderAccountId.Should().Be("T1");
        tokens.ProviderAccountName.Should().Be("Minh An Workspace");
    }

    [Fact]
    public async Task ATokenEndpointThatRefuses_GivesNoTokens()
    {
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.BadRequest));

        (await client.ExchangeCodeAsync(IntegrationProvider.Google, "code", "https://app.test/cb", "state-1", CancellationToken.None))
            .Should().BeNull();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
