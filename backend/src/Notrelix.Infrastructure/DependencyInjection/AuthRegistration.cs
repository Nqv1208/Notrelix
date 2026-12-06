using Notrelix.Infrastructure.Auth.ApiTokens;
using Notrelix.Infrastructure.Documents.Collab;
using Notrelix.Infrastructure.Auth.Cookies;
using Notrelix.Infrastructure.Auth.Credentials;
using Notrelix.Infrastructure.Auth.Jwt;
using Notrelix.Infrastructure.Auth.Passwords;
using Notrelix.Infrastructure.Identity.Services;
using Notrelix.Infrastructure.Security.ApiTokens;
using Notrelix.Application.Features.Identity.ApiTokens.Abstractions;
using Notrelix.Infrastructure.Services;
using Microsoft.Net.Http.Headers;

namespace Notrelix.Infrastructure;

/// <summary>
/// Authentication: composite policy scheme dispatching API tokens vs JWT bearer,
/// cookies, password hashing, token blacklist and current-user context.
/// </summary>
public static class AuthRegistration
{
    private const string CompositeAuthenticationScheme = "NotrelixAuth";
    public static IServiceCollection AddAuthInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IJwtService, JwtService>();
        services.AddScoped<ICookieService, CookieService>();
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtBlacklistService, JwtBlacklistService>();
        services.AddScoped<Notrelix.Application.Features.Identity.Auth.Services.IRefreshRotationLedger, Notrelix.Infrastructure.Identity.Auth.RefreshRotationLedger>();

        // API token secrets (single-use raw secret + persisted digest).
        services.AddSingleton<IApiTokenSecretService, ApiTokenSecretService>();

        // Current-user / current-workspace / current-account context resolved from the HTTP request.
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<ICurrentWorkspace, CurrentWorkspace>();
        services.AddScoped<ICurrentAccount, CurrentAccount>();
        services.AddScoped<ICurrentTenantContext, CurrentTenantContext>();
        services.AddScoped<ICurrentRequestContext, CurrentRequestContext>();
        services.AddScoped<ICurrentCredentialContext, CurrentCredentialContext>();
        services.AddScoped<IClientMetadata, HttpClientMetadata>();

        // Correlation context for events/outbox/logs.
        services.AddScoped<ICorrelationContext, CurrentCorrelationContext>();

        // Verification token locking (FOR UPDATE) — relational operation behind Application port.
        services.AddScoped<Notrelix.Application.Features.Identity.Verification.Abstractions.IActiveVerificationTokenLocker,
            ActiveVerificationTokenLocker>();

        services.AddJwtBearer(configuration);

