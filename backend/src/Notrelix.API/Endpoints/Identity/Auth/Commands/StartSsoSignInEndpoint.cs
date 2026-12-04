using Microsoft.Extensions.Options;
using Notrelix.API.Extensions;
using Notrelix.API.Options;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

/// <param name="CodeChallenge">Native apps only: the PKCE S256 challenge (base64url) their one-time code is bound to.</param>
/// <param name="ReturnUri">Native apps only: exactly <c>notrelix://auth/callback</c>.</param>
public sealed record StartSsoSignInRequest(string Email, string? ReturnUrl = null, string? CodeChallenge = null, string? ReturnUri = null);

public static class StartSsoSignInEndpoint
{
    public static IEndpointRouteBuilder MapStartSsoSignIn(this IEndpointRouteBuilder group)
    {
        group.MapPublicPost("/sso/start", HandleAsync)
            .WithName("Identity.Auth.Sso.Start")
            .Produces<SsoStartResult>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status429TooManyRequests)
            .WithTags("Identity.Auth")
            .WithSummary("Start a company sign-in for an email")
            .WithDescription("Routes the email's verified domain to its Account's identity provider and answers the provider's authorization address (authorization code with PKCE). Every email that cannot sign in through a company provider gets the same 404 identity.sso.unavailable. A native app (X-Notrelix-Client or client=desktop|mobile) also sends codeChallenge (PKCE S256, base64url) and returnUri=notrelix://auth/callback, opens the answered address in the system browser and gets a one-time code at that return address; any other returnUri is 400 identity.native.invalid-request. Rate limited per IP.")
            .WithMetadata(new RateLimitPolicyAttribute("AuthCredentialByIp"));
        return group;
    }

    private static async Task<IResult> HandleAsync(
        StartSsoSignInRequest request,
        string? client,
        ISender sender,
        IOptions<SsoRedirectOptions> redirectOptions,
        ICookieService cookieService,
        HttpContext http)
    {
        var nativeStart = NativeFlowRequest.Resolve(http.Request, client, request.CodeChallenge, request.ReturnUri);
        if (nativeStart.Invalid)
            return NativeFlowRequest.InvalidProblem();
        var native = nativeStart.Native;

        // Ties the state to this browser: the callback only works with the cookie set here. A native app calls this
        // from its own HTTP client, so the cookie would never reach the system browser; its PKCE challenge binds the flow.
        var binding = native is null
            ? Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_')
            : null;

        var result = await sender.Send(new StartSsoSignInCommand
        {
            Email = request.Email,
            ReturnUrl = request.ReturnUrl,
            RedirectUri = redirectOptions.Value.CallbackUrl(http.Request),
            BrowserBinding = binding,
            Native = native,
        });
        if (result.Succeeded && binding is not null)
            cookieService.SetSsoBindingCookie(binding);
        return result.ToApiResult();
    }
}
