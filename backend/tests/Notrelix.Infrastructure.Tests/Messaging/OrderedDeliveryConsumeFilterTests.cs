using System.Collections;
using System.Text.Json;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Messaging.Options;

namespace Notrelix.Infrastructure.Tests.Messaging;

/// <summary>
/// Ordered delivery of one stream to an ordered consumer: in order, an early event parked and released when the gap closes,
/// a duplicate dropped, a gap that never closes dead-lettered after the timeout, and an order-insensitive endpoint untouched.
/// The endpoint is simulated: whatever the filter sends back to its own input address is queued and delivered again.
/// </summary>
public sealed class OrderedDeliveryConsumeFilterTests
{
    private const string OrderedEndpoint = "notrelix-test-ordered-v1";
    private const string PlainEndpoint = "notrelix-test-plain-v1";
    private const string Stream = "Call:0a0b";
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeClock _clock = new(T0);
    private readonly FakeStore _store = new();
    private readonly Queue<(PermissionChanged Message, string Key, string Version)> _redeliveries = new();
    private readonly List<long> _applied = [];
    private readonly OrderedDeliveryOptions _options = new() { MaxParkedPerStream = 3, GapTimeoutSeconds = 300 };

    private static ConsumerRegistry Registry() => new(
    [
        new ConsumerDefinition { ConsumerName = "Ordered", EventName = "test.ordered", EndpointName = OrderedEndpoint, OrderingRequired = true, Maturity = ConsumerMaturity.Implemented },
        new ConsumerDefinition { ConsumerName = "Plain", EventName = "test.ordered", EndpointName = PlainEndpoint, Maturity = ConsumerMaturity.Implemented },
    ]);

    [Fact]
    public async Task InOrder_EveryEventIsApplied_AndTheCursorFollows()
    {
        await DeliverAsync(1);
        await DeliverAsync(2);
        await DeliverAsync(3);

        _applied.Should().Equal(1, 2, 3);
        _store.Cursor(OrderedEndpoint, Stream).Should().Be(3);
        _store.ParkedCount.Should().Be(0);
    }

    [Fact]
    public async Task EarlyEvent_IsParked_NotApplied_AndReleasedInOrderWhenTheGapCloses()
    {
        await DeliverAsync(3);
        await DeliverAsync(2);

        _applied.Should().BeEmpty("neither 2 nor 3 may be applied before 1");
        _store.ParkedCount.Should().Be(2);
        _redeliveries.Should().BeEmpty("nothing is released while the gap is open");

        await DeliverAsync(1);
        await DrainAsync();

        _applied.Should().Equal(1, 2, 3);
        _store.Cursor(OrderedEndpoint, Stream).Should().Be(3);
        _store.ParkedCount.Should().Be(0, "released events are forgotten");
    }

    [Fact]
    public async Task ReleasedEvent_ReturnsToTheSameEndpointWithItsStreamPosition_AndItsOriginalPayload()
    {
        await DeliverAsync(2, canPublish: false);
        await DeliverAsync(1);

        var released = _redeliveries.Should().ContainSingle().Subject;
        released.Key.Should().Be(Stream);
        released.Version.Should().Be("2");
        released.Message.CanPublish.Should().BeFalse("the parked payload survives the round trip");
    }

    [Fact]
    public async Task Duplicate_IsDropped_WithoutApplyingAgain()
    {
        await DeliverAsync(1);
        await DeliverAsync(2);
        await DeliverAsync(1);
        await DeliverAsync(2);

        _applied.Should().Equal(1, 2);
        _store.Cursor(OrderedEndpoint, Stream).Should().Be(2);
    }

    [Fact]
    public async Task DuplicateOfTheLastApplied_ReleasesAParkedSuccessor_HealingACrashBeforeTheRelease()
    {
        await DeliverAsync(1);
        await _store.ParkAsync(Parked(2), 10, _clock.UtcNow, CancellationToken.None); // 2 arrived early and its release was lost

        await DeliverAsync(1); // redelivery of 1 after the crash
        await DrainAsync();

        _applied.Should().Equal(1, 2);
    }

