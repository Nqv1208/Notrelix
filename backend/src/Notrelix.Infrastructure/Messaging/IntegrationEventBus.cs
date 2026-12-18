using System.Collections.Concurrent;
using System.Linq.Expressions;

namespace Notrelix.Infrastructure.Messaging;

public sealed class IntegrationEventBus : IIntegrationEventBus
{
    private readonly IPublishEndpoint _publishEndpoint;

    private static readonly ConcurrentDictionary<Type, Func<IntegrationEventBus, IIntegrationEvent, string?, long, CancellationToken, Task>> Publishers = new();

    public IntegrationEventBus(IPublishEndpoint publishEndpoint)
    {
        _publishEndpoint = publishEndpoint;
    }

    public Task PublishAsync<T>(
        T integrationEvent,
        CancellationToken cancellationToken = default)
        where T : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (typeof(T) == typeof(IIntegrationEvent))
        {
            throw new InvalidOperationException(
                "Cannot publish base IIntegrationEvent. A concrete integration event type is required.");
        }

        return PublishTypedAsync(integrationEvent, null, 0, cancellationToken);
    }

    public Task PublishAsync(
        IIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
        => PublishCoreAsync(integrationEvent, null, 0, cancellationToken);

    public Task PublishAsync(
        IIntegrationEvent integrationEvent,
        string streamKey,
        long streamVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(streamKey);
        return PublishCoreAsync(integrationEvent, streamKey, streamVersion, cancellationToken);
    }

    private Task PublishCoreAsync(
        IIntegrationEvent integrationEvent,
        string? streamKey,
        long streamVersion,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var eventType = integrationEvent.GetType();

        if (eventType == typeof(IIntegrationEvent))
        {
            throw new InvalidOperationException(
                "Cannot publish base IIntegrationEvent. A concrete integration event type is required.");
        }

        var publisher = Publishers.GetOrAdd(eventType, CreatePublisher);

        return publisher(this, integrationEvent, streamKey, streamVersion, cancellationToken);
    }

    private Task PublishTypedAsync<T>(
        T message,
        string? streamKey,
        long streamVersion,
        CancellationToken cancellationToken)
        where T : IIntegrationEvent
    {
        if (streamKey is null)
            return _publishEndpoint.Publish(message, cancellationToken);

        // An ordered consumer reads the stream position from these headers (OrderedDeliveryConsumeFilter).
        return _publishEndpoint.Publish(message, typeof(T), Pipe.Execute<PublishContext>(ctx =>
        {
            ctx.Headers.Set(OrderedStreamResolver.StreamKeyHeader, streamKey);
            ctx.Headers.Set(OrderedStreamResolver.StreamVersionHeader, streamVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }), cancellationToken);
    }

    private static Func<IntegrationEventBus, IIntegrationEvent, string?, long, CancellationToken, Task> CreatePublisher(Type eventType)
    {
        var method = typeof(IntegrationEventBus)
            .GetMethod(
                nameof(PublishTypedAsync),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            ?? throw new InvalidOperationException(
                $"Could not find {nameof(PublishTypedAsync)} method.");

        var genericMethod = method.MakeGenericMethod(eventType);

        var busParameter = Expression.Parameter(typeof(IntegrationEventBus), "bus");
        var messageParameter = Expression.Parameter(typeof(IIntegrationEvent), "message");
        var streamKeyParameter = Expression.Parameter(typeof(string), "streamKey");
        var streamVersionParameter = Expression.Parameter(typeof(long), "streamVersion");
        var cancellationTokenParameter = Expression.Parameter(typeof(CancellationToken), "cancellationToken");

        var call = Expression.Call(
            busParameter,
            genericMethod,
            Expression.Convert(messageParameter, eventType),
            streamKeyParameter,
            streamVersionParameter,
            cancellationTokenParameter);

        return Expression
            .Lambda<Func<IntegrationEventBus, IIntegrationEvent, string?, long, CancellationToken, Task>>(
                call,
                busParameter,
                messageParameter,
                streamKeyParameter,
                streamVersionParameter,
                cancellationTokenParameter)
            .Compile();
    }
}
