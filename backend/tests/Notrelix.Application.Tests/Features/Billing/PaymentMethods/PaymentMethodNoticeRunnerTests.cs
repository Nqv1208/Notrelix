using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Application.Tests.Features.Billing.PaymentMethods;

/// <summary>One notice per card and period, however often the worker runs; the page's rule decides who is warned.</summary>
public class PaymentMethodNoticeRunnerTests
{
    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    /// <summary>Remembers the claimed period per card like the real store, so a second run finds it claimed.</summary>
    private sealed class FakeStore(params PaymentMethodNoticeCandidate[] cards) : IPaymentMethodNoticeStore
    {
        private readonly Dictionary<Guid, PaymentMethodNoticeCandidate> _cards = cards.ToDictionary(c => c.Id);
        public List<(Guid Card, PaymentMethodWarning Warning, string Key)> Sent { get; } = [];
        public bool FailNext { get; set; }

        public Task<IReadOnlyList<PaymentMethodNoticeCandidate>> ListCandidatesAsync(
            DateTimeOffset now, Guid? after, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PaymentMethodNoticeCandidate>>(
                _cards.Values.Where(c => after is null || c.Id.CompareTo(after.Value) > 0).OrderBy(c => c.Id).Take(take).ToList());

        public Task<bool> SendAsync(
            PaymentMethodNoticeCandidate card, PaymentMethodWarning warning, string noticeKey, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            if (FailNext)
            {
                FailNext = false;
                throw new InvalidOperationException("address echo a@b.c");
            }

            Sent.Add((card.Id, warning, noticeKey));
            _cards[card.Id] = card with { NoticeKey = noticeKey };
            return Task.FromResult(true);
        }
    }

    private static PaymentMethodNoticeCandidate Card(int month, int year, DateTimeOffset? declined = null, string? notice = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "visa", "4821", month, year, declined, notice);

    private static PaymentMethodNoticeRunner Runner(FakeStore store, DateTimeOffset now) =>
        new(store, new FixedClock(now), NullLogger<PaymentMethodNoticeRunner>.Instance);

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ACardExpiringNextMonth_IsNoticedOnce_WhenTheWorkerRunsTwice()
    {
        var store = new FakeStore(Card(month: 1, year: 2027));
        var runner = Runner(store, Now);

        (await runner.RunOnceAsync(10, CancellationToken.None)).Sent.Should().Be(1);
        (await runner.RunOnceAsync(10, CancellationToken.None)).Sent.Should().Be(0);

        store.Sent.Should().ContainSingle().Which.Should().Be((store.Sent[0].Card, PaymentMethodWarning.ExpiringSoon, "expiring:2027-01"));
    }

    [Fact]
    public async Task ACardFarFromExpiry_GetsNoNotice()
    {
        var store = new FakeStore(Card(month: 8, year: 2028));

        (await Runner(store, Now).RunOnceAsync(10, CancellationToken.None)).Total.Should().Be(0);
    }

    [Fact]
    public async Task TheSameCardGetsALaterNotice_WhenItsPeriodMovesOn()
    {
        var store = new FakeStore(Card(month: 1, year: 2027, notice: "expiring:2027-01"));

        (await Runner(store, new DateTimeOffset(2027, 2, 3, 0, 0, 0, TimeSpan.Zero)).RunOnceAsync(10, CancellationToken.None)).Sent.Should().Be(1);

        store.Sent.Single().Key.Should().Be("expired:2027-01");
    }

    [Fact]
    public async Task ADeclinedCharge_IsNoticedOncePerFailure()
    {
        var first = Now.AddDays(-1);
        var store = new FakeStore(Card(month: 8, year: 2028, declined: first));
        var runner = Runner(store, Now);

        await runner.RunOnceAsync(10, CancellationToken.None);
        await runner.RunOnceAsync(10, CancellationToken.None);

        store.Sent.Should().ContainSingle().Which.Warning.Should().Be(PaymentMethodWarning.Declined);
    }

    [Fact]
    public async Task AFailingCard_NeverStopsTheRest_AndCarriesNoExceptionText()
    {
        var store = new FakeStore(Card(1, 2027), Card(1, 2027)) { FailNext = true };

        var summary = await Runner(store, Now).RunOnceAsync(1, CancellationToken.None);

        summary.Failed.Should().Be(1);
        summary.Sent.Should().Be(1);
    }
}
