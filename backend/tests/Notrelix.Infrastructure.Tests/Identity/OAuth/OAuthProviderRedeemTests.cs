using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Domain.Identity.OAuth;
using Notrelix.Infrastructure.Identity.OAuth;

namespace Notrelix.Infrastructure.Tests.Identity.OAuth;

/// <summary>
/// The whole code exchange against a provider double that serves a signed ID token and its keys:
/// what a person gets back from Google or Microsoft, not just the request that was sent.
/// </summary>
public class OAuthProviderRedeemTests
{
    private const string ClientId = "client-1";
    private const string Nonce = "nonce-1";
    private const string TenantId = "9188040d-6c67-4c5b-b112-36a304b66dad";
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly RSA Key = RSA.Create(2048);

    [Fact]
    public async Task Google_TheSignedIdToken_GivesTheVerifiedProfile()
    {
        var token = Signed(new Dictionary<string, object?>
        {
            ["iss"] = "https://accounts.google.com",
            ["azp"] = ClientId,
            ["aud"] = ClientId,
            ["sub"] = "110169484474386276334",
            ["email"] = "person@example.com",
            ["email_verified"] = true,
            ["name"] = "Person One",
            ["picture"] = "https://lh3.example/p.png",
            ["nonce"] = Nonce,
            ["at_hash"] = "abc",
            ["iat"] = Now.AddSeconds(-5).ToUnixTimeSeconds(),
            ["exp"] = Now.AddHours(1).ToUnixTimeSeconds(),
        });

        var profile = await ClientFor(OAuthProvider.Google, new ProviderDouble(token)).RedeemCodeAsync(
            OAuthProvider.Google, Redemption(), CancellationToken.None);

        profile.Subject.Should().Be("110169484474386276334");
        profile.Email.Should().Be("person@example.com");
        profile.EmailVerified.Should().BeTrue();
        profile.Name.Should().Be("Person One");
    }

    [Fact]
    public async Task Microsoft_TheSignedIdToken_GivesAProfileWhoseEmailIsNotVerified()
    {
        var token = Signed(new Dictionary<string, object?>
        {
            ["iss"] = $"https://login.microsoftonline.com/{TenantId}/v2.0",
            ["tid"] = TenantId,
            ["aud"] = ClientId,
            ["sub"] = "AAAAAAAAAAAAAAAAAAAAAIk0j6iTaHD8c0MgyI8VKhg",
            ["nonce"] = Nonce,
            ["iat"] = Now.AddSeconds(-5).ToUnixTimeSeconds(),
            ["exp"] = Now.AddHours(1).ToUnixTimeSeconds(),
        });

        var profile = await ClientFor(OAuthProvider.Microsoft, new ProviderDouble(token) { UserInfoSubject = "AAAAAAAAAAAAAAAAAAAAAIk0j6iTaHD8c0MgyI8VKhg" }).RedeemCodeAsync(
            OAuthProvider.Microsoft, Redemption(), CancellationToken.None);

        profile.Subject.Should().Be("AAAAAAAAAAAAAAAAAAAAAIk0j6iTaHD8c0MgyI8VKhg");
        // Microsoft carries no verified-email claim, so it never counts as one.
        profile.EmailVerified.Should().BeFalse();
    }

    [Fact]
    public async Task Microsoft_AUserInfoAnswerAboutAnotherPerson_IsRefused()
    {
        var token = Signed(new Dictionary<string, object?>
        {
            ["iss"] = $"https://login.microsoftonline.com/{TenantId}/v2.0",
            ["tid"] = TenantId,
            ["aud"] = ClientId,
            ["sub"] = "subject-a",
            ["nonce"] = Nonce,
            ["iat"] = Now.AddSeconds(-5).ToUnixTimeSeconds(),
            ["exp"] = Now.AddHours(1).ToUnixTimeSeconds(),
        });
        var double_ = new ProviderDouble(token) { UserInfoSubject = "subject-b" };

        await ClientFor(OAuthProvider.Microsoft, double_)
            .Invoking(c => c.RedeemCodeAsync(OAuthProvider.Microsoft, Redemption(), CancellationToken.None))
            .Should().ThrowAsync<OidcIdTokenException>().WithMessage("user info subject mismatch");
    }

    private static OAuthCodeRedemptionRequest Redemption() =>
        new("code-1", "verifier-1", Nonce, "http://app.test/callback");

    private static OAuthProviderClient ClientFor(OAuthProvider provider, ProviderDouble handler)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new OAuthOptions
        {
            Providers =
            {
                [provider.ToString()] = new OAuthProviderConfig
                {
                    Enabled = true,
                    ClientId = ClientId,
                    ClientSecret = "secret-1",
                    AuthorizationEndpoint = "http://provider.test/authorize",
                    TokenEndpoint = "http://provider.test/token",
                    UserInfoEndpoint = "http://provider.test/userinfo",
                    JwksUri = $"http://provider.test/{provider}/keys",
                    Issuer = provider == OAuthProvider.Microsoft
                        ? "https://login.microsoftonline.com/{tenantid}/v2.0"
                        : "https://accounts.google.com",
                    RedirectUri = "http://app.test/callback",
                    Scopes = ["openid", "email", "profile"],
                },
            },
        });
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(c => c.UtcNow).Returns(Now);
        return new OAuthProviderClient(options, new HttpClient(handler), clock.Object);
    }

    private static string Signed(Dictionary<string, object?> claims)
    {
        var signingInput = $"{B64("{\"alg\":\"RS256\",\"kid\":\"k1\",\"typ\":\"JWT\"}")}.{B64(JsonSerializer.Serialize(claims))}";
        var signature = Key.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{signingInput}.{Base64Url(signature)}";
    }

    private static string B64(string json) => Base64Url(Encoding.UTF8.GetBytes(json));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class ProviderDouble(string idToken) : HttpMessageHandler
    {
        public string UserInfoSubject { get; init; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/token", StringComparison.Ordinal))
                return Json($$"""{"access_token":"at-1","token_type":"Bearer","expires_in":3599,"id_token":"{{idToken}}"}""");

            if (path.EndsWith("/keys", StringComparison.Ordinal))
            {
                var p = Key.ExportParameters(false);
                return Json($$"""{"keys":[{"kty":"RSA","use":"sig","alg":"RS256","kid":"k1","n":"{{Base64Url(p.Modulus!)}}","e":"{{Base64Url(p.Exponent!)}}"}]}""");
            }

            if (path.EndsWith("/userinfo", StringComparison.Ordinal))
                return Json($$"""{"sub":"{{UserInfoSubject}}","name":"Person Two"}""");

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }

        private static Task<HttpResponseMessage> Json(string body) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
    }
}
