using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Infrastructure.Documents.Collab;

namespace Notrelix.Infrastructure;

/// <summary>Live co-editing: settings (off by default), ticket signing, single-use guard and the page collab lock.</summary>
public static class CollabRegistration
{
    public static IServiceCollection AddCollab(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CollabOptions>()
            .Bind(configuration.GetSection(CollabOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<CollabOptions>, CollabOptionsValidator>();
        services.AddSingleton<ICollabSettings>(sp => sp.GetRequiredService<IOptions<CollabOptions>>().Value);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ICollabTicketService, HmacCollabTicketService>();
        services.AddSingleton<ICollabTicketReplayGuard, RedisCollabTicketReplayGuard>();
        services.AddScoped<IPageCollabWriteLock, PostgresPageCollabWriteLock>();
        return services;
    }
}
