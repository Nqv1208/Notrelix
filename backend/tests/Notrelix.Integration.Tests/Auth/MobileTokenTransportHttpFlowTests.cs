using Notrelix.Testing.Core;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Auth;

/// <summary>
/// The native client's token transport over the real HTTP production graph (PostgreSQL + Redis, CSRF on):
/// tokens in the body and no cookie, bearer on a normal endpoint, refresh by body with the same rotation, a
/// replayed token ending the session for both holders, sign-out by bearer, the session row recording the
/// client kind and device, and the browser (no header) unchanged.
/// </summary>
[Collection("Cache")]
[Trait("Category", "Integration")]
public sealed class MobileTokenTransportHttpFlowTests : IAsyncLifetime
{
    private const string Password = "Correct-Horse-9!";
    private const string AliceEmail = "alice-mobile@example.com";
    private const string BobEmail = "bob-mobile@example.com";

    private readonly CacheTestContainer _fixture;
    private User _alice = null!;
    private User _bob = null!;

    public MobileTokenTransportHttpFlowTests(CacheTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();

        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(Password);

        var now = DateTimeOffset.UtcNow;
        _alice = User.Create(AliceEmail, "Alice", hash, now, hasPasswordCredential: true);
        _bob = User.Create(BobEmail, "Bob", hash, now, hasPasswordCredential: true);

        await using var context = CreateSystemContext();
        context.Users.AddRange(_alice, _bob);
        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private ApplicationDbContext CreateSystemContext()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return _fixture.CreatePostgresOwnerContext(tenant);
    }

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.SetMinimumLevel(LogLevel.Warning);
            });
            builder.UseEnvironment("Testing");

            foreach (var (rateLimitKey, rateLimitValue) in RateLimitTestSettings.Generous)
            {
                builder.UseSetting(rateLimitKey, rateLimitValue);
            }

            var keysPath = Path.Combine(Path.GetTempPath(), "notrelix-mobile-http-keys", Guid.NewGuid().ToString("N"));
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:NotrelixDb"] = _fixture.PostgresConnectionString,
                ["ConnectionStrings:NotrelixWorkerDb"] = _fixture.PostgresWorkerConnectionString,
                ["ConnectionStrings:Redis"] = _fixture.RedisConnectionString,
                ["JwtSettings:SecretKey"] = "mobile-http-test-signing-key-ThisIsNotASecret-0123456789",
                ["JwtSettings:Issuer"] = "https://notrelix.test",
                ["JwtSettings:Audience"] = "notrelix-api",
                ["Cors:AllowedOrigins:0"] = "https://app.notrelix.test",
                ["Frontend:AppBaseUrl"] = "https://app.notrelix.test",
                ["Rls:Enabled"] = "true",
                ["Rls:SetSessionContext"] = "true",
                ["Smtp:Enabled"] = "true",
                ["Smtp:Host"] = "localhost",
                ["Smtp:Port"] = "587",
                ["Smtp:FromEmail"] = "graph@notrelix.test",
                ["DataProtection:PersistKeys"] = "true",
                ["DataProtection:KeysPath"] = keysPath,
                ["Messaging:Transport"] = "InMemory",
                ["Billing:Mode"] = "Database",
                ["Storage:Mode"] = "Local",
                ["Security:Csrf:Enabled"] = "true",
                // The accepted product defaults (10 / 50 per 15 min) are asserted separately; keep the
                // rest of the suite far from the IP limit.
                ["ForwardedHeaders:Enabled"] = "true",
                ["ForwardedHeaders:KnownProxies:0"] = "127.0.0.1",
            };
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });

    private static HttpClient NoCookieClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private static HttpRequestMessage Mobile(HttpMethod method, string path, object? body = null, string? bearer = null, string? device = null, string client = "mobile")
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Notrelix-Client", client);
        if (device is not null) request.Headers.Add("X-Notrelix-Device", device);
        if (bearer is not null) request.Headers.Authorization = new("Bearer", bearer);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static async Task<(string Access, string Refresh)> MobileLoginAsync(HttpClient client, string email, string? device = null)
    {
        var response = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/login", new { email, password = Password }, device: device));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        SetCookies(response).Should().BeEmpty();
        var json = await JsonAsync(response);
        return (json.GetProperty("accessToken").GetString()!, json.GetProperty("refreshToken").GetString()!);
    }

    private static async Task<HttpStatusCode> MeAsync(HttpClient client, string bearer)
        => (await client.SendAsync(Mobile(HttpMethod.Get, "/api/v1/auth/me", bearer: bearer))).StatusCode;

    [Fact]
    public async Task MobileSignIn_ReturnsBodyTokens_NoCookie_RecordsTheClientKindAndDevice_AndTheBearerAuthorizes()
    {
        using var factory = CreateFactory();
        using var client = NoCookieClient(factory);

        var response = await client.SendAsync(Mobile(
            HttpMethod.Post, "/api/v1/auth/login", new { email = AliceEmail, password = Password },
            device: "  Vinh's   iPhone\t17 Pro "));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        SetCookies(response).Should().BeEmpty("no session, refresh or CSRF cookie for a native client");
        var json = await JsonAsync(response);
        var access = json.GetProperty("accessToken").GetString()!;
        json.GetProperty("refreshToken").GetString().Should().NotBeNullOrWhiteSpace();
        json.GetProperty("accessTokenExpiresAt").GetDateTime().Should().BeAfter(DateTime.UtcNow);
        json.GetProperty("refreshTokenExpiresAt").GetDateTime().Should().BeAfter(DateTime.UtcNow.AddDays(29));

        await using var context = CreateSystemContext();
        var session = await context.Sessions.AsNoTracking().SingleAsync(s => s.UserId == _alice.Id);
        session.ClientKind.Should().Be("mobile");
        session.DeviceName.Should().Be("Vinh's iPhone 17 Pro");

        (await MeAsync(client, access)).Should().Be(HttpStatusCode.OK, "the same validation as the cookie path, from the header");
        (await MeAsync(client, access + "x")).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DesktopSignIn_RecordsTheClientKind_AndAReplayedRefreshTokenEndsTheSession()
    {
        using var factory = CreateFactory();
        using var client = NoCookieClient(factory);

        var login = await client.SendAsync(Mobile(
            HttpMethod.Post, "/api/v1/auth/login", new { email = AliceEmail, password = Password }, device: "Vinh's MacBook", client: "desktop"));
        login.StatusCode.Should().Be(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());
        SetCookies(login).Should().BeEmpty();
        var json = await JsonAsync(login);
        var refresh = json.GetProperty("refreshToken").GetString()!;

        await using (var context = CreateSystemContext())
        {
            var session = await context.Sessions.AsNoTracking().SingleAsync(s => s.UserId == _alice.Id);
            session.ClientKind.Should().Be("desktop");
            session.DeviceName.Should().Be("Vinh's MacBook");
        }

        var first = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = refresh }, client: "desktop"));
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        var newRefresh = (await JsonAsync(first)).GetProperty("refreshToken").GetString()!;

        await Task.Delay(TimeSpan.FromSeconds(11));
        (await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = refresh }, client: "desktop")))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = newRefresh }, client: "desktop")))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the replay ended the session for the holder too");
    }

    [Fact]
    public async Task BrowserSignIn_WithoutTheHeader_IsUnchanged_CookiesAndCsrfStillRequired()
    {
        using var factory = CreateFactory();
        using var client = NoCookieClient(factory);

        var refused = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = AliceEmail, password = Password });
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, "no header and no CSRF pair is a browser request without proof");

        var csrf = (await JsonAsync(await client.GetAsync("/api/v1/auth/csrf"))).GetProperty("token").GetString()!;
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email = AliceEmail, password = Password }),
        };
        request.Headers.Add("Cookie", $"csrf_token={csrf}");
        request.Headers.Add("X-CSRF-Token", csrf);
        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var cookies = SetCookies(response).ToList();
        cookies.Should().Contain(c => c.StartsWith("accessToken=")).And.Contain(c => c.StartsWith("refreshToken="));
        var json = await JsonAsync(response);
        json.TryGetProperty("accessToken", out _).Should().BeFalse();
        json.TryGetProperty("refreshToken", out _).Should().BeFalse();

        await using var context = CreateSystemContext();
        var session = await context.Sessions.AsNoTracking().SingleAsync(s => s.UserId == _alice.Id);
        session.ClientKind.Should().Be("web");
        session.DeviceName.Should().BeNull();
    }

    [Fact]
    public async Task MobileRefresh_RotatesByBody_AndAReplayedTokenEndsTheSessionForBothHolders()
    {
        using var factory = CreateFactory();
        using var client = NoCookieClient(factory);
        var (access, refresh) = await MobileLoginAsync(client, AliceEmail);

        var first = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = refresh }));
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        SetCookies(first).Should().BeEmpty();
        var rotated = await JsonAsync(first);
        var newRefresh = rotated.GetProperty("refreshToken").GetString()!;
        var newAccess = rotated.GetProperty("accessToken").GetString()!;
        newRefresh.Should().NotBe(refresh);
        rotated.GetProperty("refreshTokenExpiresAt").GetDateTime().Should().BeAfter(DateTime.UtcNow.AddDays(29));
        (await MeAsync(client, newAccess)).Should().Be(HttpStatusCode.OK);

        // Past the 10 second grace, the replaced token can only be a copy someone kept.
        await Task.Delay(TimeSpan.FromSeconds(11));
        var replay = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = refresh }));
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var holder = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = newRefresh }));
        holder.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the replay ended the session for the person too");
        (await MeAsync(client, newAccess)).Should().Be(HttpStatusCode.Unauthorized, "the session's access tokens are refused at once");
        (await MeAsync(client, access)).Should().Be(HttpStatusCode.Unauthorized);

        await using var context = CreateSystemContext();
        (await context.Sessions.AsNoTracking().SingleAsync(s => s.UserId == _alice.Id)).Status
            .Should().Be(Notrelix.Domain.Identity.Sessions.SessionStatus.Revoked);
    }

    [Fact]
    public async Task MobileLogout_WithTheBearer_NeedsNoCsrf_AndEndsTheSession()
    {
        using var factory = CreateFactory();
        using var client = NoCookieClient(factory);
        var (access, refresh) = await MobileLoginAsync(client, AliceEmail);

        var response = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/logout", new { refreshToken = refresh }, bearer: access));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        SetCookies(response).Should().BeEmpty();
        (await MeAsync(client, access)).Should().Be(HttpStatusCode.Unauthorized);
        var refreshed = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = refresh }));
        refreshed.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task MobileLogout_WithoutABody_EndsTheSessionTheBearerNames()
    {
        using var factory = CreateFactory();
        using var client = NoCookieClient(factory);
        var (access, refresh) = await MobileLoginAsync(client, AliceEmail);

        var response = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/logout", bearer: access));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await MeAsync(client, access)).Should().Be(HttpStatusCode.Unauthorized);
        (await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/refresh", new { refreshToken = refresh })))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the session is revoked, so its refresh token is dead as well");
    }

    [Fact]
    public async Task MobileSignIn_IsLockedLikeTheWeb_AfterTenWrongPasswords()
    {
        using var factory = CreateFactory();
        using var client = NoCookieClient(factory);

        for (var i = 0; i < 10; i++)
        {
            var wrong = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/login", new { email = BobEmail, password = "wrong-password" }));
            wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        var locked = await client.SendAsync(Mobile(HttpMethod.Post, "/api/v1/auth/login", new { email = BobEmail, password = Password }));

        locked.StatusCode.Should().Be(HttpStatusCode.TooManyRequests, "the right password is not verified while the account is locked");
        SetCookies(locked).Should().BeEmpty();
    }
}
