using Notrelix.API.Contracts.Identity;
using Notrelix.API.Extensions;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Identity.Auth.Commands.RefreshToken;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

public static class RefreshTokenEndpoint
{
    public static IEndpointRouteBuilder MapRefreshToken(this IEndpointRouteBuilder group)
    {
        group.MapPublicPost("/refresh", HandleAsync)
            .WithName("Identity.Auth.RefreshToken")
            .Produces<AuthSessionResponse>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status401Unauthorized, StatusCodes.Status429TooManyRequests)
            .WithTags("Identity.Auth")
            .WithSummary("Refresh the access token")
            .WithDescription("A browser sends no body: the refresh token is the httpOnly cookie and the new tokens are cookies. A native client sends X-Notrelix-Client: mobile or desktop and the refresh token in the body, and gets the rotated tokens in the body with no cookie. A refresh token that was already rotated is refused and, outside the grace window, ends the session.")
            .WithMetadata(new RateLimitPolicyAttribute("AuthRefreshByIp"));
        return group;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        ISender sender,
        ICookieService cookieService,
        RefreshTokenRequest? request = null)
    {
        // A native client sends the token in the body and never reads a cookie; a browser's token is the cookie.
        var refreshToken = NativeClientRequest.IsNative(httpContext.Request)
            ? request?.RefreshToken
            : httpContext.Request.Cookies["refreshToken"];
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return EndpointExtensions.UnauthorizedProblem("Refresh token is missing.");
        }

        var command = new RefreshTokenCommand { RefreshToken = refreshToken };
        var result = await sender.Send(command);
        if (result.Succeeded && result.Data is not null)
        {
            if (!NativeClientRequest.IsNative(httpContext.Request))
            {
                cookieService.SetTokenCookie(result.Data.AccessToken, result.Data.RefreshToken);
            }
        }

        return result.ToSessionApiResult(httpContext);
    }
}
