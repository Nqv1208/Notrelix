using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Tests.Features.Billing;

public class BillingReconciliationRunnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly Mock<IBillingReconciliationStore> _store = new();
    private readonly Mock<IBillingSubscriptionProvider> _provider = new();
    private readonly List<BillingEvent> _recorded = [];

    private static ReconciliationCandidate Row(
        string? providerId = "sub_1", SubscriptionStatus status = SubscriptionStatus.Active, DateTimeOffset? lastApplied = null) =>
        new(Guid.NewGuid(), "cus_1", Guid.NewGuid(), providerId, status, false, Start, End, 3, "pro", lastApplied);

    private static string Sub(
        string id = "sub_1", string status = "active", DateTimeOffset? end = null, bool cancel = false, int quantity = 3) =>
        $$$"""
        {"object":"subscription","id":"{{{id}}}","customer":"cus_1","status":"{{{status}}}","cancel_at_period_end":{{{(cancel ? "true" : "false")}}},
         "items":{"data":[{"quantity":{{{quantity}}},"price":{"id":"price_pro"},
           "current_period_start":{{{Start.ToUnixTimeSeconds()}}},"current_period_end":{{{(end ?? End).ToUnixTimeSeconds()}}}}]}}
        """;

    private Task<int> RunAsync(ReconciliationCandidate row, params string[] held)
    {
        _store.Setup(s => s.ListAsync(Guid.Empty, 100, default)).ReturnsAsync([row]);
        _store.Setup(s => s.FamilyOfPrice("price_pro")).Returns("pro");
        _store.Setup(s => s.RecordAsync(It.IsAny<BillingEvent>(), default))
            .Callback<BillingEvent, CancellationToken>((e, _) => _recorded.Add(e))
            .ReturnsAsync(true);
        _provider.Setup(p => p.ListSubscriptionsAsync("cus_1", default))
            .ReturnsAsync(BillingProviderResult<ProviderSubscriptions>.Success(new ProviderSubscriptions(held)));
        var clock = Mock.Of<IDateTimeProvider>(c => c.UtcNow == Now);
        return new BillingReconciliationRunner(_store.Object, _provider.Object, clock, NullLogger<BillingReconciliationRunner>.Instance)
            .RunOnceAsync(100, default);
    }

    [Fact]
    public async Task TheSameState_RecordsNothing() => (await RunAsync(Row(), Sub())).Should().Be(0);

    [Theory]
    [InlineData("past_due", false, 3, 0)]
    [InlineData("active", true, 3, 0)]
    [InlineData("active", false, 4, 0)]
    [InlineData("active", false, 3, 31)]
    public async Task ADifference_IsStoredAsAnUpdate_DatedBeforeTheRead(string status, bool cancel, int quantity, int laterDays)
    {
        (await RunAsync(Row(), Sub(status: status, cancel: cancel, quantity: quantity, end: End.AddDays(laterDays)))).Should().Be(1);

        var receipt = _recorded.Should().ContainSingle().Subject;
        receipt.Type.Should().Be(BillingEventType.SubscriptionUpdated);
        receipt.ObjectId.Should().Be("sub_1");
        receipt.ProviderCreatedAt.Should().Be(Now.AddMinutes(-1));
    }

    [Fact]
    public async Task AnEndedSubscription_IsStoredAsItsEnd()
    {
        await RunAsync(Row(), Sub(status: "canceled"));

        _recorded.Should().ContainSingle().Which.Type.Should().Be(BillingEventType.SubscriptionDeleted);
    }

    [Fact]
    public async Task APastDueRow_KeepsItsPeriod_SoALaterProviderPeriodIsNoDifference() =>
        (await RunAsync(Row(status: SubscriptionStatus.PastDue), Sub(status: "past_due", end: End.AddDays(31)))).Should().Be(0);

    [Fact]
    public async Task AnUnlinkedRow_TakesTheOneRunningSubscription_AndNoneOfSeveral()
    {
        (await RunAsync(Row(providerId: null), Sub("sub_old", "canceled"), Sub("sub_new"))).Should().Be(1);
        _recorded.Should().ContainSingle().Which.ObjectId.Should().Be("sub_new");

        (await RunAsync(Row(providerId: null), Sub("sub_a"), Sub("sub_b"))).Should().Be(0);
    }

    [Fact]
    public async Task ARowAnEventJustMoved_IsNotRead()
    {
        (await RunAsync(Row(lastApplied: Now.AddSeconds(-30)), Sub(status: "canceled"))).Should().Be(0);

        _provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AnUnreachableProvider_EndsThePass()
    {
        _store.Setup(s => s.ListAsync(Guid.Empty, 2, default)).ReturnsAsync([Row(), Row()]);
        _provider.Setup(p => p.ListSubscriptionsAsync("cus_1", default))
            .ReturnsAsync(BillingProviderResult<ProviderSubscriptions>.Failure(BillingProviderErrors.Unavailable, retryable: true));

        await new BillingReconciliationRunner(
                _store.Object, _provider.Object, Mock.Of<IDateTimeProvider>(c => c.UtcNow == Now),
                NullLogger<BillingReconciliationRunner>.Instance)
            .RunOnceAsync(2, default);

        _provider.Verify(p => p.ListSubscriptionsAsync("cus_1", default), Times.Once);
    }
}
