using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Realtime;
using Notrelix.Application.Features.Workspaces.Public.Members;

namespace Notrelix.Infrastructure.Messaging.Consumers.Integrations;

/// <summary>
/// Thin inbound adapter that tells the open Integrations page of each Owner and Admin to read again (UC-INT-K04). Who they are
/// is read when the frame is sent, so a person who lost the role gets nothing.
/// </summary>
[OrderingNotApplicable("Notify-only fan-out: the gateway allocates the per-stream version at publish and clients read the durable state, so arrival order cannot corrupt state.")]
public sealed class IntegrationConnectionRealtimeConsumer : IConsumer<IntegrationConnectionChangedV1>
{
    private readonly IWorkspaceMemberFacts _members;
    private readonly IRealtimePublisher _publisher;

    public IntegrationConnectionRealtimeConsumer(IWorkspaceMemberFacts members, IRealtimePublisher publisher)
    {
        _members = members;
        _publisher = publisher;
    }

    public async Task Consume(ConsumeContext<IntegrationConnectionChangedV1> context)
    {
        if (context.Message.WorkspaceId is not { } workspaceId || workspaceId == Guid.Empty) return;

        foreach (var administratorId in await _members.ListActiveAdministratorIdsAsync(workspaceId, context.CancellationToken))
            await _publisher.PublishAsync(
                IntegrationRealtime.Frame(context.Message, workspaceId, administratorId), context.CancellationToken);
    }
}

public sealed class IntegrationConnectionRealtimeConsumerDefinition : ConsumerDefinition<IntegrationConnectionRealtimeConsumer>
{
    public IntegrationConnectionRealtimeConsumerDefinition()
    {
        EndpointName = "notrelix-integrations-connection-realtime-v1";
        ConcurrentMessageLimit = 8;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<IntegrationConnectionRealtimeConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 16;
        endpointConfigurator.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(200)));
    }
}
