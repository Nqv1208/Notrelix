using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Notrelix.API.Collab;
using Notrelix.API.Tests.Contracts;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.Auth.Queries.GetCurrentUser;
using Notrelix.Infrastructure.Auth.Jwt;
using JwtClaims = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames;

namespace Notrelix.API.Tests.Identity.Auth;

/// <summary>
/// The collab server's credential (<c>Bearer ncs_...</c> plus <c>X-Collab-User</c>) works on <c>/internal/collab/*</c>
/// and nowhere else: on any other route it is refused, and a person's own token never opens an internal route.
/// </summary>
public class CollabServiceAuthTests
{
    private const string ServiceToken = "ncs_0123456789abcdef0123456789abcdef0123456789";
    private const string JwtSecret = "ci-test-secret-key-must-be-at-least-32-characters";
    private const string Issuer = "Notrelix.Tests";

    private sealed class CollabFactory(bool enabled) : NotrelixApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Collab:Enabled"] = enabled ? "true" : "false",
                ["Collab:TicketKey"] = "collab-ticket-key-that-is-at-least-32-characters",
                ["Collab:ServiceToken"] = ServiceToken,
            }));

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IRequestHandler<GetCurrentUserQuery, Result<UserDto>>>();
                var handler = new Mock<IRequestHandler<GetCurrentUserQuery, Result<UserDto>>>();
                handler.Setup(h => h.Handle(It.IsAny<GetCurrentUserQuery>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result<UserDto>.Success(new UserDto { Id = Guid.NewGuid(), Email = "a@b.c", Name = "A" }));
                services.AddScoped(_ => handler.Object);

                services.RemoveAll<ICollabSessionAuthorizer>();
                var authorizer = new Mock<ICollabSessionAuthorizer>();
                authorizer.Setup(a => a.AuthorizeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new CollabAuthorizeResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "edit", 1, "A", "#fff", 1));
                services.AddSingleton(authorizer.Object);

                // The base factory forces the Test scheme; restore the production composite scheme.
                services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultAuthenticateScheme = "NotrelixAuth";
                    options.DefaultChallengeScheme = "NotrelixAuth";
                });
            });
        }
    }

    private static string UserJwt() =>
        new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(
            new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
                issuer: Issuer,
                audience: Issuer,
                claims:
                [
                    new Claim(JwtClaims.Sub, Guid.NewGuid().ToString()),
                    new Claim(JwtClaims.Jti, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Role, "InternalService"),
                ],
                notBefore: DateTime.UtcNow.AddMinutes(-2),
                expires: DateTime.UtcNow.AddMinutes(30),
                signingCredentials: new SigningCredentials(
                    new SymmetricSecurityKey(JwtKeyMaterial.DeriveKeyBytes(JwtSecret)), SecurityAlgorithms.HmacSha256)));

    private static Task<HttpResponseMessage> SendAsync(
        CollabFactory factory, HttpMethod method, string path, string token, bool actingUser, object? body = null)
    {
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (actingUser) request.Headers.Add("X-Collab-User", Guid.NewGuid().ToString());
        if (body is not null) request.Content = JsonContent.Create(body);
        return client.SendAsync(request);
    }

    [Theory]
    [InlineData("/api/v1/auth/me")]
    [InlineData("/api/v1/auth/sessions")]
    [InlineData("/api/v1/workspaces")]
    public async Task ServiceToken_OnAnOrdinaryUserEndpoint_IsRefused_EvenWithAnActingUser(string path)
    {
        using var factory = new CollabFactory(enabled: true);

        var response = await SendAsync(factory, HttpMethod.Get, path, ServiceToken, actingUser: true);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ServiceToken_OnInternalCollabAuthorize_StillWorks()
    {
        using var factory = new CollabFactory(enabled: true);

        var response = await SendAsync(factory, HttpMethod.Post, "/internal/collab/authorize", ServiceToken, actingUser: true, new { ticket = "t" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UserJwt_OnInternalCollab_IsRefused_EvenWhenItCarriesTheInternalServiceRole()
    {
        using var factory = new CollabFactory(enabled: true);

        var response = await SendAsync(factory, HttpMethod.Post, "/internal/collab/authorize", UserJwt(), actingUser: false, new { ticket = "t" });

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task WrongServiceToken_OnInternalCollab_IsRefused()
    {
        using var factory = new CollabFactory(enabled: true);

        var response = await SendAsync(factory, HttpMethod.Post, "/internal/collab/authorize", ServiceToken + "x", actingUser: false, new { ticket = "t" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/internal/collab/authorize")]
    [InlineData("/internal/collab/recheck")]
    public async Task WithCollabDisabled_InternalCollab_RefusesTheServiceToken(string path)
    {
        using var factory = new CollabFactory(enabled: false);

        var response = await SendAsync(factory, HttpMethod.Post, path, ServiceToken, actingUser: true, new { ticket = "t" });

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OrdinaryEndpoint_RefusesAPrincipalThatCarriesTheInternalServiceRole()
    {
        using var factory = new NotrelixApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.Add("X-Test-Roles", "InternalService");

        var response = await client.GetAsync("/api/v1/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
