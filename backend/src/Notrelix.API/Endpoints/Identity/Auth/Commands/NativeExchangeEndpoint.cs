using Notrelix.API.Contracts.Identity;
using Notrelix.API.Extensions;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Identity.OAuth.Commands.ExchangeNativeAuthCode;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

public sealed record NativeExchangeRequest(string Code, string CodeVerifier);

public static class NativeExchangeEndpoint
{
    public static IEndpointRouteBuilder MapNativeExchange(this IEndpointRouteBuilder group)
    {
        group.MapPublicPost("/native/exchange", HandleAsync)
            .WithName("Identity.Auth.Native.Exchange")
            .Produces<AuthSessionResponse>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status429TooManyRequests)
            .WithTags("Identity.Auth")
            .WithSummary("Trade a native sign-in code for the session")
            .WithDescription("Finishes a provider or company sign-in that a native app (X-Notrelix-Client: desktop or mobile) started in the system browser. The code from notrelix://auth/callback?code= and the PKCE verifier of the challenge the flow started with are exchanged for exactly what a native password sign-in answers: tokens in the body, or the MFA-required answer that the native MFA endpoints complete. A code works once, for sixty seconds, for the client kind it was issued to; a wrong verifier, a reused or expired code or another client kind is 401 with errorCode identity.native.verifier-invalid, code-invalid or client-mismatch, and the code is burned. A missing header or malformed field is 400.")
            .WithMetadata(new RateLimitPolicyAttribute("AuthCredentialByIp"));
        return group;
    }

    private static async Task<IResult> HandleAsync(
        NativeExchangeRequest request,
        HttpContext httpContext,
        ISender sender)
    {
        var result = await sender.Send(new ExchangeNativeAuthCodeCommand
        {
            Code = request.Code,
            CodeVerifier = request.CodeVerifier,
            ClientKind = NativeClientRequest.Kind(httpContext.Request),
        });

        return result.ToSessionApiResult(httpContext);
    }
}