    [Fact]
    public async Task FailedConsumer_DoesNotMoveTheCursor_SoARedeliveryIsApplied()
    {
        var failing = () => DeliverAsync(1, fail: true);
        await failing.Should().ThrowAsync<InvalidOperationException>();
        _store.Cursor(OrderedEndpoint, Stream).Should().Be(0);

        await DeliverAsync(1);

        _applied.Should().Equal(1);
    }

    [Fact]
    public async Task GapThatNeverCloses_DeadLettersTheParkedEventAfterTheTimeout_AndALatePredecessorStillApplies()
    {
        await DeliverAsync(2);
        _clock.Advance(TimeSpan.FromSeconds(_options.GapTimeoutSeconds - 1));
        (await _store.DeadLetterExpiredAsync(_clock.UtcNow - TimeSpan.FromSeconds(_options.GapTimeoutSeconds), _clock.UtcNow, default))
            .Should().Be(0, "still within the timeout");

        _clock.Advance(TimeSpan.FromSeconds(2));
        (await _store.DeadLetterExpiredAsync(_clock.UtcNow - TimeSpan.FromSeconds(_options.GapTimeoutSeconds), _clock.UtcNow, default))
            .Should().Be(1);
        _store.DeadLetters.Should().ContainSingle().Which.Reason.Should().Be(ParkedEventDeadLetterReasons.GapTimeout);

        await DeliverAsync(1);
        await DrainAsync();

        _applied.Should().Equal(1);
        _store.Cursor(OrderedEndpoint, Stream).Should().Be(1, "the dead letter is never applied silently; requeue is an operator action");
    }

    [Fact]
    public async Task ParkedCap_DeadLettersTheEventBeyondIt_WithAReason()
    {
        await DeliverAsync(2);
        await DeliverAsync(3);
        await DeliverAsync(4);
        await DeliverAsync(5);

        _store.ParkedCount.Should().Be(3);
        _store.DeadLetters.Should().ContainSingle().Which.Should().Match<(long Version, string Reason)>(
            d => d.Version == 5 && d.Reason == ParkedEventDeadLetterReasons.ParkedCapExceeded);
        _applied.Should().BeEmpty();
    }

    [Fact]
    public async Task EventParkedWhileItsPredecessorFinished_IsReleasedByTheParkingDelivery()
    {
        // 1 finishes (cursor 1) after 2 read cursor 0 but before 2 parked: 1's release found nothing, so 2 must release itself.
        _store.OnPark = () => _store.AdvanceAsync(OrderedEndpoint, Stream, 1, T0, default).GetAwaiter().GetResult();

        await DeliverAsync(2);
        await DrainAsync();

        _applied.Should().Equal(2);
    }

    [Fact]
    public async Task MissingStreamPosition_OnAnOrderedEndpoint_IsRefused()
    {
        var act = () => DeliverAsync(1, withHeaders: false);

        await act.Should().ThrowAsync<OrderedDeliveryException>().WithMessage("*no stream key and version*");
        _applied.Should().BeEmpty();
    }

    [Fact]
    public async Task NonOrderedEndpoint_PassesThroughUntouched()
    {
        await DeliverAsync(5, endpoint: PlainEndpoint, withHeaders: false);

        _applied.Should().Equal(0);
        _store.ParkedCount.Should().Be(0);
        _store.Cursor(PlainEndpoint, Stream).Should().Be(0);
    }

    // ------------------------------------------------------------------ helpers

    private async Task DrainAsync()
    {
        var guard = 0;
        while (_redeliveries.TryDequeue(out var r) && guard++ < 50)
        {
            await DeliverAsync(long.Parse(r.Version), message: r.Message);
        }
    }

