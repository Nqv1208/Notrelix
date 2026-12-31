using Notrelix.Application.Features.Integrations.Public.SlackMessaging;
using Notrelix.Application.Features.Automation.Ports;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.Commands;
using Notrelix.Infrastructure.Integrations.Connections;
using Notrelix.Infrastructure.Integrations.Providers;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure;

public static class IntegrationsRegistration
{
    public static IServiceCollection AddIntegrations(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<IntegrationsOptions>()
            .Bind(configuration.GetSection(IntegrationsOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<IntegrationsOptions>, IntegrationsOptionsValidator>();
        services.AddSingleton<IntegrationProviderSettings>();
        services.AddSingleton<IIntegrationProviderSettings>(sp => sp.GetRequiredService<IntegrationProviderSettings>());
        services.AddHttpClient<IIntegrationOAuthClient, IntegrationOAuthClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddHttpClient<IIntegrationProviderGrantRevoker, IntegrationProviderGrantRevoker>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddSingleton<IIntegrationOAuthStateProtector, IntegrationOAuthStateProtector>();
        services.AddScoped<IIntegrationConnectionActivityReader, IntegrationConnectionActivityReader>();
        services.AddSingleton<IWebhookTargetPolicy, WebhookTargetPolicy>();
        services.AddScoped<OutboundWebhookSender>();
        services.AddHttpClient(OutboundWebhookSender.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var policy = (WebhookTargetPolicy)sp.GetRequiredService<IWebhookTargetPolicy>();
                var options = sp.GetRequiredService<IOptions<IntegrationsOptions>>().Value.Webhook;
                return new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseProxy = false,
                    ConnectTimeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
                    ConnectCallback = (context, ct) => OutboundWebhookSender.ConnectAsync(context, policy.AllowPrivate, ct),
                };
            })
            .ConfigureHttpClient((sp, client) =>
                client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<IntegrationsOptions>>().Value.Webhook.TimeoutSeconds));

        services
            .AddOptions<N8nOptions>()
            .Bind(configuration.GetSection("N8n"))
            .Validate(
                o => !o.Enabled || !string.IsNullOrWhiteSpace(o.InternalBaseUrl),
                "N8n:InternalBaseUrl is required when N8n:Enabled is true.")
            .Validate(
                o => !o.Enabled || !string.IsNullOrWhiteSpace(o.WebhookSecret),
                "N8n:WebhookSecret is required when N8n:Enabled is true.")
            .Validate(
                o => o.SignatureToleranceSeconds > 0,
                "N8n:SignatureToleranceSeconds must be greater than 0.")
            .Validate(
                o => o.ProviderEffectClaimStaleAfterSeconds > 0,
                "N8n:ProviderEffectClaimStaleAfterSeconds must be greater than 0.")
            .Validate(
                o => o.ProviderEffectClaimStaleAfterSeconds > N8nOptions.HttpClientTimeoutSeconds,
                "N8n:ProviderEffectClaimStaleAfterSeconds must exceed the provider call timeout "
                    + $"({N8nOptions.HttpClientTimeoutSeconds}s) so an active attempt is never classified as residue.")
            .ValidateOnStart();

        var n8nOptions = configuration
            .GetSection("N8n")
            .Get<N8nOptions>() ?? new N8nOptions();

        if (n8nOptions.Enabled)
        {
            services.AddHttpClient<IN8nClient, N8nClient>((_, client) =>
            {
                client.BaseAddress = new Uri(n8nOptions.InternalBaseUrl);
                client.Timeout = TimeSpan.FromSeconds(N8nOptions.HttpClientTimeoutSeconds);
            });
        }
        else
        {
            services.AddTransient<IN8nClient, NoopN8nClient>();
        }

        // Integrations-owned public webhook action (producer-owned surface)
        services.AddOptions<CalendarWebhookOptions>()
            .Bind(configuration.GetSection(CalendarWebhookOptions.SectionName))
            .Validate(
                options => options.Providers.All(entry => !entry.Value.Enabled || !string.IsNullOrWhiteSpace(entry.Value.SharedSecret)),
                "An enabled calendar webhook provider requires a configured shared secret.")
            .ValidateOnStart();
        services.AddScoped<Notrelix.Application.Features.Integrations.Public.Webhooks.ICalendarWebhookVerifier, Notrelix.Infrastructure.Integrations.Webhooks.CalendarWebhookVerifier>();
        services.AddScoped<Notrelix.Application.Features.Integrations.Public.Webhooks.ICalendarWebhookIntake, Notrelix.Infrastructure.Integrations.Webhooks.CalendarWebhookIntake>();
        services.AddScoped<Notrelix.Application.Features.Integrations.Abstractions.ICalendarWebhookBindingResolver, Notrelix.Infrastructure.Integrations.Webhooks.CalendarWebhookBindingResolver>();
        services.AddScoped<IN8nWebhookActions>(sp =>
            new N8nWebhookActions(sp.GetRequiredService<IN8nClient>()));
        services.AddHttpClient<ISlackMessageActions, Notrelix.Infrastructure.Integrations.Slack.SlackMessageActions>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<IRepositoryWebhookBinding, Notrelix.Infrastructure.Integrations.GitHub.RepositoryWebhookBinding>();
        services.AddScoped<IRepositoryWebhookSecrets, Notrelix.Infrastructure.Integrations.GitHub.RepositoryWebhookSecrets>();
        services.AddHttpClient<IGitHubClient, Notrelix.Infrastructure.Integrations.GitHub.GitHubClient>(client =>
            client.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient<ICalendarProviderClient, Notrelix.Infrastructure.Integrations.Calendar.GoogleCalendarProviderClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(20);
        });
        services.AddScoped<IAutomationSlackConnectionCheck, Notrelix.Infrastructure.Integrations.Slack.AutomationSlackConnectionCheck>();

        return services;
    }
}