        return services;
    }

    private static DateTimeOffset? ReadIssuedAt(ClaimsPrincipal? principal)
        => AccessTokenRevocationEvaluator.ResolveIssuedAt(
            principal?.FindFirst(JwtRegisteredClaimNames.Iat)?.Value,
            principal?.FindFirst(JwtClaimNames.IssuedAtMilliseconds)?.Value);

    private static bool TryReadBearerToken(string authorization, out string rawToken)
    {
        rawToken = string.Empty;
        if (string.IsNullOrEmpty(authorization) ||
            !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = authorization["Bearer ".Length..].Trim();
        if (token.Length == 0)
        {
            return false;
        }

        rawToken = token;
        return true;
    }

    private static IServiceCollection AddJwtBearer(
        this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSettings = configuration.GetSection("JwtSettings").Get<JwtSettings>()
            ?? throw new InvalidOperationException(
                "JwtSettings section is missing in appsettings.json");

        services.AddOptions<JwtSettings>()
            .Bind(configuration.GetSection("JwtSettings"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.SecretKey),
                "JwtSettings:SecretKey is required.")
            .Validate(o => o.SecretKey.Length >= 32,
                "JwtSettings:SecretKey must be at least 32 characters.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer),
                "JwtSettings:Issuer is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Audience),
                "JwtSettings:Audience is required.")
            .Validate(o => o.ExpireMinutes > 0,
                "JwtSettings:ExpireMinutes must be greater than zero.")
            .Validate(o => o.RefreshTokenExpireDays > 0,
                "JwtSettings:RefreshTokenExpireDays must be greater than zero.")
            .ValidateOnStart();

        services.AddAuthorization(options =>
        {
            // Second guard: ordinary endpoints never serve a principal that carries the service role.
            options.DefaultPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireAssertion(ctx => !ctx.User.IsInRole(CollabServiceAuthentication.InternalServiceRole))
                .Build();

            options.AddPolicy("SystemAdmin", policy =>
                policy.RequireRole("SystemAdmin"));

            options.AddPolicy("InternalService", policy =>
                policy.RequireRole("InternalService"));
        });
        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = CompositeAuthenticationScheme;
                options.DefaultChallengeScheme = CompositeAuthenticationScheme;
            })
            .AddPolicyScheme(CompositeAuthenticationScheme, displayName: null, options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    var authorization = context.Request.Headers[HeaderNames.Authorization].ToString();

                    // The internal routes take the collab credential only, whatever the bearer looks like.
                    if (CollabServiceAuthentication.IsInternalPath(context.Request.Path))
                    {
                        return CollabServiceAuthentication.SchemeName;
                    }

                    if (TryReadBearerToken(authorization, out var rawToken) &&
                        rawToken.StartsWith(ApiTokenSecretService.ApiTokenPrefix, StringComparison.Ordinal))
                    {
                        return ApiTokenAuthenticationOptions.SchemeName;
                    }

                    // An ncs_ token off the internal routes goes to the collab scheme only to be refused there.
                    if (TryReadBearerToken(authorization, out var serviceToken) &&
                        serviceToken.StartsWith(CollabServiceAuthentication.TokenPrefix, StringComparison.Ordinal))
                    {
                        return CollabServiceAuthentication.SchemeName;
                    }

                    return JwtBearerDefaults.AuthenticationScheme;
                };
            })
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateAudience = true,
                    ValidateIssuer = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidIssuer = jwtSettings.Issuer,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        JwtKeyMaterial.DeriveKeyBytes(jwtSettings.SecretKey)),
                    NameClaimType = JwtRegisteredClaimNames.Sub
                };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var blacklist = context.HttpContext.RequestServices
                            .GetRequiredService<IJwtBlacklistService>();

                        var jti = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
                        if (jti is not null && await blacklist.IsBlacklistedAsync(jti))
                        {
                            context.Fail("Token has been revoked");
                            return;
                        }

                        var userIdClaim = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                        if (userIdClaim is not null && Guid.TryParse(userIdClaim, out var userId))
                        {
                            var revokedBefore = await blacklist.GetUserRevokedBeforeAsync(userId);
                            if (AccessTokenRevocationEvaluator.ShouldReject(
                                    ReadIssuedAt(context.Principal),
                                    revokedBefore))
                            {
                                context.Fail("User access has been revoked");
                            }
                        }

                        var sessionIdClaim = context.Principal?.FindFirst(JwtClaimNames.SessionId)?.Value;
                        if (sessionIdClaim is not null && Guid.TryParse(sessionIdClaim, out var sessionId))
                        {
                            var sessionRevokedBefore = await blacklist.GetSessionRevokedBeforeAsync(sessionId);
                            if (AccessTokenRevocationEvaluator.ShouldReject(
                                    ReadIssuedAt(context.Principal),
                                    sessionRevokedBefore))
                            {
                                context.Fail("Session access has been revoked");
                            }
                        }
                    },
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Cookies["accessToken"];
                        if (!string.IsNullOrEmpty(token))
                        {
                            context.Token = token;
                        }
                        return Task.CompletedTask;
                    }
                };
            })
            .AddScheme<ApiTokenAuthenticationOptions, ApiTokenAuthenticationHandler>(
                ApiTokenAuthenticationOptions.SchemeName, _ => { })
            .AddScheme<CollabServiceAuthenticationOptions, CollabServiceAuthenticationHandler>(
                CollabServiceAuthentication.SchemeName, _ => { });

        return services;
    }
}
