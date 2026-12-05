using Notrelix.API.Endpoints.Identity.Auth.Commands;
using Notrelix.API.Endpoints.Identity.Auth.Queries;

namespace Notrelix.API.Endpoints.Identity.Auth;

public static class MapAuthEndpoints
{
    public static IEndpointRouteBuilder RegisterAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var publicGroup = app
            .MapGroup("/api/v1/auth")
            .WithTags("Identity.Auth")
            .WithOpenApi();

        publicGroup.MapRegister();
        publicGroup.MapLogin();
        publicGroup.MapIdentifySignIn();
        publicGroup.MapIssueCsrfToken();
        publicGroup.MapForgotPassword();
        publicGroup.MapResetPassword();
        publicGroup.MapRefreshToken();
        publicGroup.MapStartOAuthLogin();
        publicGroup.MapCompleteOAuthLogin();
        publicGroup.MapStartSsoSignIn();
        publicGroup.MapCompleteSsoSignIn();
        publicGroup.MapNativeExchange();
        publicGroup.MapNativeFlow();
        publicGroup.MapEmailVerification();
        publicGroup.MapCompleteMfaChallenge();
        publicGroup.MapRequiredMfaEnrollment();

        var authGroup = app
            .MapGroup("/api/v1/auth")
            .WithTags("Identity.Auth")
            .WithOpenApi();

        authGroup.MapLogout();
        authGroup.MapChangePassword();
        authGroup.MapSetFirstPassword();
        authGroup.MapGetCurrentUser();
        authGroup.MapGetBootstrap();
        authGroup.MapStartOAuthLink();
        authGroup.MapCompleteOAuthLink();
        authGroup.MapStartOAuthStepUp();
        authGroup.MapCompleteOAuthStepUp();
        authGroup.MapUnlinkOAuth();
        authGroup.MapStartMfaEnrollment();
        authGroup.MapVerifyMfaEnrollment();
        authGroup.MapGetMfaStatus();
        authGroup.MapRegenerateRecoveryCodes();
        authGroup.MapDisableMfa();
        authGroup.MapSecurityStepUp();
        authGroup.MapSessionEndpoints();

        return app;
    }
}
