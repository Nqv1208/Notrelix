using Notrelix.API.Extensions;
using Notrelix.Application.Features.Identity.Auth.Commands.Logout;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

public static class LogoutEndpoint
{
    public static IEndpointRouteBuilder MapLogout(this IEndpointRouteBuilder group)
    {
        group.MapAuthenticatedPost("/logout", HandleAsync)
            .WithName("Identity.Auth.Logout")
            .Produces(StatusCodes.Status200OK)
            .ProducesProblems(StatusCodes.Status401Unauthorized)
            .WithTags("Identity.Auth")
            .WithSummary("Logout and revoke refresh token")
            .WithDescription("A browser sends no body. A native client sends X-Notrelix-Client: mobile or desktop with its bearer access token and, optionally, its refresh token in the body; the session either names is ended and no cookie is touched.");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        ISender sender,
        ICookieService cookieService,
        RefreshTokenRequest? request = null)
    {
        // A native client names its session by the bearer token it sent and, optionally, its refresh token in the body.
        var mobile = NativeClientRequest.IsNative(httpContext.Request);
        var refreshToken = (mobile ? request?.RefreshToken : httpContext.Request.Cookies["refreshToken"]) ?? string.Empty;
        var accessToken = mobile
            ? ReadBearer(httpContext.Request)
            : httpContext.Request.Cookies["accessToken"];

        var command = new LogoutCommand
        {
            RefreshToken = refreshToken,
            AccessToken = accessToken
        };

        var result = await sender.Send(command);

        if (!mobile)
        {
            cookieService.DeleteTokenCookie();
        }

        return result.ToApiResult();
    }

    private static string? ReadBearer(HttpRequest request)
    {
        const string prefix = "Bearer ";
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? header[prefix.Length..].Trim() : null;
    }
}
