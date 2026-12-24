using MassTransit;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.Analytics.Placements.Services;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Infrastructure.CrossContext.Analytics.WorkManagement;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Analytics;
using Notrelix.Infrastructure.Messaging.Consumers.Analytics;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// The placement facts on the worker login with the real producer and the real lock: any delivery order of the same
/// facts ends at the same row, a late fact never brings a deleted item back, and a writer that read the producer before
/// a deletion cannot write the item back after it, whether the writer is a fact or a rebuild.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class WorkItemPlacementFactsIntegrationTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private BoardGroup _first = null!;
    private BoardGroup _second = null!;
    private Guid _item;

    public WorkItemPlacementFactsIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-placement-facts@example.com", "Aaa", "hash");
        var now = DateTimeOffset.UtcNow;
        _first = BoardGroup.Create(_a.AccountId, _a.WorkspaceId, _a.BoardId, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), _a.User.Id, now);
        _second = BoardGroup.Create(_a.AccountId, _a.WorkspaceId, _a.BoardId, "Done", Color.Create("#00FF00"), FractionalIndex.Create("a1"), _a.User.Id, now);
        var item = BoardItem.CreateRoot(_a.AccountId, _a.WorkspaceId, _a.BoardId, _first.Id, "Task", FractionalIndex.Create("a0"), _a.User.Id, now);
        _item = item.Id;
        await using var owner = OwnerContext();
        owner.AddRange(_first, _second, item);
        await owner.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private ApplicationDbContext OwnerContext() => _fixture.CreateOwnerContext(SystemTenant());

    private async Task ChangeAsync(Action<BoardItem> change)
    {
        await using var owner = OwnerContext();
        change(await owner.BoardItems.SingleAsync(i => i.Id == _item));
        await owner.SaveChangesAsync();
    }

    private Task MoveAsync() => ChangeAsync(i => i.MoveToGroup(BoardGroupRef.From(_second), FractionalIndex.Create("a5"), _a.User.Id, DateTimeOffset.UtcNow));
    private Task ArchiveAsync() => ChangeAsync(i => i.Archive(_a.User.Id, DateTimeOffset.UtcNow));
    private Task DeleteAsync() => ChangeAsync(i => i.Delete(_a.User.Id, DateTimeOffset.UtcNow));

    /// <summary>One delivery: the consumer's effect in its own worker transaction, as the dedup filter runs it.</summary>
    private sealed class Delivery : IAsyncDisposable
    {
        private readonly ApplicationDbContext _context;
        private readonly Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction _transaction;

        private Delivery(ApplicationDbContext context, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
        {
            _context = context;
            _transaction = transaction;
            Service = new WorkspaceWorkItemPlacementService(
                context,
                new WorkItemProjectionSourceAdapter(new WorkItemProjectionSourceService(context)),
                new PostgresPlacementProjectionLock(context));
        }

        public WorkspaceWorkItemPlacementService Service { get; }

        public static async Task<Delivery> OpenAsync(AppRoleTestContainer fixture)
        {
            var context = fixture.CreateWorkerContext(SystemTenant());
            return new Delivery(context, await context.Database.BeginTransactionAsync());
        }

        public async Task CommitAsync()
        {
            await _context.SaveChangesAsync();
            await _transaction.CommitAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await _transaction.DisposeAsync();
            await _context.DisposeAsync();
        }
    }

    private async Task DeliverAsync(Func<WorkspaceWorkItemPlacementService, Task> consume)
    {
        await using var delivery = await Delivery.OpenAsync(_fixture);
        await consume(delivery.Service);
        await delivery.CommitAsync();
    }

    private static ConsumeContext<T> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    private Task CreatedFactAsync() => DeliverAsync(s => new BoardItemCreatedPlacementConsumer(s).Consume(Context(
        new BoardItemCreatedIntegrationEventV2(Guid.CreateVersion7(), _a.AccountId, _item, _a.BoardId, _a.WorkspaceId, "Task", 1, Guid.CreateVersion7()))));

    private Task MovedFactAsync() => DeliverAsync(s => new BoardItemMovedPlacementConsumer(s).Consume(Context(
        new BoardItemMovedIntegrationEventV2(Guid.CreateVersion7(), _a.AccountId, _item, _a.BoardId, _a.WorkspaceId, _first.Id, _second.Id, 2, Guid.CreateVersion7()))));

    private Task ArchivedFactAsync() => DeliverAsync(s => new BoardItemArchivedPlacementConsumer(s).Consume(Context(
        new BoardItemArchivedIntegrationEventV2(Guid.CreateVersion7(), _a.AccountId, _item, _a.BoardId, _a.WorkspaceId, 3, Guid.CreateVersion7()))));

    private Task DeletedFactAsync() => DeliverAsync(s => new BoardItemDeletedPlacementConsumer(s).Consume(Context(
        new BoardItemDeletedIntegrationEvent(Guid.CreateVersion7(), _a.AccountId, _a.WorkspaceId, _item, _a.BoardId, _a.User.Id, Guid.CreateVersion7()))));

    private async Task<(Guid Group, bool Archived)?> RowAsync()
    {
        await using var owner = OwnerContext();
        var row = await owner.WorkspaceWorkItemPlacements.AsNoTracking().SingleOrDefaultAsync(p => p.ItemId == _item);
        return row is null ? null : (row.GroupId, row.IsArchived);
    }

    [Theory]
    [InlineData("created,moved,archived")]
    [InlineData("archived,moved,created")]
    [InlineData("created,archived,moved")]
    [InlineData("archived")]
    [InlineData("moved,moved,archived,archived,created,moved")]
    public async Task TheSameFacts_InAnyOrderRepeatedOrMissing_EndAtTheSameRow(string order)
    {
        await MoveAsync();
        await ArchiveAsync();

        foreach (var fact in order.Split(','))
            await (fact switch { "created" => CreatedFactAsync(), "moved" => MovedFactAsync(), _ => ArchivedFactAsync() });

        (await RowAsync()).Should().Be((_second.Id, true), "the item was moved and then archived, whatever arrived first");
    }

    [Fact]
    public async Task ALateFactAboutADeletedItem_DoesNotBringItBack()
    {
        await CreatedFactAsync();
        await MoveAsync();
        await DeleteAsync();

        await DeletedFactAsync();
        await MovedFactAsync();

        (await RowAsync()).Should().BeNull("the move arrived after the deletion");
    }

    [Fact]
    public async Task AFactThatReadTheItemBeforeItsDeletion_CannotWriteItBackAfterwards()
    {
        await using var slow = await Delivery.OpenAsync(_fixture);
        await slow.Service.SyncItemAsync(_a.WorkspaceId, _item, CancellationToken.None);

        await DeleteAsync();
        var deleted = DeletedFactAsync();
        (await Task.WhenAny(deleted, Task.Delay(500))).Should().NotBe(deleted, "the deletion waits for the fact that holds the item");
        await slow.CommitAsync();
        await deleted;

        (await RowAsync()).Should().BeNull();
    }

    [Fact]
    public async Task ARebuildThatReadTheItemBeforeItsDeletion_CannotWriteItBackAfterwards_AndNeverBlanksTheFigure()
    {
        await CreatedFactAsync();
        await using var rebuild = await Delivery.OpenAsync(_fixture);
        (await rebuild.Service.RebuildWorkspaceAsync(_a.WorkspaceId, CancellationToken.None)).Should().Be(1);

        await DeleteAsync();
        var deleted = DeletedFactAsync();
        (await Task.WhenAny(deleted, Task.Delay(500))).Should().NotBe(deleted, "a live fact waits for the rebuild");
        (await RowAsync()).Should().NotBeNull("a reader keeps the old figure while the rebuild runs");
        await rebuild.CommitAsync();
        await deleted;

        (await RowAsync()).Should().BeNull();
    }

    [Fact]
    public async Task FactsAboutDifferentItems_DoNotWaitForEachOther()
    {
        await using var open = await Delivery.OpenAsync(_fixture);
        await open.Service.SyncItemAsync(_a.WorkspaceId, Guid.CreateVersion7(), CancellationToken.None);

        await CreatedFactAsync().WaitAsync(TimeSpan.FromSeconds(10));

        (await RowAsync()).Should().Be((_first.Id, false));
    }

    [Fact]
    public async Task TheLock_IsRefusedOutsideATransaction()
    {
        await using var context = _fixture.CreateWorkerContext(SystemTenant());
        var outside = new PostgresPlacementProjectionLock(context);

        await FluentActions.Awaiting(() => outside.AcquireItemAsync(_a.WorkspaceId, _item, CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => outside.AcquireWorkspaceAsync(_a.WorkspaceId, CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
    }
}
