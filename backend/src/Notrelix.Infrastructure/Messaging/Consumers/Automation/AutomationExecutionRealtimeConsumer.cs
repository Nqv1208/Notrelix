using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Automation.Realtime;

namespace Notrelix.Infrastructure.Messaging.Consumers.Automation;

/// <summary>
/// Thin inbound adapter that turns a run's state change into a notify-only Board frame, so an open run log refetches without a
/// reload. The frame is derived from the stored run, never from the message text, and viewers read the log over REST.
/// </summary>
[OrderingNotApplicable("Notify-only fan-out: the gateway allocates the per-stream version at publish and clients refetch the durable run log, so arrival order cannot corrupt state.")]
public sealed class AutomationExecutionRealtimeConsumer : IConsumer<AutomationExecutionChangedV1>
{
    private readonly AutomationExecutionRealtime _realtime;
    private readonly IRealtimePublisher _publisher;

    public AutomationExecutionRealtimeConsumer(AutomationExecutionRealtime realtime, IRealtimePublisher publisher)
    {
        _realtime = realtime;
        _publisher = publisher;
    }

    public async Task Consume(ConsumeContext<AutomationExecutionChangedV1> context)
    {
        var frame = await _realtime.FrameAsync(context.Message, context.CancellationToken);
        if (frame is not null) await _publisher.PublishAsync(frame, context.CancellationToken);
    }
}

public sealed class AutomationExecutionRealtimeConsumerDefinition : ConsumerDefinition<AutomationExecutionRealtimeConsumer>
{
    public AutomationExecutionRealtimeConsumerDefinition()
    {
        EndpointName = "notrelix-automation-execution-realtime-v1";
        ConcurrentMessageLimit = 8;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<AutomationExecutionRealtimeConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 16;
        endpointConfigurator.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(200)));
    }
}