    private Task DeliverAsync(long version, bool canPublish = true, bool fail = false, bool withHeaders = true, string endpoint = OrderedEndpoint, PermissionChanged? message = null)
    {
        message ??= new PermissionChanged { EventId = Guid.NewGuid(), CanPublish = canPublish };
        var filter = new OrderedDeliveryConsumeFilter<PermissionChanged>(
            Registry(), _store, _clock, NullLogger<OrderedDeliveryConsumeFilter<PermissionChanged>>.Instance,
            Microsoft.Extensions.Options.Options.Create(_options));

        var headers = new FakeHeaders();
        if (withHeaders)
        {
            headers.Values[OrderedStreamResolver.StreamKeyHeader] = Stream;
            headers.Values[OrderedStreamResolver.StreamVersionHeader] = version.ToString();
        }

        var receive = new Mock<ReceiveContext>();
        receive.Setup(x => x.InputAddress).Returns(new Uri($"queue:{endpoint}"));

        var sendEndpoint = new Mock<ISendEndpoint>();
        sendEndpoint
            .Setup(x => x.Send(It.IsAny<PermissionChanged>(), It.IsAny<IPipe<SendContext<PermissionChanged>>>(), It.IsAny<CancellationToken>()))
            .Returns((PermissionChanged m, IPipe<SendContext<PermissionChanged>> pipe, CancellationToken _) =>
            {
                var sendHeaders = new FakeSendHeaders();
                var send = new Mock<SendContext<PermissionChanged>>();
                send.Setup(x => x.Headers).Returns(sendHeaders);
                pipe.Send(send.Object).GetAwaiter().GetResult();
                _redeliveries.Enqueue((m, sendHeaders.Values[OrderedStreamResolver.StreamKeyHeader], sendHeaders.Values[OrderedStreamResolver.StreamVersionHeader]));
                return Task.CompletedTask;
            });

        var context = new Mock<ConsumeContext<PermissionChanged>>();
        context.Setup(x => x.Message).Returns(message);
        context.Setup(x => x.CancellationToken).Returns(CancellationToken.None);
        context.Setup(x => x.ReceiveContext).Returns(receive.Object);
        context.Setup(x => x.Headers).Returns(headers);
        context.Setup(x => x.GetSendEndpoint(It.IsAny<Uri>())).ReturnsAsync(sendEndpoint.Object);

        var next = new Mock<IPipe<ConsumeContext<PermissionChanged>>>();
        next.Setup(x => x.Send(It.IsAny<ConsumeContext<PermissionChanged>>())).Returns(() =>
        {
            if (fail) throw new InvalidOperationException("consumer failed");
            _applied.Add(withHeaders ? version : 0);
            return Task.CompletedTask;
        });

        return filter.Send(context.Object, next.Object);
    }

    private static ParkedEventRecord Parked(long version) => new(
        OrderedEndpoint, Stream, version, Guid.NewGuid(), "test.ordered", 1, null,
        JsonSerializer.Serialize(new PermissionChanged { EventId = Guid.NewGuid() }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

    public sealed class PermissionChanged : IIntegrationEvent
    {
        public Guid EventId { get; set; }
        public Guid? SourceEventId { get; set; }
        public string MessageName { get; set; } = "test.ordered";
        public int SchemaVersion { get; set; } = 1;
        public Guid? AccountId { get; set; } = Guid.NewGuid();
        public Guid? WorkspaceId { get; set; } = Guid.NewGuid();
        public Guid? ActorUserId { get; set; }
        public Guid CorrelationId { get; set; } = Guid.NewGuid();
        public Guid? CausationId { get; set; }
        public DateTimeOffset OccurredAt { get; set; } = T0;
        public bool CanPublish { get; set; } = true;
    }

    private sealed class FakeClock(DateTimeOffset start) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; private set; } = start;
        public void Advance(TimeSpan by) => UtcNow += by;
    }

