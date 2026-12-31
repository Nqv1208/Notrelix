using Notrelix.Application.Common.Exceptions;
using Notrelix.Domain.Common.Exceptions;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Messaging.Options;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure;

public static class MessagingRegistration
{
    internal static readonly TimeSpan MaxRetryInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Bus wiring. Consumers are registered only with the <c>worker</c> role, so an api or realtime
    /// process publishes through the bus but creates no receive endpoints.
    /// </summary>
    public static IServiceCollection AddMessaging(
        this IServiceCollection services, IConfiguration configuration, RuntimeRoles? roles = null)
    {
        var runsWorker = (roles ?? RuntimeRoles.All).RunsWorker;

        services.AddScoped<Notrelix.Infrastructure.Messaging.Consumers.Collaboration.ItemFollowerNotifier>();
        services.AddScoped<Notrelix.Infrastructure.Messaging.Consumers.Collaboration.CommentThreadNotifier>();
        services.AddScoped<Notrelix.Infrastructure.Messaging.Consumers.Collaboration.ItemAudience>();
        services.AddScoped<Notrelix.Infrastructure.Messaging.Consumers.Collaboration.ItemActivityRecorder>();
        services.AddScoped<Notrelix.Infrastructure.Messaging.Consumers.Integrations.WebhookEventFanOut>();
        services.AddScoped<Notrelix.Infrastructure.Messaging.Consumers.Chat.ChatUnreadFanOut>();

        // Domain -> integration event mappers (order preserved for composite aggregation).
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Identity.UserEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Workspaces.WorkspaceEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.BoardEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Governance.PermissionEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Documents.PageEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Collaboration.CommentEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Collaboration.CollaborationFactEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatMessageEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatPinEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatReactionEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatMessageAttachmentEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatPermissionsEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatSlowModeEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatLinkEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatRetentionEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatCallEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatCallParticipantRevokedEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Chat.ChatCallParticipantPermissionChangedEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Billing.SubscriptionEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Billing.BillingFactEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Automation.AutomationExecutionEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.BoardItemMemberAssignedEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.BoardItemOwnersRemindedEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.BoardItemLifecycleEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.BoardItemDatesEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.BoardItemLabelEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.BoardItemChecklistEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.ApprovalEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.WorkManagement.FormSubmissionEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Integrations.IntegrationConnectionEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Integrations.IntegrationConnectionExpiredEventMapper>();
        services.AddScoped<IIntegrationEventMapper, Notrelix.Application.EventMappers.Integrations.IntegrationConnectionChangedEventMapper>();
        services.AddScoped<IIntegrationEventMapper, CompositeIntegrationEventMapper>();

        // Integration event catalog (immutable, throws on unknown types).
        services.AddSingleton<IIntegrationEventCatalog>(_ => IntegrationEventCatalog.FromAppDomain());

        // Message deduplication store (Application abstraction -> Infrastructure implementation).
        services.AddScoped<IMessageDeduplicationStore, MessageDeduplicationStore>();
        // Consumer-owned claim protocol (n8n dispatch prepare/effect/settle).
        services.AddScoped<IProviderEffectClaimStore, MessageDeduplicationStore>();

        // Consumer registry (immutable catalog of all registered consumers).
        services.AddSingleton<IConsumerRegistry>(
        new ConsumerRegistry(ConsumerRegistrySetup.GetConsumerDefinitions()));

        services
            .AddOptions<MessageDeduplicationOptions>()
            .Bind(configuration.GetSection(MessageDeduplicationOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<MessageDeduplicationOptions>, MessageDeduplicationOptionsValidator>();

        // Ordered delivery: durable per-consumer stream cursor and parked events (worker login).
        services.AddScoped<IOrderedStreamStore, Notrelix.Infrastructure.Data.Messaging.PostgresOrderedStreamStore>();
        services.AddOptions<OrderedDeliveryOptions>().Bind(configuration.GetSection(OrderedDeliveryOptions.SectionName));

        var transport = configuration["Messaging:Transport"] ?? "InMemory";
        var endpointPrefix = configuration["Messaging:EndpointPrefix"] ?? "notrelix";

        services.AddOptions<MessagingEndpointOptions>().Configure(options =>
        {
            options.Transport = transport;
            options.EndpointPrefix = endpointPrefix;
        });

        switch (transport)
        {
            case "InMemory":
            case "MassTransitInMemory":
                services.AddMassTransit(cfg =>
                {
                    cfg.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(endpointPrefix, false));
                    if (runsWorker)
                    {
                        cfg.AddConsumers(typeof(MessagingRegistration).Assembly);
                    }

                    cfg.UsingInMemory((ctx, mem) =>
                    {
                        mem.UseConsumeFilter(typeof(WorkerPrincipalConsumeFilter<>), ctx);
                        mem.UseConsumeFilter(typeof(TenantContextConsumeFilter<>), ctx);
                        mem.UseConsumeFilter(typeof(OrderedDeliveryConsumeFilter<>), ctx);
                        mem.UseConsumeFilter(typeof(DeduplicationConsumeFilter<>), ctx);
                        mem.ConfigureEndpoints(ctx);
                    });
                });

                services.AddScoped<IIntegrationEventBus, IntegrationEventBus>();
                break;

            case "RabbitMQ":
                services.AddOptions<RabbitMqOptions>()
                    .Bind(configuration.GetSection("Messaging:RabbitMQ"))
                    .ValidateDataAnnotations()
                    .ValidateOnStart();

                services.AddMassTransit(cfg =>
                {
                    cfg.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("notrelix", false));
                    if (runsWorker)
                    {
                        cfg.AddConsumers(typeof(MessagingRegistration).Assembly);
                    }

                    cfg.UsingRabbitMq((ctx, rbt) =>
                    {
                        var opts = ctx.GetRequiredService<IOptions<RabbitMqOptions>>().Value;

                        var vhostPath = string.IsNullOrEmpty(opts.VHost) || opts.VHost == "/"
                            ? ""
                            : $"/{opts.VHost.TrimStart('/')}";
                        var hostUri = new Uri($"rabbitmq://{opts.Host}:{opts.Port}{vhostPath}");

                        rbt.Host(hostUri, h =>
                        {
                            h.Username(opts.Username);
                            h.Password(opts.Password);
                            if (opts.UseSsl) h.UseSsl();
                        });

                        rbt.UseMessageRetry(r =>
                        {
                            r.Exponential(
                                retryLimit: opts.RetryCount,
                                minInterval: TimeSpan.FromMilliseconds(opts.RetryIntervalMs),
                                maxInterval: MaxRetryInterval,
                                intervalDelta: TimeSpan.FromSeconds(2));
                            r.Ignore<ArgumentException>();
                            r.Ignore<DomainException>();
                            r.Ignore<NotFoundException>();
                            r.Ignore<ForbiddenException>();
                            r.Ignore<Domain.Common.Exceptions.BusinessRuleException>();
                        });

                        rbt.UseCircuitBreaker(cb =>
                        {
                            cb.TrackingPeriod = TimeSpan.FromMinutes(1);
                            cb.TripThreshold = opts.CircuitBreakerTripThreshold;
                            cb.ActiveThreshold = opts.CircuitBreakerActiveThreshold;
                            cb.ResetInterval = TimeSpan.FromMinutes(opts.CircuitBreakerResetIntervalMinutes);
                        });

                        rbt.UseConsumeFilter(typeof(WorkerPrincipalConsumeFilter<>), ctx);
                        rbt.UseConsumeFilter(typeof(TenantContextConsumeFilter<>), ctx);
                        rbt.UseConsumeFilter(typeof(OrderedDeliveryConsumeFilter<>), ctx);
                        rbt.UseConsumeFilter(typeof(DeduplicationConsumeFilter<>), ctx);

                        rbt.PrefetchCount = opts.PrefetchCount;

                        rbt.ConfigureEndpoints(ctx);
                    });
                });

                services.AddScoped<IIntegrationEventBus, IntegrationEventBus>();
                break;

            case "Kafka":
                throw new InvalidOperationException(
                    "Messaging transport 'Kafka' is declared but not implemented yet. " +
                    "Use InMemory for current runtime or implement Kafka adapter first.");

            case "None":
                if (!IsDevelopment(configuration))
                {
                    throw new InvalidOperationException(
                        "Messaging:Transport=None is only allowed in Development. " +
                        "Set Messaging:Transport to InMemory/RabbitMQ/Kafka in staging/production.");
                }
                services.AddScoped<IIntegrationEventBus>(_ => new DevNullIntegrationEventBus());
                break;

            default:
                throw new InvalidOperationException(
                    $"Unknown Messaging:Transport '{transport}'. " +
                    "Valid values: InMemory, RabbitMQ, Kafka, None.");
        }

        return services;
    }

    private static bool IsDevelopment(IConfiguration configuration)
    {
        var env = configuration["DOTNET_ENVIRONMENT"]
               ?? configuration["ASPNETCORE_ENVIRONMENT"];
        return string.Equals(env, "Development", StringComparison.OrdinalIgnoreCase);
    }
}

file sealed class DevNullIntegrationEventBus : IIntegrationEventBus
{
    public Task PublishAsync<T>(T integrationEvent, CancellationToken cancellationToken = default) where T : IIntegrationEvent
        => Task.CompletedTask;

    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
