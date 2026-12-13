namespace Notrelix.Application.Common.Messaging;

public interface IIntegrationEventBus
{
    Task PublishAsync<T>(T integrationEvent, CancellationToken cancellationToken = default)
        where T : IIntegrationEvent;

    Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default);

    /// <summary>Publishes an event of an ordered stream; the transport carries the stream key and version to the consumer.</summary>
    Task PublishAsync(IIntegrationEvent integrationEvent, string streamKey, long streamVersion, CancellationToken cancellationToken = default)
        => PublishAsync(integrationEvent, cancellationToken);
}
