using Microsoft.Extensions.Options;
using Notrelix.API.Extensions;
using Notrelix.API.Options;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Identity.OAuth;
using Notrelix.Application.Features.Identity.OAuth.Commands.StartOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.Native;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

public static class StartOAuthLoginEndpoint
{
    public static IEndpointRouteBuilder MapStartOAuthLogin(this IEndpointRouteBuilder group)
    {
        group.MapPublicGet("/oauth/{provider}/start", HandleAsync)
            .WithName("Identity.Auth.OAuth.Start")
            .Produces(StatusCodes.Status302Found)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests)
            .WithTags("Identity.Auth")
            .WithSummary("Start OAuth login flow")
            .WithDescription("Redirects the browser to the OAuth provider's authorization endpoint. An unknown, disabled or unconfigured provider redirects to the sign-in page with error=identity.oauth.provider-unavailable instead; no redirect to a provider is made. A native app (X-Notrelix-Client or client=desktop|mobile) opens this address in the system browser with codeChallenge (PKCE S256, base64url) and returnUri=notrelix://auth/callback; any other returnUri or a missing challenge is 400 identity.native.invalid-request, and a refusal then redirects to notrelix://auth/callback?error=<code>.")
            .WithMetadata(new RateLimitPolicyAttribute("AuthCredentialByIp"));

        return group;
    }

    private static async Task<IResult> HandleAsync(
        string provider,
        string? returnUrl,
        string? client,
        string? codeChallenge,
        string? returnUri,
        HttpContext http,
        ISender sender,
        ICookieService cookieService,
        IOptions<OAuthRedirectOptions> redirectOptions)
    {
        // A native app opens this address in the system browser; a start it got wrong is refused before any provider is contacted.
        var nativeStart = NativeFlowRequest.Resolve(http.Request, client, codeChallenge, returnUri);
        if (nativeStart.Invalid)
            return NativeFlowRequest.InvalidProblem();
        var native = nativeStart.Native;

        // The browser navigates here, so a refusal is the sign-in page (or the app) saying so, never raw JSON.
        var unavailable = Results.Redirect(native is null
            ? CompleteOAuthLoginEndpoint.AppendErrorCode(
                redirectOptions.Value.FrontendFailureUrl, StartOAuthLoginCommandHandler.ProviderUnavailableCode)
            : NativeAuthHandoff.ErrorRedirect(StartOAuthLoginCommandHandler.ProviderUnavailableCode));

        if (!Enum.TryParse<Domain.Identity.OAuth.OAuthProvider>(provider, ignoreCase: true, out var oauthProvider)
            || !Enum.IsDefined(oauthProvider))
        {
            return unavailable;
        }

        // Ties the state to this browser: the callback only works with the cookie set here. A native flow is
        // tied to the app instead, by the PKCE challenge its one-time code is bound to.
        var binding = native is null ? StateBinding.NewValue() : null;
        var command = new StartOAuthLoginCommand
        {
            Provider = oauthProvider,
            ReturnUrl = returnUrl,
            BrowserBinding = binding,
            Native = native
        };

        var result = await sender.Send(command);

        if (!result.Succeeded || result.Data is null)
        {
            return unavailable;
        }

        if (binding is not null)
            cookieService.SetOAuthBindingCookie(binding);
        return Results.Redirect(result.Data.AuthorizationUrl);
    }
}
