using System.Globalization;
using System.Text.Json;
using Notrelix.Infrastructure.Messaging.Options;

namespace Notrelix.Infrastructure.Messaging;

/// <summary>A message for an ordered consumer arrived without the stream position its producer must set.</summary>
public sealed class OrderedDeliveryException(string message) : InvalidOperationException(message);

/// <summary>
/// Delivers the events of one stream to an ordered consumer (<see cref="OrderedDeliveryAttribute"/>) in version order. Sits
/// after the tenant filter and before the deduplication filter: a parked event has not been claimed, so when it is sent back
/// to this endpoint the deduplication filter treats it as a first delivery.
/// <list type="bullet">
/// <item>version = cursor + 1: delivered; the cursor moves after the consumer succeeded, then a parked successor is released.</item>
/// <item>version &lt;= cursor: a duplicate, dropped (and a parked successor is released, which heals a crash after the cursor moved).</item>
/// <item>version &gt; cursor + 1: parked durably and acknowledged; released when the gap closes, dead-lettered by the gap sweeper
/// after <see cref="OrderedDeliveryOptions.GapTimeoutSeconds"/>.</item>
/// </list>
/// A crash after the consumer ran and before the cursor moved redelivers the event; the deduplication filter then skips the
/// effect and the cursor moves. Endpoints that are not ordered pass through untouched.
/// </summary>
public sealed class OrderedDeliveryConsumeFilter<T> : IFilter<ConsumeContext<T>>
    where T : class
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly IConsumerRegistry _registry;
    private readonly IOrderedStreamStore _store;
    private readonly IDateTimeProvider _clock;
    private readonly OrderedDeliveryOptions _options;
    private readonly ILogger<OrderedDeliveryConsumeFilter<T>> _logger;

    public OrderedDeliveryConsumeFilter(
        IConsumerRegistry registry,
        IOrderedStreamStore store,
        IDateTimeProvider clock,
        ILogger<OrderedDeliveryConsumeFilter<T>> logger,
        IOptions<OrderedDeliveryOptions>? options = null)
    {
        _registry = registry;
        _store = store;
        _clock = clock;
        _logger = logger;
        _options = options?.Value ?? new OrderedDeliveryOptions();
    }

    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        var consumer = ExtractConsumerName(context);
        if (context.Message is not IIntegrationEvent integrationEvent || !_registry.RequiresOrdering(consumer))
        {
            await next.Send(context);
            return;
        }

        var (streamKey, version) = ReadPosition(context, integrationEvent, consumer);
        var ct = context.CancellationToken;
        var cursor = await _store.GetCursorAsync(consumer, streamKey, ct);

        if (version <= cursor)
        {
            _logger.LogDebug(
                "Ordered delivery: {ConsumerName} dropped duplicate {EventId} of {StreamKey} v{Version} (cursor {Cursor})",
                consumer, integrationEvent.EventId, streamKey, version, cursor);
            await ReleaseNextAsync(context, consumer, streamKey, cursor);
            return;
        }

        if (version == cursor + 1)
        {
            await next.Send(context);
            await _store.AdvanceAsync(consumer, streamKey, version, _clock.UtcNow, ct);
            await ReleaseNextAsync(context, consumer, streamKey, version);
            return;
        }

        var outcome = await _store.ParkAsync(
            new ParkedEventRecord(
                consumer, streamKey, version, integrationEvent.EventId, integrationEvent.MessageName, integrationEvent.SchemaVersion,
                integrationEvent.WorkspaceId, JsonSerializer.Serialize(context.Message, JsonOptions)),
            _options.MaxParkedPerStream, _clock.UtcNow, ct);
        if (outcome == ParkOutcome.CapExceeded)
        {
            _logger.LogWarning(
                "Ordered delivery: {ConsumerName} dead-lettered {EventId} of {StreamKey} v{Version}: {Reason} (cursor {Cursor})",
                consumer, integrationEvent.EventId, streamKey, version, ParkedEventDeadLetterReasons.ParkedCapExceeded, cursor);
            return;
        }

        _logger.LogWarning(
            "Ordered delivery: gap on {StreamKey} for {ConsumerName}: parked {EventId} v{Version}, expected v{Expected}",
            streamKey, consumer, integrationEvent.EventId, version, cursor + 1);

        // A delivery that finished while this one was parking looked for its successor before the park landed.
        var latest = await _store.GetCursorAsync(consumer, streamKey, ct);
        if (latest >= version - 1)
        {
            await ReleaseNextAsync(context, consumer, streamKey, latest);
        }
    }

    /// <summary>Sends the parked event that follows <paramref name="cursor"/> back to this consumer's own endpoint, then forgets it.</summary>
    private async Task ReleaseNextAsync(ConsumeContext<T> context, string consumer, string streamKey, long cursor)
    {
        var ct = context.CancellationToken;
        var next = cursor + 1;
        var parked = await _store.FindParkedAsync(consumer, streamKey, next, ct);
        if (parked is null)
        {
            return;
        }

        var message = JsonSerializer.Deserialize<T>(parked.PayloadJson, JsonOptions)
            ?? throw new OrderedDeliveryException($"Parked event {parked.EventId} of {streamKey} v{next} did not deserialize as {typeof(T).Name}.");
        var endpoint = await context.GetSendEndpoint(context.ReceiveContext.InputAddress);
        await endpoint.Send(message, Pipe.Execute<SendContext<T>>(send =>
        {
            send.Headers.Set(OrderedStreamResolver.StreamKeyHeader, streamKey);
            send.Headers.Set(OrderedStreamResolver.StreamVersionHeader, next.ToString(CultureInfo.InvariantCulture));
        }), ct);
        await _store.DeleteParkedAsync(consumer, streamKey, next, ct);

        _logger.LogInformation(
            "Ordered delivery: released parked {EventId} of {StreamKey} v{Version} to {ConsumerName}",
            parked.EventId, streamKey, next, consumer);
    }

    private static (string StreamKey, long Version) ReadPosition(ConsumeContext<T> context, IIntegrationEvent integrationEvent, string consumer)
    {
        if (context.Headers.TryGetHeader(OrderedStreamResolver.StreamKeyHeader, out var key) && key is string streamKey && streamKey.Length > 0
            && context.Headers.TryGetHeader(OrderedStreamResolver.StreamVersionHeader, out var raw)
            && long.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            && version >= 1)
        {
            return (streamKey, version);
        }

        throw new OrderedDeliveryException(
            $"{consumer} is an ordered consumer but {integrationEvent.MessageName} {integrationEvent.EventId} carries no stream key and version; " +
            "its event type needs [OrderedStream] and its producer must write the outbox stream.");
    }

    public void Probe(ProbeContext context)
    {
        context.CreateFilterScope("orderedDeliveryConsumeFilter");
    }

    private static string ExtractConsumerName(ConsumeContext<T> context)
    {
        var inputAddress = context.ReceiveContext.InputAddress;
        if (inputAddress is not null)
        {
            var segments = inputAddress.AbsolutePath.Trim('/').Split('/');
            return segments.Length > 0 ? segments[^1] : $"consumer:{typeof(T).Name}";
        }

        return $"consumer:{typeof(T).Name}";
    }
}
