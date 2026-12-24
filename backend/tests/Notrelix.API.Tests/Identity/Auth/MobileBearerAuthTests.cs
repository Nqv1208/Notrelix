using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Notrelix.API.Realtime;
using Notrelix.API.Tests.Contracts;
using Notrelix.API.Tests.Realtime;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.Auth.Queries.GetCurrentUser;
using Notrelix.Infrastructure.Auth.Jwt;
using StackExchange.Redis;
using JwtClaims = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames;

namespace Notrelix.API.Tests.Identity.Auth;

/// <summary>
/// A native client sends <c>Authorization: Bearer &lt;access token&gt;</c> and no cookie. The real JwtBearer
/// pipeline (issuer, audience, lifetime, signature, jti and session revocation) validates it on a normal
/// endpoint and on the realtime upgrade alike, because the realtime gateway reads the same authentication.
/// </summary>
public class MobileBearerAuthTests
{
    private const string Secret = "ci-test-secret-key-must-be-at-least-32-characters";
    private const string Issuer = "Notrelix.Tests";
    private const string RealtimePath = "/api/v1/realtime";

    private sealed class BearerFactory : NotrelixApiFactory
    {
        private readonly Dictionary<Guid, DateTimeOffset> _sessionRevokedBefore = [];
        public Mock<IRequestHandler<GetCurrentUserQuery, Result<UserDto>>> Handler { get; } = new();

        public void RevokeSession(Guid sessionId, DateTimeOffset before) => _sessionRevokedBefore[sessionId] = before;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureTestServices(services =>
            {
                var database = new Mock<IDatabase>();
                database.Setup(d => d.KeyExistsAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>())).ReturnsAsync(false);
                database.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
                    .ReturnsAsync((RedisKey key, CommandFlags _) =>
                    {
                        var text = key.ToString();
                        foreach (var (sessionId, before) in _sessionRevokedBefore)
                        {
                            if (text.Contains(sessionId.ToString()))
                            {
                                return before.ToString("O");
                            }
                        }

                        return RedisValue.Null;
                    });
                var redis = new Mock<IConnectionMultiplexer>();
                redis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);

                services.RemoveAll<IJwtBlacklistService>();
                services.AddSingleton<IJwtBlacklistService>(new JwtBlacklistService(redis.Object));

