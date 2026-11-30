using Notrelix.API.Contracts.Identity;
using Notrelix.Application.Common.Models;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Extensions;

public static class IdentityResultExtensions
{
    /// <summary>
    /// Maps an auth result to the token-free browser contract. A successful
    /// result that carries tokens must have had them written to cookies by the
    /// endpoint before calling this; the body never includes them.
    /// </summary>
    public static IResult ToSessionApiResult(this Result<AuthResult> result)
        => result.Succeeded && result.Data is not null
            ? Results.Ok(AuthSessionResponse.From(result.Data))
            : result.ToApiResult();

    /// <summary>
    /// Same as <see cref="ToSessionApiResult(Result{AuthResult})"/>, but a native client
    /// (<c>X-Notrelix-Client: mobile</c>) gets the tokens in the body, uncached, because no cookie
    /// carries them. A browser answer is unchanged.
    /// </summary>
    public static IResult ToSessionApiResult(this Result<AuthResult> result, HttpContext httpContext)
    {
        if (!NativeClientRequest.IsMobile(httpContext.Request) || !result.Succeeded || result.Data is null)
        {
            return result.ToSessionApiResult();
        }

        httpContext.Response.Headers.CacheControl = "no-store";
        return Results.Ok(AuthSessionResponse.From(result.Data, includeTokens: true));
    }

    /// <summary>
    /// Writes the session cookies for a browser. A native client reads its tokens from the body, so
    /// no Set-Cookie is sent for it.
    /// </summary>
    public static void SetSessionCookies(this HttpContext httpContext, ICookieService cookieService, string accessToken, string refreshToken)
    {
        if (!NativeClientRequest.IsMobile(httpContext.Request))
        {
            cookieService.SetTokenCookie(accessToken, refreshToken);
        }
    }

    /// <summary>
    /// Declares the problem responses of an Identity operation as
    /// <c>application/problem+json</c> so generated clients get typed errors.
    /// </summary>
    public static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder builder, params int[] statusCodes)
    {
        foreach (var statusCode in statusCodes)
        {
            builder.ProducesProblem(statusCode);
        }

        return builder;
    }
}
