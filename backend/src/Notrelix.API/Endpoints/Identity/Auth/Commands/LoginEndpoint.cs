using Notrelix.API.Contracts.Identity;
using Notrelix.API.Extensions;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Identity.Auth.Commands.Login;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

public static class LoginEndpoint
{
    public static IEndpointRouteBuilder MapLogin(this IEndpointRouteBuilder group)
    {
        group.MapPublicPost("/login", HandleAsync)
            .WithName("Identity.Auth.Login")
            .Produces<AuthSessionResponse>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests)
            .WithTags("Identity.Auth")
            .WithSummary("Login with email and password")
            .WithMetadata(new RateLimitPolicyAttribute("AuthCredentialByIp"));
        return group;
    }

    private static async Task<IResult> HandleAsync(
        LoginRequest request,
        HttpContext httpContext,
        ISender sender,
        ICookieService cookieService)
    {
        var command = new LoginCommand
        {
            Email = request.Email,
            Password = request.Password
        };

        var result = await sender.Send(command);

        if (result.Succeeded && result.Data is { MfaRequired: false, AccessToken: not null } auth)
        {
            if (!NativeClientRequest.IsMobile(httpContext.Request))
            {
                cookieService.SetTokenCookie(auth.AccessToken, auth.RefreshToken!);
            }
        }

        return result.ToSessionApiResult(httpContext);
    }
}
