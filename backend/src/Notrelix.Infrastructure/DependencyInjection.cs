using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure;

/// <summary>
/// Infrastructure composition root. This type only orchestrates per-capability
/// registrations (see the *Registration classes under DependencyInjection/).
/// It must stay thin — add capability wiring in the matching registration
/// class, not here. See <c>backend/docs/architecture/backend-overview.md</c>
/// and <c>backend/docs/architecture/infrastructure-and-data.md</c>.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment? environment = null,
        RuntimeRoles? roles = null)
    {
        var runtime = roles ?? RuntimeRoles.All;
        services.TryAddSingleton(runtime);

        services.AddPersistence(configuration);
        services.AddCrossContextBindings();
        services.AddMessaging(configuration, runtime);
        services.AddBackgroundJobs(configuration, runtime);
        services.AddCaching(configuration, environment);
        services.AddAuthInfrastructure(configuration);
        services.AddSecurityInfrastructure(configuration);
        services.AddGovernanceInfrastructure(configuration);
        services.AddStorage(configuration);
        services.AddEmail(configuration);
        services.AddRealtime(configuration, environment);
        services.AddIntegrations(configuration);
        services.AddSsoInfrastructure(configuration);
        services.AddBilling(configuration, environment);
        services.AddOperatorConsole(configuration);
        services.AddCollab(configuration);
        services.AddOperations(configuration, environment);
        services.AddObservability(configuration);

        services.AddOAuthInfrastructure(configuration);
        services.AddMfaInfrastructure();
        services.AddLoginThrottleInfrastructure(configuration);

        return services;
    }

    /// <summary>
    /// Backward-compatible entry used by the API host. Delegates to
    /// <see cref="AddInfrastructure(IServiceCollection, IConfiguration, IHostEnvironment?, RuntimeRoles?)"/>.
    /// </summary>
    public static void AddInfrastructureServices(this IHostApplicationBuilder builder)
    {
        builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
    }
}
