using System.Collections.Concurrent;
using MassTransit;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Integration.Tests.Containers;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The daily usage rollup on the production message graph (bus, tenant restore, dedup, worker login): a fact delivered
/// again adds nothing, a fact that arrives late or out of order counts on the day it happened, and two workspaces never
/// mix. The rollup adds to a counter, so unlike the placements nothing but the dedup record stands between a repeat and a
/// wrong figure.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AnalyticsUsageLiveFactsAppRoleTests : IAsyncLifetime
{
    private const string Endpoint = "notrelix-board-created-usage";
    private const string ItemEndpoint = "notrelix-board-item-created-usage";
    private static readonly DateTimeOffset Monday = new(2026, 12, 7, 23, 50, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private readonly Deliveries _deliveries = new(Endpoint);
    private readonly Deliveries _itemDeliveries = new(ItemEndpoint);
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private IBus _bus = null!;

    public AnalyticsUsageLiveFactsAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-live-usage@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-live-usage@example.com", "Bbb", "hash");
        _factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        _bus = _factory.Services.GetRequiredService<IBus>();
        _bus.ConnectReceiveObserver(_deliveries);
        _bus.ConnectReceiveObserver(_itemDeliveries);
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>Counts finished deliveries on one rollup endpoint; a repeat is proven to have arrived, not assumed.</summary>
    private sealed class Deliveries(string endpoint) : IReceiveObserver
    {
        private int _finished;
        public ConcurrentBag<Exception> Faults { get; } = [];

        public Task PostReceive(ReceiveContext context)
        {
            if (context.InputAddress.AbsolutePath.EndsWith(endpoint, StringComparison.Ordinal)) Interlocked.Increment(ref _finished);
            return Task.CompletedTask;
        }

        public Task ConsumeFault<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType, Exception exception) where T : class
        {
            if (context.ReceiveContext.InputAddress.AbsolutePath.EndsWith(endpoint, StringComparison.Ordinal)) Faults.Add(exception);
            return Task.CompletedTask;
        }

        public Task PreReceive(ReceiveContext context) => Task.CompletedTask;
        public Task PostConsume<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType) where T : class => Task.CompletedTask;
        public Task ReceiveFault(ReceiveContext context, Exception exception) => Task.CompletedTask;

        public async Task ReachAsync(int count)
        {
            for (var deadline = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < deadline; await Task.Delay(50))
                if (Volatile.Read(ref _finished) >= count) return;
            throw new TimeoutException($"{_finished} of {count} deliveries finished; faults: {string.Join("; ", Faults.Select(f => f.Message))}");
        }
    }

    private BoardCreatedIntegrationEvent BoardCreated(AppRoleTenant tenant, DateTimeOffset at) => new(
        Guid.CreateVersion7(), tenant.AccountId, Guid.CreateVersion7(), tenant.WorkspaceId, "Board", Guid.CreateVersion7(), OccurredAt: at);

    private async Task<Dictionary<DateOnly, int>> BoardsPerDayAsync(AppRoleTenant tenant)
    {
        await using var owner = _fixture.CreateOwnerContext();
        return await owner.WorkspaceUsageDaily.AsNoTracking().Where(r => r.WorkspaceId == tenant.WorkspaceId)
            .ToDictionaryAsync(r => r.UsageDate, r => r.BoardsCreated);
    }

    [Fact]
    public async Task ARepeatedLateOrOutOfOrderFact_LeavesTheRightNumberOnTheRightDay()
    {
        var monday = DateOnly.FromDateTime(Monday.UtcDateTime);
        var wednesday = BoardCreated(_a, Monday.AddDays(2));
        var first = BoardCreated(_a, Monday);
        var foreign = BoardCreated(_b, Monday);

        // Wednesday arrives before Monday, and Monday's fact arrives three times.
        await _bus.Publish(wednesday);
        await _deliveries.ReachAsync(1);
        await _bus.Publish(first);
        await _deliveries.ReachAsync(2);
        await _bus.Publish(first);
        await _bus.Publish(first);
        await _bus.Publish(foreign);
        await _bus.Publish(BoardCreated(_a, Monday.AddMinutes(-5)));
        await _deliveries.ReachAsync(6);

        _deliveries.Faults.Should().BeEmpty();
        (await BoardsPerDayAsync(_a)).Should().BeEquivalentTo(new Dictionary<DateOnly, int> { [monday] = 2, [monday.AddDays(2)] = 1 });
        (await BoardsPerDayAsync(_b)).Should().BeEquivalentTo(new Dictionary<DateOnly, int> { [monday] = 1 });
    }

    [Fact]
    public async Task TheSameFactDeliveredAtOnceManyTimes_IsCountedOnce()
    {
        var fact = BoardCreated(_a, Monday);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _bus.Publish(fact)));
        await _deliveries.ReachAsync(8);

        (await BoardsPerDayAsync(_a)).Values.Should().Equal(1);
    }

    [Fact]
    public async Task OneItemCreatedDeliveredTwice_IsOneItem()
    {
        var fact = new BoardItemCreatedIntegrationEventV2(
            Guid.CreateVersion7(), _a.AccountId, Guid.CreateVersion7(), Guid.CreateVersion7(), _a.WorkspaceId, "Item", 1,
            Guid.CreateVersion7(), OccurredAt: Monday);

        await _bus.Publish(fact);
        await _itemDeliveries.ReachAsync(1);
        await _bus.Publish(fact);
        await _itemDeliveries.ReachAsync(2);

        _itemDeliveries.Faults.Should().BeEmpty();
        await using var owner = _fixture.CreateOwnerContext();
        var day = await owner.WorkspaceUsageDaily.AsNoTracking().SingleAsync();
        (day.WorkspaceId, day.UsageDate, day.ItemsCreated).Should().Be((_a.WorkspaceId, DateOnly.FromDateTime(Monday.UtcDateTime), 1));
    }
}