    private class FakeHeaders : Headers
    {
        public Dictionary<string, string> Values { get; } = [];
        public IEnumerator<HeaderValue> GetEnumerator() => Values.Select(v => new HeaderValue(v.Key, v.Value)).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public IEnumerable<KeyValuePair<string, object>> GetAll() => Values.Select(v => new KeyValuePair<string, object>(v.Key, v.Value));

        public bool TryGetHeader(string key, out object? value)
        {
            var found = Values.TryGetValue(key, out var text);
            value = text;
            return found;
        }

        public T? Get<T>(string key, T? defaultValue = null) where T : class => TryGetHeader(key, out var v) ? v as T : defaultValue;
        public T? Get<T>(string key, T? defaultValue = null) where T : struct => TryGetHeader(key, out var v) && v is T t ? t : defaultValue;
    }

    private sealed class FakeSendHeaders : FakeHeaders, SendHeaders
    {
        public void Set(string key, string? value) => Values[key] = value!;
        public void Set(string key, string? value, bool overwrite) => Values[key] = value!;
        public void Set(string key, object? value, bool overwrite = true) => Values[key] = Convert.ToString(value)!;
        public void Set(HeaderValue headerValue) => Values[headerValue.Key] = Convert.ToString(headerValue.Value)!;
    }

    /// <summary>In-memory twin of the Postgres store with the same semantics (conditional cursor, park once, cap, timeout).</summary>
    private sealed class FakeStore : IOrderedStreamStore
    {
        private readonly Dictionary<(string, string), long> _cursors = [];
        private readonly Dictionary<(string, string, long), (ParkedEventRecord Record, DateTimeOffset At)> _parked = [];
        public List<(long Version, string Reason)> DeadLetters { get; } = [];
        public Action? OnPark { get; set; }

        public int ParkedCount => _parked.Count;
        public long Cursor(string consumer, string stream) => _cursors.GetValueOrDefault((consumer, stream));

        public Task<long> GetCursorAsync(string consumerName, string streamKey, CancellationToken cancellationToken) =>
            Task.FromResult(Cursor(consumerName, streamKey));

        public Task AdvanceAsync(string consumerName, string streamKey, long version, DateTimeOffset now, CancellationToken cancellationToken)
        {
            _cursors[(consumerName, streamKey)] = Math.Max(Cursor(consumerName, streamKey), version);
            return Task.CompletedTask;
        }

        public Task<ParkOutcome> ParkAsync(ParkedEventRecord parked, int maxParkedPerStream, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var hook = OnPark;
            OnPark = null;
            hook?.Invoke();
            var key = (parked.ConsumerName, parked.StreamKey, parked.StreamVersion);
            if (_parked.ContainsKey(key)) return Task.FromResult(ParkOutcome.AlreadyParked);
            if (_parked.Count >= maxParkedPerStream)
            {
                DeadLetters.Add((parked.StreamVersion, ParkedEventDeadLetterReasons.ParkedCapExceeded));
                return Task.FromResult(ParkOutcome.CapExceeded);
            }

            _parked[key] = (parked, now);
            return Task.FromResult(ParkOutcome.Parked);
        }

        public Task<ParkedEventRecord?> FindParkedAsync(string consumerName, string streamKey, long version, CancellationToken cancellationToken) =>
            Task.FromResult(_parked.TryGetValue((consumerName, streamKey, version), out var p) ? p.Record : null);

        public Task DeleteParkedAsync(string consumerName, string streamKey, long version, CancellationToken cancellationToken)
        {
            _parked.Remove((consumerName, streamKey, version));
            return Task.CompletedTask;
        }

        public Task<int> DeadLetterExpiredAsync(DateTimeOffset parkedBefore, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var expired = _parked.Where(p => p.Value.At < parkedBefore).Select(p => p.Key).ToList();
            foreach (var key in expired)
            {
                DeadLetters.Add((key.Item3, ParkedEventDeadLetterReasons.GapTimeout));
                _parked.Remove(key);
            }

            return Task.FromResult(expired.Count);
        }
    }
}
