using Microsoft.Extensions.Options;
using Notrelix.API.Extensions;
using Notrelix.API.Options;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

/// <param name="CodeChallenge">Native apps only: the PKCE S256 challenge (base64url) their one-time code is bound to.</param>
/// <param name="ReturnUri">Native apps only: exactly <c>notrelix://auth/callback</c>.</param>
public sealed record StartSsoSignInRequest(string Email, string? ReturnUrl = null, string? CodeChallenge = null, string? ReturnUri = null);

/// <summary>A browser gets <see cref="AuthorizationUrl"/>; a native app (X-Notrelix-Client) gets <see cref="AuthorizeUrl"/> and <see cref="FlowId"/>.</summary>
public sealed record SsoStartResponse(
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? AuthorizationUrl,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? AuthorizeUrl = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? FlowId = null);

public static class StartSsoSignInEndpoint
{
    public static IEndpointRouteBuilder MapStartSsoSignIn(this IEndpointRouteBuilder group)
    {
        group.MapPublicPost("/sso/start", HandleAsync)
            .WithName("Identity.Auth.Sso.Start")
            .Produces<SsoStartResponse>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status429TooManyRequests)
            .WithTags("Identity.Auth")
            .WithSummary("Start a company sign-in for an email")
            .WithDescription("Routes the email's verified domain to its Account's identity provider and answers the provider's authorization address (authorization code with PKCE). Every email that cannot sign in through a company provider gets the same 404 identity.sso.unavailable. A native app (X-Notrelix-Client: desktop or mobile) also sends codeChallenge (PKCE S256, base64url) and returnUri=notrelix://auth/callback and gets { authorizeUrl, flowId } instead: a Notrelix confirmation page, never the provider address (see POST /api/v1/auth/oauth/{provider}/start); an invalid native start is 400 identity.native.invalid-request. Rate limited per IP.")
            .WithMetadata(new RateLimitPolicyAttribute("AuthCredentialByIp"));
        return group;
    }

    private static async Task<IResult> HandleAsync(
        StartSsoSignInRequest request,
        ISender sender,
        IOptions<SsoRedirectOptions> redirectOptions,
        ICookieService cookieService,
        HttpContext http)
    {
        // A native app (by header, which a cross-site page cannot add) is only given a confirmation page to open.
        if (NativeClientRequest.IsNative(http.Request))
            return await NativeFlowEndpoints.StartAsync(
                NativeFlowEndpoints.SsoProvider, request.Email, request.CodeChallenge, request.ReturnUri, http, sender, redirectOptions);

        // Ties the state to this browser: the callback only works with the cookie set here.
        var binding = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        var result = await sender.Send(new StartSsoSignInCommand
        {
            Email = request.Email,
            ReturnUrl = request.ReturnUrl,
            RedirectUri = redirectOptions.Value.CallbackUrl(http.Request),
            BrowserBinding = binding,
        });
        if (result.Succeeded)
            cookieService.SetSsoBindingCookie(binding);
        return result.Succeeded && result.Data is not null
            ? Results.Ok(new SsoStartResponse(result.Data.AuthorizationUrl))
            : result.ToApiResult();
    }
}
