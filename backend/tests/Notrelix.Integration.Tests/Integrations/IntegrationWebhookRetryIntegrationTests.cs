using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.Application.Events.Integrations;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Integrations;

/// <summary>
/// A webhook delivery that waits for a receiver's Retry-After is sent again by the due sweep over real PostgreSQL, under the
/// worker login with row-level security. A wait that has not ended is left alone; an ended wait is claimed once even when two
/// passes run at the same time; one workspace's wait does not hold back another's; and a claim whose send never completed is
/// taken again after its lease.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class IntegrationWebhookRetryIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private const string Payload = "{\"item\":\"a\"}";

    private readonly PostgresTestContainer _db;
    private readonly CapturingBus _bus = new();

    public IntegrationWebhookRetryIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync() => await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    /// <summary>One worker pass on its own context, as the hosted service runs it.</summary>
    private async Task<int> PassAsync(DateTimeOffset at)
    {
        var tenant = new FakeCurrentTenantContext();
        await using var context = PostgresTestContainer.CreateContextFor(_db.WorkerConnectionString, tenant);
        var rls = new RlsSessionContext(context, Options.Create(new RlsOptions { Enabled = true, SetSessionContext = true }), tenant, NullLogger<RlsSessionContext>.Instance);
        var sweeper = new IntegrationWebhookRetrySweeper(
            context, tenant, rls, new FakeClock(at), _bus,
            Options.Create(new IntegrationWebhookRetryOptions { Lease = TimeSpan.FromMinutes(5) }),
            NullLogger<IntegrationWebhookRetrySweeper>.Instance);
        return await sweeper.RunOnceAsync(default);
    }

    /// <summary>A delivery rate-limited at <see cref="Now"/> whose Retry-After wait ends at <paramref name="dueAt"/>.</summary>
    private async Task<(Guid DeliveryId, Guid WorkspaceId)> SeedWaitAsync(DateTimeOffset dueAt, Guid? workspaceId = null)
    {
        var deliveryId = Guid.NewGuid();
        var workspace = workspaceId ?? Guid.NewGuid();
        var entry = OutboundDeliveryLogEntry.Create(
            deliveryId, Guid.NewGuid(), workspace, Guid.NewGuid(), IntegrationWebhookDispatchRequestedV1.ItemCreatedType, Now);
        entry.StartAttempt(1, Now);
        entry.RecordRetryAfter(429, OutboundDeliveryFailureClass.RateLimited, dueAt, Payload, Now, Now);

        await using var owner = _db.CreateOwnerContext(SystemTenant());
        owner.OutboundDeliveryLog.Add(entry);
        await owner.SaveChangesAsync();
        return (deliveryId, workspace);
    }

    private async Task<OutboundDeliveryLogEntry> ReadAsync(Guid deliveryId)
    {
        await using var owner = _db.CreateOwnerContext(SystemTenant());
        return await owner.OutboundDeliveryLog.SingleAsync(d => d.Id == deliveryId);
    }

    private IEnumerable<IntegrationWebhookDispatchRequestedV1> PublishedFor(Guid deliveryId) =>
        _bus.Published.OfType<IntegrationWebhookDispatchRequestedV1>().Where(m => m.DeliveryId == deliveryId);

    [Fact]
    public async Task AWaitThatHasNotEnded_IsNotSentAgain()
    {
        var due = Now.AddSeconds(30);
        var (deliveryId, _) = await SeedWaitAsync(due);

        var sent = await PassAsync(Now.AddSeconds(29));

        sent.Should().Be(0);
        PublishedFor(deliveryId).Should().BeEmpty();
        (await ReadAsync(deliveryId)).NextAttemptAt.Should().Be(due, "the wait is untouched until it ends");
    }

    [Fact]
    public async Task AWaitThatHasEnded_IsSentAgainOnceWithTheSameIdentityAndPayload()
    {
        var due = Now.AddSeconds(30);
        var (deliveryId, workspaceId) = await SeedWaitAsync(due);

        var first = await PassAsync(due.AddSeconds(1));
        var second = await PassAsync(due.AddSeconds(2));

        first.Should().Be(1);
        second.Should().Be(0, "the claimed wait is leased, so the next pass does not take it again");
        var message = PublishedFor(deliveryId).Should().ContainSingle().Subject;
        message.DeliveryId.Should().Be(deliveryId);
        message.WorkspaceIdValue.Should().Be(workspaceId);
        message.PayloadJson.Should().Be(Payload);
        message.OccurredAt.Should().Be(Now);
    }

    [Fact]
    public async Task TwoPassesAtTheSameTime_SendAWaitOnlyOnce()
    {
        var due = Now.AddSeconds(30);
        var (deliveryId, _) = await SeedWaitAsync(due);

        var passes = await Task.WhenAll(PassAsync(due.AddSeconds(1)), PassAsync(due.AddSeconds(1)));

        passes.Sum().Should().Be(1);
        PublishedFor(deliveryId).Should().ContainSingle();
    }

    [Fact]
    public async Task AWaitInOneWorkspace_DoesNotHoldBackAnotherWorkspace()
    {
        var (laterId, _) = await SeedWaitAsync(Now.AddMinutes(30));
        var (dueId, _) = await SeedWaitAsync(Now.AddSeconds(10));

        var sent = await PassAsync(Now.AddSeconds(20));

        sent.Should().Be(1);
        PublishedFor(dueId).Should().ContainSingle();
        PublishedFor(laterId).Should().BeEmpty();
    }

    [Fact]
    public async Task ASendThatNeverCompleted_IsTakenAgainAfterItsLease()
    {
        var due = Now.AddSeconds(30);
        var (deliveryId, _) = await SeedWaitAsync(due);

        var claimed = await PassAsync(due.AddSeconds(1));
        var duringLease = await PassAsync(due.AddMinutes(1));
        var afterLease = await PassAsync(due.AddSeconds(1).AddMinutes(6));

        claimed.Should().Be(1);
        duringLease.Should().Be(0);
        afterLease.Should().Be(1, "a claim whose send never completed is not lost");
        PublishedFor(deliveryId).Should().HaveCount(2);
    }

    [Fact]
    public async Task TheConnectionReadsRateLimitedUntilItsWaitIsDue_AndNotAfter()
    {
        var due = Now.AddSeconds(30);
        var connection = IntegrationConnection.Create(
            Guid.NewGuid(), Guid.NewGuid(), IntegrationProvider.Webhook, Guid.NewGuid(), Now, targetUrl: "https://hooks.example.test/in");
        connection.RecordRateLimited(due, Now);
        var entry = OutboundDeliveryLogEntry.Create(
            Guid.NewGuid(), connection.AccountId, connection.WorkspaceId, connection.Id, IntegrationWebhookDispatchRequestedV1.ItemCreatedType, Now);
        entry.StartAttempt(1, Now);
        entry.RecordRetryAfter(429, OutboundDeliveryFailureClass.RateLimited, due, Payload, Now, Now);
        await using (var owner = _db.CreateOwnerContext(SystemTenant()))
        {
            owner.IntegrationConnections.Add(connection);
            owner.OutboundDeliveryLog.Add(entry);
            await owner.SaveChangesAsync();
        }

        (await PassAsync(due.AddSeconds(-1))).Should().Be(0);
        await using (var before = _db.CreateOwnerContext(SystemTenant()))
        {
            (await before.IntegrationConnections.SingleAsync(c => c.Id == connection.Id)).RateLimitedUntil.Should().Be(due);
        }

        (await PassAsync(due.AddSeconds(1))).Should().Be(1);
        await using var after = _db.CreateOwnerContext(SystemTenant());
        (await after.IntegrationConnections.SingleAsync(c => c.Id == connection.Id)).RateLimitedUntil.Should().BeNull();
    }

    private sealed class CapturingBus : IIntegrationEventBus
    {
        private readonly ConcurrentBag<IIntegrationEvent> _published = [];

        public IReadOnlyList<IIntegrationEvent> Published => _published.ToList();

        public Task PublishAsync<T>(T integrationEvent, CancellationToken cancellationToken = default)
            where T : IIntegrationEvent
        {
            _published.Add(integrationEvent);
            return Task.CompletedTask;
        }

        public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
        {
            _published.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }
}