                Handler.Setup(h => h.Handle(It.IsAny<GetCurrentUserQuery>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result<UserDto>.Success(new UserDto { Id = Guid.NewGuid(), Email = "a@b.c", Name = "A" }));
                services.RemoveAll<IRequestHandler<GetCurrentUserQuery, Result<UserDto>>>();
                services.AddScoped(_ => Handler.Object);

                services.RemoveAll<IRealtimeSubscriptionAuthorizer>();
                services.AddSingleton<IRealtimeSubscriptionAuthorizer>(new FakeAuthorizer());

                // The base factory forces the Test scheme; restore the production composite scheme.
                services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultAuthenticateScheme = "NotrelixAuth";
                    options.DefaultChallengeScheme = "NotrelixAuth";
                });
            });
        }
    }

    private static string Token(
        Guid? sessionId = null,
        DateTime? issuedAt = null,
        DateTime? expires = null,
        string audience = Issuer,
        string secret = Secret)
    {
        var iat = issuedAt ?? DateTime.UtcNow.AddMinutes(-1);
        var claims = new List<Claim>
        {
            new(JwtClaims.Sub, Guid.NewGuid().ToString()),
            new(JwtClaims.Jti, Guid.NewGuid().ToString()),
            new(JwtClaims.Iat, new DateTimeOffset(iat).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
        };
        if (sessionId is { } sid)
        {
            claims.Add(new Claim(JwtClaimNames.SessionId, sid.ToString()));
        }

        return new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(
            new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
                issuer: Issuer,
                audience: audience,
                claims: claims,
                notBefore: iat.AddMinutes(-1),
                expires: expires ?? DateTime.UtcNow.AddMinutes(30),
                signingCredentials: new SigningCredentials(
                    new SymmetricSecurityKey(JwtKeyMaterial.DeriveKeyBytes(secret)), SecurityAlgorithms.HmacSha256)));
    }

    private static async Task<HttpStatusCode> MeAsync(BearerFactory factory, string token)
    {
        using var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        request.Headers.Add("X-Notrelix-Client", "mobile");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await client.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Bearer_OnANormalEndpoint_Authorizes_WithNoCookie()
    {
        using var factory = new BearerFactory();

        (await MeAsync(factory, Token(Guid.NewGuid()))).Should().Be(HttpStatusCode.OK);
        factory.Handler.Verify(h => h.Handle(It.IsAny<GetCurrentUserQuery>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Bearer_OfARevokedSession_IsRefused_AndOfAnotherSession_StillWorks()
    {
        using var factory = new BearerFactory();
        var revoked = Guid.NewGuid();
        factory.RevokeSession(revoked, DateTimeOffset.UtcNow);

        (await MeAsync(factory, Token(revoked))).Should().Be(HttpStatusCode.Unauthorized);
        (await MeAsync(factory, Token(Guid.NewGuid()))).Should().Be(HttpStatusCode.OK);
        factory.Handler.Verify(h => h.Handle(It.IsAny<GetCurrentUserQuery>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Bearer_ThatIsExpired_HasTheWrongAudience_OrIsSignedWithAnotherKey_IsRefused()
    {
        using var factory = new BearerFactory();

        (await MeAsync(factory, Token(expires: DateTime.UtcNow.AddMinutes(-5), issuedAt: DateTime.UtcNow.AddHours(-1))))
            .Should().Be(HttpStatusCode.Unauthorized);
        (await MeAsync(factory, Token(audience: "someone-else"))).Should().Be(HttpStatusCode.Unauthorized);
        (await MeAsync(factory, Token(secret: "another-secret-key-that-is-long-enough-123"))).Should().Be(HttpStatusCode.Unauthorized);
        factory.Handler.Verify(h => h.Handle(It.IsAny<GetCurrentUserQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Realtime: the upgrade request authenticates with the same bearer ─────────

    private static async Task<WebSocket> ConnectAsync(WebApplicationFactory<Program> host, string? bearer)
    {
        var wsClient = host.Server.CreateWebSocketClient();
        wsClient.ConfigureRequest = request =>
        {
            if (bearer is not null)
            {
                request.Headers["Authorization"] = $"Bearer {bearer}";
            }
            // A native WebSocket sends no Origin header.
        };
        return await wsClient.ConnectAsync(new Uri(host.Server.BaseAddress, RealtimePath), CancellationToken.None);
    }

    private static async Task<JsonElement> ReceiveAsync(WebSocket socket)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[16 * 1024];
        var result = await socket.ReceiveAsync(buffer, cts.Token);
        using var document = JsonDocument.Parse(buffer.AsMemory(0, result.Count));
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task Realtime_AcceptsABearerOnTheUpgrade_AndSubscribes()
    {
        using var factory = new BearerFactory();
        using var socket = await ConnectAsync(factory, Token(Guid.NewGuid()));

        (await ReceiveAsync(socket)).GetProperty("type").GetString().Should().Be("ready");
        await socket.SendAsync(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
            {
                type = "subscribe",
                subscriptionId = "s1",
                scope = new { kind = "workspace", id = RealtimeGatewayHarness.WorkspaceId },
            })),
            WebSocketMessageType.Text, true, CancellationToken.None);
        (await ReceiveAsync(socket)).GetProperty("type").GetString().Should().Be("subscribed");

        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
    }

    [Fact]
    public async Task Realtime_RefusesAnUpgradeWithoutABearer_AnExpiredOne_AndARevokedSession()
    {
        using var factory = new BearerFactory();
        var revoked = Guid.NewGuid();
        // The first connect starts the host, which can take longer than a token is old. Both instants are fixed
        // here, so the revocation always falls after the issue time.
        var issuedAt = DateTime.UtcNow.AddMinutes(-1);
        factory.RevokeSession(revoked, issuedAt.AddSeconds(30));

        var none = () => ConnectAsync(factory, bearer: null);
        var expired = () => ConnectAsync(factory, Token(expires: DateTime.UtcNow.AddMinutes(-5), issuedAt: DateTime.UtcNow.AddHours(-1)));
        var revokedSession = () => ConnectAsync(factory, Token(revoked, issuedAt));

        await none.Should().ThrowAsync<Exception>("no credential, no upgrade");
        await expired.Should().ThrowAsync<Exception>("an expired access token is not a realtime credential");
        await revokedSession.Should().ThrowAsync<Exception>("a signed-out device loses realtime at once");
    }
}
