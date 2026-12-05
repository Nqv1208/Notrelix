using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API.Tests.Contracts;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.Auth.Commands.Login;
using Notrelix.Application.Features.Identity.Auth.Commands.Logout;
using Notrelix.Application.Features.Identity.Auth.Commands.RefreshToken;
using Notrelix.Application.Features.Identity.Mfa.Commands.CompleteMfaChallenge;
using Notrelix.Infrastructure.Auth;
using Notrelix.Infrastructure.Auth.Csrf;

namespace Notrelix.API.Tests.Identity.Auth;

/// <summary>
/// The native client's token transport (header <c>X-Notrelix-Client: mobile</c>): tokens in the body and no
/// cookie; refresh by body; CSRF exempt only without a browser session cookie; and a browser (no header)
/// answered exactly as before. Handlers are mocked; the rotation and replay rules are the handler's and are
/// proven in RefreshTokenTests and MobileTokenTransportHttpFlowTests.
/// </summary>
public class MobileTokenTransportTests
{
    private const string LoginPath = "/api/v1/auth/login";
    private const string RefreshPath = "/api/v1/auth/refresh";
    private const string LogoutPath = "/api/v1/auth/logout";
    private const string MfaVerifyPath = "/api/v1/auth/mfa/verify";

    private static readonly DateTime AccessExpiry = new(2030, 1, 1, 1, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime RefreshExpiry = new(2030, 1, 31, 0, 0, 0, DateTimeKind.Utc);

    private static AuthResult Tokens() => new()
    {
        AccessToken = "access-1",
        RefreshToken = "refresh-1",
        ExpiresAt = AccessExpiry,
        RefreshTokenExpiresAt = RefreshExpiry,
        User = new UserDto { Id = Guid.NewGuid(), Email = "a@b.c", Name = "A" },
    };

    private sealed class MobileFactory : CsrfEnabledApiFactory
    {
        public Mock<IRequestHandler<RefreshTokenCommand, Result<AuthResult>>> Refresh { get; } = new();
        public Mock<IRequestHandler<LogoutCommand, Result>> Logout { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                Replace<LoginCommand, Result<AuthResult>>(services, Result<AuthResult>.Success(Tokens()));
                Replace<CompleteMfaChallengeCommand, Result<AuthResult>>(services, Result<AuthResult>.Success(Tokens()));

                Refresh.Setup(h => h.Handle(It.IsAny<RefreshTokenCommand>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result<AuthResult>.Success(Tokens()));
                services.RemoveAll<IRequestHandler<RefreshTokenCommand, Result<AuthResult>>>();
                services.AddScoped(_ => Refresh.Object);

                Logout.Setup(h => h.Handle(It.IsAny<LogoutCommand>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result.Success());
                services.RemoveAll<IRequestHandler<LogoutCommand, Result>>();
                services.AddScoped(_ => Logout.Object);
            });
        }

        private static void Replace<TRequest, TResponse>(IServiceCollection services, TResponse response)
            where TRequest : IRequest<TResponse>
        {
            var handler = new Mock<IRequestHandler<TRequest, TResponse>>();
            handler.Setup(h => h.Handle(It.IsAny<TRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(response);
            services.RemoveAll<IRequestHandler<TRequest, TResponse>>();
            services.AddScoped(_ => handler.Object);
        }
    }

    private static HttpRequestMessage Post(string path, object? body, bool mobile, string? cookie = null, string? bearer = null, string client = "mobile")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (mobile)
        {
            request.Headers.Add(NativeClientRequest.ClientHeader, client);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
            request.Headers.Add("X-Test-Auth", "true");
        }

        return request;
    }

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    [Fact]
    public async Task MobileLogin_ReturnsTheTokensInTheBody_SetsNoCookie_AndNeedsNoCsrf()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(LoginPath, new { email = "a@b.c", password = "x" }, mobile: true));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty("a native client carries tokens in the body, never in a cookie");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("accessToken").GetString().Should().Be("access-1");
        body.GetProperty("refreshToken").GetString().Should().Be("refresh-1");
        body.GetProperty("accessTokenExpiresAt").GetDateTime().Should().Be(AccessExpiry);
        body.GetProperty("refreshTokenExpiresAt").GetDateTime().Should().Be(RefreshExpiry);
    }

