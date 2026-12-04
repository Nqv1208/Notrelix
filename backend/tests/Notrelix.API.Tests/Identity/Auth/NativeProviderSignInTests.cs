using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API.Tests.Contracts;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.OAuth.Abstractions;
using Notrelix.Application.Features.Identity.OAuth.Commands.CompleteOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.Commands.StartOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Application.Features.Identity.Sso;
using Notrelix.Application.Features.Identity.Sso.Commands.CompleteSsoSignIn;
using Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn;
using Notrelix.Domain.Identity.OAuth;
using Notrelix.Infrastructure.Auth;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.API.Tests.Identity.Auth;

/// <summary>
/// A native app (desktop, mobile) signs in with a provider or company SSO through the system browser: the start takes only
/// the registered return address and a PKCE challenge, the callback sets no cookie and hands a one-time code to the app, and
/// the exchange gives the app what a native password sign-in answers. Every wrong exchange is refused and burns the code.
/// </summary>
public sealed class NativeProviderHost : CsrfEnabledApiFactory
{
    public Result<AuthResult> OAuthOutcome { get; set; } = Result<AuthResult>.Failure("not set");
    public Result<SsoSignInResult> SsoOutcome { get; set; } = Result<SsoSignInResult>.Failure("not set");
    public InMemoryNativeAuthCodeStore Codes { get; } = new();
    public StartOAuthLoginCommand? LastStart { get; private set; }

