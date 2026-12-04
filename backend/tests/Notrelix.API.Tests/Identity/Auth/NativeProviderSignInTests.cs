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
    public InMemoryNativeFlowStore Flows { get; } = new();
    public StartSsoSignInCommand? LastSsoStart { get; set; }
    public StartOAuthLoginCommand? LastStart { get; set; }

    public NativeLoginContext? Native { get; set; } = new("desktop", NativeProviderSignInTests.Challenge, "flow-1");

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
                    .Callback<StartSsoSignInCommand, CancellationToken>((c, _) => LastSsoStart = c)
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

            services.RemoveAll<INativeFlowStore>();
            services.AddSingleton<INativeFlowStore>(Flows);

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

    private readonly NativeProviderHost _host;

    public NativeProviderSignInTests(NativeProviderHost host)
    {
        _host = host;
        _host.Native = new NativeLoginContext("desktop", Challenge, "flow-1");
        _host.LastStart = null;
        _host.LastSsoStart = null;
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

    /// <summary>The one-time code of <c>notrelix://auth/callback?code=...&amp;flow=...</c>; the flow id comes back with it.</summary>
    private static string CodeOf(string location, string flow = "flow-1")
    {
        location.Should().EndWith($"&flow={flow}");
        return Uri.UnescapeDataString(location["notrelix://auth/callback?code=".Length..location.IndexOf("&flow=", StringComparison.Ordinal)]);
    }

    private async Task<string> CallbackCodeAsync(string path = OAuthCallback)
    {
        using var client = Client();
        var response = await client.GetAsync(path);
        var location = response.Headers.Location!.OriginalString;
        location.Should().StartWith("notrelix://auth/callback?code=");
        return CodeOf(location);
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

        response.Headers.Location!.OriginalString.Should().Be("notrelix://auth/callback?error=identity.oauth.not-linked&flow=flow-1");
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
        var code = CodeOf(callback.Headers.Location!.OriginalString);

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

    // ---- the start: only the app asks, and the person confirms before any provider is contacted ----

    [Fact]
    public async Task APlainWebLinkWithClientInTheQuery_StaysAWebFlow()
    {
        using var client = Client();

        var response = await client.GetAsync(
            $"/api/v1/auth/oauth/github/start?client=desktop&codeChallenge={Challenge}&returnUri={Uri.EscapeDataString(NativeAuthHandoff.ReturnUri)}");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        SetCookies(response).Should().Contain(c => c.StartsWith("oauthBinding=", StringComparison.Ordinal));
        _host.LastStart!.Native.Should().BeNull("a link can never turn into a native flow");
    }

    [Fact]
    public async Task AGetWithTheNativeHeader_StaysAWebFlow()
    {
        using var client = Client();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/oauth/github/start");
        request.Headers.Add(NativeClientRequest.ClientHeader, "desktop");

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        _host.LastStart!.Native.Should().BeNull();
    }

    private static HttpRequestMessage NativeStart(string provider, object body, string? kind = "desktop")
    {
        var path = provider == "sso" ? "/api/v1/auth/sso/start" : $"/api/v1/auth/oauth/{provider}/start";
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (kind is not null)
            request.Headers.Add(NativeClientRequest.ClientHeader, kind);
        return request;
    }

    private async Task<string> StartedFlowIdAsync(HttpClient client, string provider = "github")
    {
        var response = await client.SendAsync(NativeStart(provider, new { codeChallenge = Challenge, returnUri = NativeAuthHandoff.ReturnUri }));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var url = body.GetProperty("authorizeUrl").GetString()!;
        url.Should().Contain("/api/v1/auth/native/flow/").And.NotContain("provider.example").And.NotContain(Challenge);
        var id = url[(url.LastIndexOf('/') + 1)..];
        body.GetProperty("flowId").GetString().Should().Be(id, "the app matches every callback to its flow by this id");
        return id;
    }

    [Fact]
    public async Task TheAppsStart_AnswersAConfirmationPage_NotAProviderAddress_AndSetsNoCookie()
    {
        using var client = Client();

        var response = await client.SendAsync(NativeStart("github", new { codeChallenge = Challenge, returnUri = NativeAuthHandoff.ReturnUri }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
        _host.LastStart.Should().BeNull("no provider flow exists before the person confirms");
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("authorizeUrl").GetString()
            .Should().StartWith("https://api.example/api/v1/auth/native/flow/");
    }

    [Theory]
    [InlineData("https://evil.example/cb")]
    [InlineData("notrelix://auth/callback/")]
    [InlineData("")]
    public async Task AReturnUriOffTheAllowlist_IsRefused(string returnUri)
    {
        using var client = Client();

        var response = await client.SendAsync(NativeStart("github", new { codeChallenge = Challenge, returnUri }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(NativeAuthErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task AStartWithoutTheClientHeader_IsRefused()
    {
        using var client = Client();

        var response = await client.SendAsync(NativeStart("github", new { codeChallenge = Challenge, returnUri = NativeAuthHandoff.ReturnUri }, kind: null));

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
        _host.LastStart.Should().BeNull();
    }

    // ---- the confirmation page ----

    private static (string Cookie, string Confirm) Proofs(HttpResponseMessage page, string html)
    {
        var cookie = SetCookies(page).Single(c => c.StartsWith("nativeFlow=", StringComparison.Ordinal));
        var confirm = System.Text.RegularExpressions.Regex.Match(html, "name=\"confirm\" value=\"([^\"]+)\"").Groups[1].Value;
        return (cookie.Split(';')[0], confirm);
    }

    private static HttpRequestMessage Form(string path, string confirm, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["confirm"] = confirm }),
        };
        if (cookie is not null)
            request.Headers.Add("Cookie", cookie);
        return request;
    }

    [Fact]
    public async Task TheConfirmationPage_AsksInVietnamese_SetsTheBrowserCookie_AndIsNeverFramed()
    {
        using var client = Client();
        var id = await StartedFlowIdAsync(client);

        var page = await client.GetAsync($"/api/v1/auth/native/flow/{id}");
        var html = await page.Content.ReadAsStringAsync();

        page.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("Đăng nhập vào ứng dụng Notrelix trên máy tính này?").And.Contain("Tiếp tục").And.Contain("Huỷ");
        var cookie = SetCookies(page).Single(c => c.StartsWith("nativeFlow=", StringComparison.Ordinal));
        cookie.Should().ContainEquivalentOf("httponly").And.ContainEquivalentOf("samesite=lax");
        page.Headers.GetValues("X-Frame-Options").Should().Contain("DENY");
        page.Headers.CacheControl!.NoStore.Should().BeTrue();
        _host.LastStart.Should().BeNull("showing the page contacts no provider");
    }

    [Fact]
    public async Task AFlowIdThatWasAlreadyShown_FailsTheSecondTime()
    {
        using var client = Client();
        var id = await StartedFlowIdAsync(client);
        (await client.GetAsync($"/api/v1/auth/native/flow/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var again = await client.GetAsync($"/api/v1/auth/native/flow/{id}");

        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        SetCookies(again).Should().BeEmpty();
    }

    [Fact]
    public async Task Continue_SetsTheBindingCookie_AndSendsTheBrowserToTheProviderAsANativeFlow()
    {
        using var client = Client();
        var id = await StartedFlowIdAsync(client);
        var page = await client.GetAsync($"/api/v1/auth/native/flow/{id}");
        var (cookie, confirm) = Proofs(page, await page.Content.ReadAsStringAsync());

        var response = await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", confirm, cookie));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.Host.Should().Be("provider.example");
        SetCookies(response).Should().Contain(c => c.StartsWith("oauthBinding=", StringComparison.Ordinal));
        _host.LastStart!.Native.Should().Be(new NativeLoginContext("desktop", Challenge, id), "the flow id travels with the sign-in to the callback");
        _host.LastStart.BrowserBinding.Should().Be(cookie["nativeFlow=".Length..], "the callback checks the binding of the browser that confirmed");
    }

    [Fact]
    public async Task Continue_AFlowIdIsUsedOnce()
    {
        using var client = Client();
        var id = await StartedFlowIdAsync(client);
        var page = await client.GetAsync($"/api/v1/auth/native/flow/{id}");
        var (cookie, confirm) = Proofs(page, await page.Content.ReadAsStringAsync());
        (await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", confirm, cookie))).StatusCode.Should().Be(HttpStatusCode.Redirect);

        var again = await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", confirm, cookie));

        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Continue_FromAnotherBrowser_IsRefused_AndBurnsTheFlow()
    {
        using var client = Client();
        var id = await StartedFlowIdAsync(client);
        var page = await client.GetAsync($"/api/v1/auth/native/flow/{id}");
        var (cookie, confirm) = Proofs(page, await page.Content.ReadAsStringAsync());

        using var anotherBrowser = Client();
        var noCookie = await anotherBrowser.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", confirm, cookie: null));
        var afterwards = await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", confirm, cookie));

        noCookie.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        afterwards.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _host.LastStart.Should().BeNull("no provider was ever contacted");
    }

    [Fact]
    public async Task Continue_WithAWrongFormSecret_IsRefused()
    {
        using var client = Client();
        var id = await StartedFlowIdAsync(client);
        var page = await client.GetAsync($"/api/v1/auth/native/flow/{id}");
        var (cookie, _) = Proofs(page, await page.Content.ReadAsStringAsync());

        var response = await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", "guess", cookie));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _host.LastStart.Should().BeNull();
    }

    [Fact]
    public async Task Cancel_EndsTheFlow_AndTheAppIsToldSo()
    {
        using var client = Client();
        var id = await StartedFlowIdAsync(client);
        var page = await client.GetAsync($"/api/v1/auth/native/flow/{id}");
        var (cookie, confirm) = Proofs(page, await page.Content.ReadAsStringAsync());

        var cancelled = await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/cancel", confirm, cookie));
        var afterwards = await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", confirm, cookie));

        cancelled.StatusCode.Should().Be(HttpStatusCode.Redirect);
        cancelled.Headers.Location!.OriginalString.Should().Be($"notrelix://auth/callback?error=identity.native.cancelled&flow={id}");
        afterwards.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _host.LastStart.Should().BeNull();
    }

    [Fact]
    public async Task ACompanySignIn_ContinuesIntoTheCompanyStart_WithTheSameBinding()
    {
        using var client = Client();
        var request = NativeStart("sso", new { email = "ha@minhan.vn", codeChallenge = Challenge, returnUri = NativeAuthHandoff.ReturnUri });
        var started = await client.SendAsync(request);
        var body = await started.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("authorizeUrl").GetString().Should().Contain("/api/v1/auth/native/flow/");
        var id = body.GetProperty("flowId").GetString()!;
        var page = await client.GetAsync($"/api/v1/auth/native/flow/{id}");
        var (cookie, confirm) = Proofs(page, await page.Content.ReadAsStringAsync());

        var response = await client.SendAsync(Form($"/api/v1/auth/native/flow/{id}/continue", confirm, cookie));

        response.Headers.Location!.Host.Should().Be("idp.example");
        SetCookies(response).Should().Contain(c => c.StartsWith("ssoBinding=", StringComparison.Ordinal));
        _host.LastSsoStart!.Native.Should().Be(new NativeLoginContext("desktop", Challenge, id));
        _host.LastSsoStart.Email.Should().Be("ha@minhan.vn");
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
        var code = CodeOf(response.Headers.Location.OriginalString);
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

        response.Headers.Location!.OriginalString.Should().Be("notrelix://auth/callback?error=identity.sso.not-provisioned&flow=flow-1");
    }
}