    [Fact]
    public async Task DesktopLogin_ReturnsTheTokensInTheBody_SetsNoCookie_AndNeedsNoCsrf()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(LoginPath, new { email = "a@b.c", password = "x" }, mobile: true, client: "desktop"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString().Should().Be("refresh-1");
    }

    [Fact]
    public async Task DesktopRefresh_ReadsTheBodyToken_AndSetsNoCookie()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(RefreshPath, new { refreshToken = "desk-token" }, mobile: true, client: "Desktop"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
        factory.Refresh.Verify(
            h => h.Handle(It.Is<RefreshTokenCommand>(c => c.RefreshToken == "desk-token"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UnknownClientKind_IsTreatedAsABrowser_AndRefusedWithoutCsrf()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(LoginPath, new { email = "a@b.c", password = "x" }, mobile: true, client: "toaster"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task BrowserLogin_WithoutTheHeader_StillSetsCookies_AndKeepsTokensOutOfTheBody()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();
        var csrf = (await (await client.GetAsync("/api/v1/auth/csrf")).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("token").GetString()!;

        var request = Post(LoginPath, new { email = "a@b.c", password = "x" }, mobile: false, cookie: $"csrf_token={csrf}");
        request.Headers.Add(CsrfProtector.HeaderName, csrf);
        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var cookies = SetCookies(response).ToList();
        cookies.Should().Contain(c => c.StartsWith("accessToken=access-1"));
        cookies.Should().Contain(c => c.StartsWith("refreshToken=refresh-1"));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        foreach (var name in new[] { "accessToken", "accessTokenExpiresAt", "refreshToken", "refreshTokenExpiresAt" })
        {
            body.TryGetProperty(name, out _).Should().BeFalse($"a browser answer never carries {name}");
        }
    }

    [Fact]
    public async Task BrowserLogin_WithoutTheHeaderAndWithoutCsrf_IsStillRefused()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(LoginPath, new { email = "a@b.c", password = "x" }, mobile: false));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("accessToken=stolen")]
    [InlineData("refreshToken=stolen")]
    public async Task MobileHeader_WithABrowserSessionCookie_IsStillCsrfChecked(string cookie)
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var login = await client.SendAsync(Post(LoginPath, new { email = "a@b.c", password = "x" }, mobile: true, cookie: cookie));
        var refresh = await client.SendAsync(Post(RefreshPath, new { refreshToken = "r" }, mobile: true, cookie: cookie));

        login.StatusCode.Should().Be(HttpStatusCode.Forbidden, "the header alone must not bypass CSRF for a cookie-relying request");
        refresh.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        factory.Refresh.Verify(h => h.Handle(It.IsAny<RefreshTokenCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task MobileRefresh_ReadsTheBodyToken_IgnoresTheCookie_AndReturnsRotatedTokensWithoutCookies()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(RefreshPath, new { refreshToken = "body-token" }, mobile: true));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
        factory.Refresh.Verify(
            h => h.Handle(It.Is<RefreshTokenCommand>(c => c.RefreshToken == "body-token"), It.IsAny<CancellationToken>()),
            Times.Once);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("refreshToken").GetString().Should().Be("refresh-1");
    }

    [Fact]
    public async Task MobileRefresh_WithoutABodyToken_Answers401AndRunsNoHandler()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var noBody = await client.SendAsync(Post(RefreshPath, body: null, mobile: true));
        var emptyBody = await client.SendAsync(Post(RefreshPath, new { }, mobile: true));

        noBody.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        emptyBody.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        factory.Refresh.Verify(h => h.Handle(It.IsAny<RefreshTokenCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task MobileRefresh_OfAReplayedToken_IsRefusedWith401()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();
        factory.Refresh.Setup(h => h.Handle(It.IsAny<RefreshTokenCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AuthResult>.Failure(new ApplicationError(
                "identity.auth.invalid-refresh-token", "Refresh token is invalid or expired", ApplicationErrorType.Authentication)));

        var response = await client.SendAsync(Post(RefreshPath, new { refreshToken = "already-rotated" }, mobile: true));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        SetCookies(response).Should().BeEmpty();
    }

    [Fact]
    public async Task BrowserRefresh_StillReadsTheCookie_AndRotatesCookies()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();
        var csrf = (await (await client.GetAsync("/api/v1/auth/csrf")).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("token").GetString()!;

        // A body token is ignored for a browser: only the cookie names its session.
        var request = Post(RefreshPath, new { refreshToken = "body-token" }, mobile: false,
            cookie: $"csrf_token={csrf}; refreshToken=cookie-token");
        request.Headers.Add(CsrfProtector.HeaderName, csrf);
        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().Contain(c => c.StartsWith("refreshToken=refresh-1"));
        factory.Refresh.Verify(
            h => h.Handle(It.Is<RefreshTokenCommand>(c => c.RefreshToken == "cookie-token"), It.IsAny<CancellationToken>()),
            Times.Once);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("refreshToken", out _).Should().BeFalse();
    }

    [Fact]
    public async Task MobileMfaVerify_ReturnsTheTokensInTheBody_WithoutCookies()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(MfaVerifyPath, new { challengeToken = "c", code = "123456" }, mobile: true));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString().Should().Be("access-1");
    }

    [Fact]
    public async Task MobileLogout_WithBearer_NeedsNoCsrf_RevokesByBodyToken_AndTouchesNoCookie()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Post(LogoutPath, new { refreshToken = "r-1" }, mobile: true, bearer: "access-jwt"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().BeEmpty();
        factory.Logout.Verify(
            h => h.Handle(
                It.Is<LogoutCommand>(c => c.RefreshToken == "r-1" && c.AccessToken == "access-jwt"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task BrowserLogout_WithoutBody_StillClearsCookies()
    {
        await using var factory = new MobileFactory();
        using var client = factory.CreateClient();
        var request = Post(LogoutPath, body: null, mobile: false, bearer: "x");

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookies(response).Should().Contain(c => c.StartsWith("accessToken=;")).And.Contain(c => c.StartsWith("refreshToken=;"));
    }

    [Fact]
    public void Classifier_MobileHeaderWithoutSessionCookie_IsExempt_ButNotWithOne_OrWithAnotherValue()
    {
        var classifier = new CsrfApplicabilityClassifier();

        classifier.IsBrowserCsrfApplicable(Request("mobile", cookie: null)).Should().BeFalse();
        classifier.IsBrowserCsrfApplicable(Request("Mobile", cookie: "csrf_token=x")).Should().BeFalse(
            "the CSRF cookie itself is not a session credential");
        classifier.IsBrowserCsrfApplicable(Request("mobile", cookie: "accessToken=a")).Should().BeTrue();
        classifier.IsBrowserCsrfApplicable(Request("mobile", cookie: "refreshToken=a")).Should().BeTrue();
        classifier.IsBrowserCsrfApplicable(Request("desktop", cookie: null)).Should().BeFalse();
        classifier.IsBrowserCsrfApplicable(Request("desktop", cookie: "refreshToken=a")).Should().BeTrue();
        classifier.IsBrowserCsrfApplicable(Request("web", cookie: null)).Should().BeTrue();
        classifier.IsBrowserCsrfApplicable(Request(null, cookie: null)).Should().BeTrue();

        static HttpRequest Request(string? client, string? cookie)
        {
            var context = new DefaultHttpContext();
            context.Request.Method = "POST";
            if (client is not null) context.Request.Headers[NativeClientRequest.ClientHeader] = client;
            if (cookie is not null) context.Request.Headers.Cookie = cookie;
            return context.Request;
        }
    }

    [Theory]
    [InlineData("Quynh's iPhone 17 Pro", "Quynh's iPhone 17 Pro")]
    [InlineData("  Pixel   9 \t Pro  ", "Pixel 9 Pro")]
    [InlineData("Phone\r\nSet-Cookie: x=1", "Phone Set-Cookie: x=1")]
    [InlineData("a\u0000b‮c", "abc")]
    [InlineData("   ", null)]
    [InlineData("\u0007\u0008", null)]
    [InlineData(null, null)]
    public void DeviceName_IsSanitized(string? raw, string? expected) =>
        NativeClientRequest.SanitizeDeviceName(raw).Should().Be(expected);

    [Fact]
    public void DeviceName_IsCappedWithoutSplittingASurrogatePair()
    {
        var capped = NativeClientRequest.SanitizeDeviceName(new string('a', 200));
        capped.Should().HaveLength(NativeClientRequest.DeviceNameMaxLength);

        var emoji = NativeClientRequest.SanitizeDeviceName(new string('a', 63) + "\U0001F4F1\U0001F4F1");
        emoji.Should().Be(new string('a', 63));
    }
}
