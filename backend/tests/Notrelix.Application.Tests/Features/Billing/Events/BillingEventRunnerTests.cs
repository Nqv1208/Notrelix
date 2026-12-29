using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Billing.Events;

namespace Notrelix.Application.Tests.Features.Billing.Events;

public class BillingEventRunnerTests
{
    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private sealed class FakeStore : IBillingEventStore
    {
        public List<Guid> Pending { get; } = [];
        public Dictionary<Guid, Func<BillingEventOutcomeKind?>> Behaviour { get; } = new();
        public List<(Guid Id, string Reason)> Failed { get; } = [];

        public Task<IReadOnlyList<Guid>> ListPendingAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(Pending.Take(take).ToList());

        public Task<BillingEventOutcomeKind?> ApplyAsync(Guid eventId, CancellationToken cancellationToken) =>
            Task.FromResult(Behaviour.TryGetValue(eventId, out var run) ? run() : BillingEventOutcomeKind.Applied);

        public Task FailAsync(Guid eventId, string reason, CancellationToken cancellationToken)
        {
            Failed.Add((eventId, reason));
            return Task.CompletedTask;
        }
    }

    private static BillingEventRunner Runner(FakeStore store) =>
        new(store, new FixedClock(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero)), NullLogger<BillingEventRunner>.Instance);

    [Fact]
    public async Task RunOnce_CountsEachOutcome()
    {
        var store = new FakeStore();
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid(); var d = Guid.NewGuid();
        store.Pending.AddRange([a, b, c, d]);
        store.Behaviour[b] = () => BillingEventOutcomeKind.Superseded;
        store.Behaviour[c] = () => BillingEventOutcomeKind.Parked;
        store.Behaviour[d] = () => null;

        var summary = await Runner(store).RunOnceAsync(10, CancellationToken.None);

        summary.Applied.Should().Be(1);
        summary.Superseded.Should().Be(1);
        summary.Parked.Should().Be(1);
        summary.Skipped.Should().Be(1);
        summary.Failed.Should().Be(0);
    }

    [Fact]
    public async Task AFailingEvent_IsRecordedAsFailed_AndTheRestOfTheBatchStillRuns()
    {
        var store = new FakeStore();
        var bad = Guid.NewGuid(); var good = Guid.NewGuid();
        store.Pending.AddRange([bad, good]);
        store.Behaviour[bad] = () => throw new InvalidOperationException("payload echo {\"secret\":1}");

        var summary = await Runner(store).RunOnceAsync(10, CancellationToken.None);

        summary.Failed.Should().Be(1);
        summary.Applied.Should().Be(1);
        store.Failed.Should().ContainSingle(f => f.Id == bad);
        store.Failed.Single().Reason.Should().NotContain("secret", "a failure reason never carries the payload");
    }

    [Fact]
    public async Task BatchSize_LimitsTheEventsOfOnePass()
    {
        var store = new FakeStore();
        store.Pending.AddRange([Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()]);

        var summary = await Runner(store).RunOnceAsync(2, CancellationToken.None);

        summary.Total.Should().Be(2);
    }
}
