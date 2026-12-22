using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Calendar.Processing;

namespace Notrelix.Infrastructure.Messaging.Consumers.Integrations;

/// <summary>
/// Runs one calendar sync (UC-INT-H04) under the workspace tenant the receive pipeline restored. The consumer owns no rules: the
/// Application use case reads the provider and reconciles, saving each page with its read position, and the run's state lives on the
/// binding. A redelivered message whose run no longer holds the binding is a no-op. Nothing secret is in the message or the log.
/// </summary>
[OrderingNotApplicable("Each message is one run identified by the binding's run id; a run that no longer holds the binding does nothing.")]
public sealed class CalendarSyncRequestedConsumer(CalendarSyncUseCase useCase, ILogger<CalendarSyncRequestedConsumer> logger)
    : IConsumer<CalendarSyncRequestedV1>
{
    public async Task Consume(ConsumeContext<CalendarSyncRequestedV1> context)
    {
        var message = context.Message;
        var outcome = await useCase.RunAsync(message.IntegrationId, message.RunId, context.CancellationToken);
        logger.LogInformation("Calendar sync run {RunId} on {IntegrationId} ended {Outcome}", message.RunId, message.IntegrationId, outcome);
    }
}

public sealed class CalendarSyncRequestedConsumerDefinition : ConsumerDefinition<CalendarSyncRequestedConsumer>
{
    public CalendarSyncRequestedConsumerDefinition()
    {
        EndpointName = "notrelix-integrations-calendar-sync-requested-v1";
        ConcurrentMessageLimit = 2;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<CalendarSyncRequestedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 4;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(2, TimeSpan.FromSeconds(1));
            r.Ignore<ArgumentException>();
        });
    }
}
