using Notrelix.Application.Common.Tokens;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Infrastructure.Identity.Security;
using Notrelix.Infrastructure.RateLimiting;
using Notrelix.Infrastructure.Security.Encryption;
using Notrelix.Infrastructure.Security.Otp;
using Notrelix.Infrastructure.Security.Tokens;

namespace Notrelix.Infrastructure;

public static class SecurityRegistration
{
    public static IServiceCollection AddSecurityInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IOtpService, OtpService>();
        services.AddSingleton<IRateLimitService, RedisRateLimitService>();
        services.AddSingleton<ISecretEncryptor, SecretEncryptor>();
        services.AddScoped<IOneTimeTokenService, OneTimeTokenService>();
        services.AddScoped<IStepUpProofStore, StepUpProofStore>();
        services.AddScoped<SecurityActivityStore>();
        services.AddScoped<ISecurityActivityRecorder>(sp => sp.GetRequiredService<SecurityActivityStore>());
        services.AddScoped<Notrelix.Application.Features.Identity.Users.Services.IMemberMfaResetStore, MemberMfaResetStore>();
        services.AddScoped<ISecurityActivityReader>(sp => sp.GetRequiredService<SecurityActivityStore>());

        return services;
    }
}