    public NativeLoginContext? Native { get; set; } = new("desktop", NativeProviderSignInTests.Challenge);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRequestHandler<CompleteOAuthLoginCommand, Result<AuthResult>>>();
            services.AddScoped<IRequestHandler<CompleteOAuthLoginCommand, Result<AuthResult>>>(_ =>
            {
                var handler = new Mock<IRequestHandler<CompleteOAuthLoginCommand, Result<AuthResult>>>();
                handler.Setup(h => h.Handle(It.IsAny<CompleteOAuthLoginCommand>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(() => OAuthOutcome);
                return handler.Object;
            });

            services.RemoveAll<IRequestHandler<StartOAuthLoginCommand, Result<OAuthLoginStartResult>>>();
            services.AddScoped<IRequestHandler<StartOAuthLoginCommand, Result<OAuthLoginStartResult>>>(_ =>
            {
                var handler = new Mock<IRequestHandler<StartOAuthLoginCommand, Result<OAuthLoginStartResult>>>();
                handler.Setup(h => h.Handle(It.IsAny<StartOAuthLoginCommand>(), It.IsAny<CancellationToken>()))
                    .Callback<StartOAuthLoginCommand, CancellationToken>((c, _) => LastStart = c)
                    .ReturnsAsync(Result<OAuthLoginStartResult>.Success(new OAuthLoginStartResult("https://provider.example/authorize?state=s")));
                return handler.Object;
            });

            services.RemoveAll<IRequestHandler<CompleteSsoSignInCommand, Result<SsoSignInResult>>>();
            services.AddScoped<IRequestHandler<CompleteSsoSignInCommand, Result<SsoSignInResult>>>(_ =>
            {
                var handler = new Mock<IRequestHandler<CompleteSsoSignInCommand, Result<SsoSignInResult>>>();
                handler.Setup(h => h.Handle(It.IsAny<CompleteSsoSignInCommand>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(() => SsoOutcome);
                return handler.Object;
            });

            services.RemoveAll<IRequestHandler<StartSsoSignInCommand, Result<SsoStartResult>>>();
            services.AddScoped<IRequestHandler<StartSsoSignInCommand, Result<SsoStartResult>>>(_ =>
            {
                var handler = new Mock<IRequestHandler<StartSsoSignInCommand, Result<SsoStartResult>>>();
                handler.Setup(h => h.Handle(It.IsAny<StartSsoSignInCommand>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result<SsoStartResult>.Success(new SsoStartResult("https://idp.example/authorize")));
                return handler.Object;
            });

            services.RemoveAll<IOAuthStateStore>();
            services.AddScoped<IOAuthStateStore>(_ =>
            {
                var store = new Mock<IOAuthStateStore>();
                store.Setup(s => s.PeekAsync("s", It.IsAny<CancellationToken>()))
                    .ReturnsAsync(() => new OAuthLoginState(
                        "s", "nonce", "verifier", OAuthProvider.GitHub, null, DateTimeOffset.UtcNow.AddMinutes(10), Native: Native));
                return store.Object;
            });

            services.RemoveAll<ISsoStateStore>();
            services.AddScoped<ISsoStateStore>(_ =>
            {
                var store = new Mock<ISsoStateStore>();
                store.Setup(s => s.PeekAsync("s", It.IsAny<CancellationToken>()))
                    .ReturnsAsync(() => new SsoLoginState(
                        "s", Guid.NewGuid(), "a@b.c", "n", "v", "https://api/cb", null, "https://idp", string.Empty,
                        DateTimeOffset.UtcNow.AddMinutes(10), Native));
                return store.Object;
            });

            services.RemoveAll<INativeAuthCodeStore>();
            services.AddSingleton<INativeAuthCodeStore>(Codes);
        });
    }
}

public class NativeProviderSignInTests : IClassFixture<NativeProviderHost>
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk-abc";
    internal static readonly string Challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private const string OAuthCallback = "/api/v1/auth/oauth/github/callback?code=c&state=s";
    private const string SsoCallback = "/api/v1/auth/sso/callback?code=c&state=s";
    private const string Exchange = "/api/v1/auth/native/exchange";
    private static readonly string StartQuery = $"client=desktop&codeChallenge={Challenge}&returnUri={Uri.EscapeDataString(NativeAuthHandoff.ReturnUri)}";

    private readonly NativeProviderHost _host;

    public NativeProviderSignInTests(NativeProviderHost host)
    {
        _host = host;
        _host.Native = new NativeLoginContext("desktop", Challenge);
        _host.OAuthOutcome = Result<AuthResult>.Success(new AuthResult
        {
            AccessToken = "access-1",
            RefreshToken = "refresh-1",
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            RefreshTokenExpiresAt = DateTime.UtcNow.AddDays(30),
            User = new UserDto { Id = Guid.NewGuid(), Email = "a@b.c", Name = "A" },
        });
    }

    private HttpClient Client() =>
        _host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://api.example") });

    private static string[] SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToArray() : [];

    private static HttpRequestMessage ExchangeRequest(string code, string verifier = Verifier, string? kind = "desktop")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Exchange) { Content = JsonContent.Create(new { code, codeVerifier = verifier }) };
        if (kind is not null)
            request.Headers.Add(NativeClientRequest.ClientHeader, kind);
        return request;
    }

    private async Task<string> CallbackCodeAsync(string path = OAuthCallback)
    {
        using var client = Client();
        var response = await client.GetAsync(path);
        var location = response.Headers.Location!.OriginalString;
        location.Should().StartWith("notrelix://auth/callback?code=");
        return Uri.UnescapeDataString(location["notrelix://auth/callback?code=".Length..]);
    }

    [Fact]
    public async Task ANativeCallback_SetsNoCookie_AndHandsTheAppAOneTimeCode()
    {
        using var client = Client();

        var response = await client.GetAsync(OAuthCallback);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().StartWith("notrelix://auth/callback?code=");
        SetCookies(response).Where(c => !c.StartsWith("oauthBinding=", StringComparison.Ordinal)).Should().BeEmpty();
        response.Headers.Location.OriginalString.Should().NotContain("access-1", "no token ever travels in the address");
    }

    [Fact]
    public async Task ANativeCallbackThatFailed_RedirectsToTheAppWithTheErrorCode_AndNoCookie()
    {
        _host.OAuthOutcome = Result<AuthResult>.Failure(new ApplicationError(
            "identity.oauth.not-linked", "details that must never reach the app", ApplicationErrorType.Authentication));
        using var client = Client();

        var response = await client.GetAsync(OAuthCallback);

        response.Headers.Location!.OriginalString.Should().Be("notrelix://auth/callback?error=identity.oauth.not-linked");
        SetCookies(response).Where(c => !c.StartsWith("oauthBinding=", StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public async Task ANativeCallbackWithAnMfaStep_SetsNoChallengeCookie_AndTheExchangeAnswersTheChallengeInTheBody()
    {
        _host.OAuthOutcome = Result<AuthResult>.Success(new AuthResult
        {
            MfaRequired = true,
            MfaChallengeToken = "challenge-1",
            MfaMethod = "AuthenticatorApp",
            MfaExpiresAt = DateTime.UtcNow.AddMinutes(5),
        });
        using var client = Client();
        var callback = await client.GetAsync(OAuthCallback);
        SetCookies(callback).Should().NotContain(c => c.StartsWith("mfaChallenge=", StringComparison.Ordinal));
        var code = Uri.UnescapeDataString(callback.Headers.Location!.OriginalString["notrelix://auth/callback?code=".Length..]);

        var response = await client.SendAsync(ExchangeRequest(code));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("mfaRequired").GetBoolean().Should().BeTrue();
        body.GetProperty("mfaChallengeToken").GetString().Should().Be("challenge-1");
        SetCookies(response).Should().BeEmpty();
    }

    [Fact]
    public async Task TheExchange_GivesWhatANativePasswordSignInGives_AndSetsNoCookie()
    {
        var code = await CallbackCodeAsync();
        using var client = Client();

        var response = await client.SendAsync(ExchangeRequest(code));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("accessToken").GetString().Should().Be("access-1");
        body.GetProperty("refreshToken").GetString().Should().Be("refresh-1");
    }

    [Fact]
    public async Task AWrongVerifier_Is401_AndTheCodeIsBurned()
    {
        var code = await CallbackCodeAsync();
        using var client = Client();

        var wrong = await client.SendAsync(ExchangeRequest(code, verifier: new string('x', 43)));
        var retry = await client.SendAsync(ExchangeRequest(code));

        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await wrong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.VerifierInvalid);
        retry.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.CodeInvalid);
    }

    [Fact]
    public async Task AReusedCode_Is401()
    {
        var code = await CallbackCodeAsync();
        using var client = Client();
        (await client.SendAsync(ExchangeRequest(code))).StatusCode.Should().Be(HttpStatusCode.OK);

        var again = await client.SendAsync(ExchangeRequest(code));

        again.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.CodeInvalid);
    }

    [Fact]
    public async Task AnExpiredCode_Is401()
    {
        var code = await CallbackCodeAsync();
        _host.Codes.Expire(code);
        using var client = Client();

        var response = await client.SendAsync(ExchangeRequest(code));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.CodeInvalid);
    }

    [Fact]
    public async Task AnotherClientKind_Is401_AndTheCodeIsBurned()
    {
        var code = await CallbackCodeAsync();
        using var client = Client();

        var wrong = await client.SendAsync(ExchangeRequest(code, kind: "mobile"));
        var retry = await client.SendAsync(ExchangeRequest(code, kind: "desktop"));

        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await wrong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.ClientMismatch);
        retry.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AnExchangeWithoutTheClientHeader_Is400()
    {
        var code = await CallbackCodeAsync();
        using var client = Client();

        var response = await client.SendAsync(ExchangeRequest(code, kind: null));

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("https://evil.example/cb")]
    [InlineData("notrelix://auth/callback/")]
    [InlineData("notrelix://other")]
    [InlineData("")]
    public async Task AReturnUriOffTheAllowlist_IsRefused_AndNoProviderIsContacted(string returnUri)
    {
        using var client = Client();

        var response = await client.GetAsync(
            $"/api/v1/auth/oauth/github/start?client=desktop&codeChallenge={Challenge}&returnUri={Uri.EscapeDataString(returnUri)}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Headers.Location.Should().BeNull();
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task ANativeStartWithoutAValidChallenge_IsRefused()
    {
        using var client = Client();

        var response = await client.GetAsync(
            $"/api/v1/auth/oauth/github/start?client=desktop&codeChallenge=short&returnUri={Uri.EscapeDataString(NativeAuthHandoff.ReturnUri)}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ANativeStart_RedirectsToTheProvider_SetsNoBindingCookie_AndCarriesTheChallengeToTheState()
    {
        using var client = Client();

        var response = await client.GetAsync($"/api/v1/auth/oauth/github/start?{StartQuery}");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.Host.Should().Be("provider.example");
        SetCookies(response).Should().BeEmpty();
        _host.LastStart!.Native.Should().Be(new NativeLoginContext("desktop", Challenge));
        _host.LastStart.BrowserBinding.Should().BeNull();
    }

    [Fact]
    public async Task ABrowserStart_IsUnchanged_ItSetsTheBindingCookie()
    {
        using var client = Client();

        var response = await client.GetAsync("/api/v1/auth/oauth/github/start");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        SetCookies(response).Should().Contain(c => c.StartsWith("oauthBinding=", StringComparison.Ordinal));
        _host.LastStart!.Native.Should().BeNull();
    }

    [Fact]
    public async Task ANativeHeaderStart_IsTreatedLikeTheQuery()
    {
        using var client = Client();
        var request = new HttpRequestMessage(HttpMethod.Get,
            $"/api/v1/auth/oauth/github/start?codeChallenge={Challenge}&returnUri={Uri.EscapeDataString(NativeAuthHandoff.ReturnUri)}");
        request.Headers.Add(NativeClientRequest.ClientHeader, "mobile");

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        _host.LastStart!.Native!.Kind.Should().Be("mobile");
    }

    [Fact]
    public async Task TheSsoStart_RefusesAReturnUriOffTheAllowlist()
    {
        using var client = Client();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/sso/start")
        {
            Content = JsonContent.Create(new { email = "a@b.c", codeChallenge = Challenge, returnUri = "https://evil.example/cb" }),
        };
        request.Headers.Add(NativeClientRequest.ClientHeader, "desktop");

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task TheSsoStart_ForANativeApp_SetsNoBindingCookie()
    {
        using var client = Client();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/sso/start")
        {
            Content = JsonContent.Create(new { email = "a@b.c", codeChallenge = Challenge, returnUri = NativeAuthHandoff.ReturnUri }),
        };
        request.Headers.Add(NativeClientRequest.ClientHeader, "desktop");

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
    }

    [Fact]
    public async Task ANativeSsoCallback_SetsNoCookie_AndHandsTheAppAOneTimeCode()
    {
        _host.SsoOutcome = Result<SsoSignInResult>.Success(new SsoSignInResult(
            new AuthResult { AccessToken = "sso-access", RefreshToken = "sso-refresh", ExpiresAt = DateTime.UtcNow.AddHours(1) }, null));
        using var client = Client();

        var response = await client.GetAsync(SsoCallback);

        response.Headers.Location!.OriginalString.Should().StartWith("notrelix://auth/callback?code=");
        SetCookies(response).Where(c => !c.StartsWith("ssoBinding=", StringComparison.Ordinal)).Should().BeEmpty();
        var code = Uri.UnescapeDataString(response.Headers.Location.OriginalString["notrelix://auth/callback?code=".Length..]);
        var exchanged = await client.SendAsync(ExchangeRequest(code));
        (await exchanged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString().Should().Be("sso-access");
    }

    [Fact]
    public async Task ANativeSsoCallbackThatFailed_RedirectsToTheAppWithTheErrorCode()
    {
        _host.SsoOutcome = Result<SsoSignInResult>.Failure(new ApplicationError(
            "identity.sso.not-provisioned", "x", ApplicationErrorType.Authentication));
        using var client = Client();

        var response = await client.GetAsync(SsoCallback);

        response.Headers.Location!.OriginalString.Should().Be("notrelix://auth/callback?error=identity.sso.not-provisioned");
    }
}
