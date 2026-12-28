using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Placements.Commands.RebuildWorkspacePlacements;
using Notrelix.Application.Features.Analytics.Placements.Queries.GetWorkspacePlacements;
using Notrelix.Application.Features.Analytics.Placements.Services;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Public.ItemPlacement;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// TAC-AR-001..012 — the Analytics-owned Work placement projection: live Work
/// facts update the projection (single producer-revision ordering authority
/// = the aggregate version at fact raise; OccurredAt is metadata),
/// duplicate/stale delivery cannot regress it, rebuild repairs drift without
/// overwriting a newer live fact, a write that lost a race fails cleanly at
/// the database (xmin) and converges on reload, and workspace scopes stay
/// isolated. The facts themselves, their order and the races are proven on the
/// real worker login in WorkItemPlacementFactsIntegrationTests.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class WorkspacePlacementProjectionIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public WorkspacePlacementProjectionIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static ICurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private (ApplicationDbContext Context, WorkspaceWorkItemPlacementService Service) CreateService(
        IWorkItemProjectionSourceAdapter? source = null)
    {
        var context = _db.CreateOwnerContext(SystemTenant());
        return (context, new WorkspaceWorkItemPlacementService(context, source ?? new StubProjectionSource(), new NoLock()));
    }

    /// <summary>A projection row as an earlier fact left it.</summary>
    private static void SeedRow(
        ApplicationDbContext context, Guid accountId, Guid workspaceId, Guid itemId, Guid boardId, Guid groupId,
        bool isArchived, long revision, DateTimeOffset at) =>
        context.WorkspaceWorkItemPlacements.Add(Notrelix.Application.Features.Analytics.Projections.WorkItemPlacement
            .WorkspaceWorkItemPlacementProjection.Upsert(accountId, workspaceId, itemId, boardId, groupId, isArchived, revision, at));

    /// <summary>These tests run one writer at a time; WorkItemPlacementFactsIntegrationTests proves the real lock.</summary>
    private sealed class NoLock : IPlacementProjectionLock
    {
        public Task AcquireItemAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task AcquireWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // ── live consumer projection semantics ───────────────────────────────

    /// <summary>The handler over a stub producer and a fake audit service: the audit pair is required, never optional.</summary>
    private static RebuildWorkspacePlacementsCommandHandler RebuildHandler(
        WorkspaceWorkItemPlacementService service)
    {
        var requestContext = new Mock<ICurrentRequestContext>();
        requestContext.Setup(c => c.UserId).Returns(Guid.NewGuid());
        return new RebuildWorkspacePlacementsCommandHandler(service, Mock.Of<IAuditService>(), requestContext.Object);
    }

    [Fact]
    public async Task AFact_MakesTheRowEqualToTheProducer()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var firstGroup = Guid.CreateVersion7();
        var secondGroup = Guid.CreateVersion7();
        var source = new StubProjectionSource([new(accountId, itemId, boardId, firstGroup, false, Revision: 1, Now)]);
        var (context, service) = CreateService(source);

        (await service.SyncItemAsync(workspaceId, itemId, CancellationToken.None)).Should().BeTrue();
        await context.SaveChangesAsync();

        source.WorkspaceSnapshots = [new(accountId, itemId, boardId, secondGroup, false, Revision: 2, Now.AddMinutes(1))];
        (await service.SyncItemAsync(workspaceId, itemId, CancellationToken.None)).Should().BeTrue();
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var row = await context.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);
        row.GroupId.Should().Be(secondGroup);
        row.IsArchived.Should().BeFalse();
        row.SourceRevision.Should().Be(2,
            "TAC-AR-012: the stored ordering authority is the producer aggregate revision");
    }

    [Fact]
    public async Task StaleOrDuplicateFact_DoesNotRegressProjection()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var currentGroup = Guid.CreateVersion7();
        var staleGroup = Guid.CreateVersion7();
        var source = new StubProjectionSource([new(accountId, itemId, boardId, currentGroup, false, Revision: 5, Now)]);
        var (context, service) = CreateService(source);
        SeedRow(context, accountId, workspaceId, itemId, boardId, currentGroup, false, revision: 5, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        (await service.SyncItemAsync(workspaceId, itemId, CancellationToken.None))
            .Should().BeFalse("a repeated fact finds the row already right");
        source.WorkspaceSnapshots = [new(accountId, itemId, boardId, staleGroup, false, Revision: 4, Now.AddSeconds(-30))];
        (await service.SyncItemAsync(workspaceId, itemId, CancellationToken.None))
            .Should().BeFalse("a read that is older than the row must not regress the projection");
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var row = await context.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);
        row.GroupId.Should().Be(currentGroup);
        row.SourceRevision.Should().Be(5);
    }

    [Fact]
    public async Task WorkspaceScopes_StayIsolated()
    {
        var (context, service) = CreateService();
        var accountId = Guid.CreateVersion7();
        var workspaceA = Guid.CreateVersion7();
        var workspaceB = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var groupA = Guid.CreateVersion7();
        var groupB = Guid.CreateVersion7();

        SeedRow(context, accountId, workspaceA, itemId, boardId, groupA, false, revision: 5, Now);
        SeedRow(context, accountId, workspaceB, itemId, boardId, groupB, false, revision: 5, Now);
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();
        var rows = await context.WorkspaceWorkItemPlacements
            .Where(p => p.ItemId == itemId)
            .ToListAsync();
        rows.Should().HaveCount(2);
        rows.Should().Contain(p => p.WorkspaceId == workspaceA && p.GroupId == groupA);
        rows.Should().Contain(p => p.WorkspaceId == workspaceB && p.GroupId == groupB);
    }

    // ── rebuild semantics ────────────────────────────────────────────────

    [Fact]
    public async Task Rebuild_ReplacesProjectionFromProducerSnapshot_WithoutForeignAccess()
    {
        // Seed one Work item through the producer-owned persistence.
        var accountId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var workspace = Domain.Workspaces.Workspaces.Workspace.Create(accountId, ownerId, "AR WS", $"ar-{Guid.NewGuid():N}", Now);
        var board = Domain.WorkManagement.Boards.Board.Create(accountId, workspace.Id, ownerId, "Board", null, Now);
        var group = Domain.WorkManagement.BoardGroups.BoardGroup.Create(accountId, workspace.Id, board.Id, "Todo", Domain.SharedKernel.Color.Create("#808080"), Domain.SharedKernel.Ordering.FractionalIndex.Initial(), ownerId, Now);
        var item = Domain.WorkManagement.Items.BoardItem.CreateRoot(accountId, workspace.Id, board.Id, group.Id, "Task", Domain.SharedKernel.Ordering.FractionalIndex.Initial(), ownerId, Now);

        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            seed.Boards.Add(board);
            seed.BoardGroups.Add(group);
            seed.BoardItems.Add(item);
            await seed.SaveChangesAsync();
        }

        // Drift the projection with a wrong placement.
        var (context, _) = CreateService();
        SeedRow(context, accountId, workspace.Id, item.Id, board.Id, Guid.CreateVersion7(), true, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        // Rebuild from the producer-owned snapshot contract.
        var source = new StubProjectionSource(
            await new WorkItemProjectionSourceService(_db.CreateOwnerContext(SystemTenant()))
                .GetWorkspacePlacementsAsync(workspace.Id, CancellationToken.None));
        var (rebuildContext, rebuildService) = CreateService(source);
        await rebuildService.RebuildWorkspaceAsync(workspace.Id, CancellationToken.None);
        await rebuildContext.SaveChangesAsync();
        rebuildContext.ChangeTracker.Clear();

        var row = await rebuildContext.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspace.Id && p.ItemId == item.Id);
        row.GroupId.Should().Be(group.Id);
        row.IsArchived.Should().BeFalse();
    }

    [Fact]
    public async Task Rebuild_OlderSnapshot_PreservesNewerLiveState()
    {
        // AR-FLOW-04: snapshot rev=1 while local is already rev=11 — no xmin
        // conflict is needed; the revision guard itself must preserve the newer
        // live fact.
        var source = new StubProjectionSource();
        var (context, service) = CreateService(source);
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var liveGroup = Guid.CreateVersion7();
        var staleGroup = Guid.CreateVersion7();

        SeedRow(context, accountId, workspaceId, itemId, boardId, liveGroup, false, revision: 11, Now.AddMinutes(1));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        source.WorkspaceSnapshots = [new(accountId, itemId, boardId, staleGroup, false, Revision: 1, LastOccurredAt: Now)];

        await service.RebuildWorkspaceAsync(workspaceId, CancellationToken.None);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var row = await context.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);
        row.GroupId.Should().Be(liveGroup, "a snapshot older than the local state must never overwrite a newer live fact");
        row.SourceRevision.Should().Be(11);
    }

    [Fact]
    public async Task Rebuild_ConcurrentNewerLiveFact_ConflictsAtDatabase_AndConvergesOnReload()
    {
        // AR-FLOW-04: the rebuild transaction loaded the row before a live
        // consumer committed a newer fact. The stale rebuild write must fail at
        // the database (xmin row version) instead of silently overwriting, and
        // the reload+re-evaluate retry must converge on the newer live state.
        // The projection lock keeps this from happening; xmin is the backstop.
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var rebuiltGroup = Guid.CreateVersion7();
        var liveGroup = Guid.CreateVersion7();

        var source = new StubProjectionSource([new(accountId, itemId, boardId, rebuiltGroup, false, Revision: 1, LastOccurredAt: Now)]);
        var (staleContext, staleService) = CreateService(source);
        SeedRow(staleContext, accountId, workspaceId, itemId, boardId, Guid.CreateVersion7(), false, revision: 1, Now);
        await staleContext.SaveChangesAsync();
        staleContext.ChangeTracker.Clear();

        await using var staleTransaction = await staleContext.Database.BeginTransactionAsync();
        var staleRow = await staleContext.WorkspaceWorkItemPlacements
            .SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);

        // A live fact commits on a separate transaction after the rebuild read.
        var (liveContext, liveService) = CreateService(
            new StubProjectionSource([new(accountId, itemId, boardId, liveGroup, false, Revision: 2, LastOccurredAt: Now.AddMinutes(1))]));
        (await liveService.SyncItemAsync(workspaceId, itemId, CancellationToken.None)).Should().BeTrue();
        await liveContext.SaveChangesAsync();
        liveContext.ChangeTracker.Clear();
        await liveContext.DisposeAsync();

        // Equal revision authorizes a drift repair — the payload change makes
        // the rebuild issue its UPDATE against the now-stale row version.
        staleRow.Reconcile(boardId, rebuiltGroup, false, revision: 2, Now).Should().BeTrue();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleContext.SaveChangesAsync());
        await staleTransaction.RollbackAsync();

        // Retry: reload re-evaluates the revision and preserves the newer live fact.
        staleContext.ChangeTracker.Clear();
        await using (var retryTransaction = await staleContext.Database.BeginTransactionAsync())
        {
            await staleService.RebuildWorkspaceAsync(workspaceId, CancellationToken.None);
            await staleContext.SaveChangesAsync();
            await retryTransaction.CommitAsync();
        }
        staleContext.ChangeTracker.Clear();

        var final = await staleContext.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);
        final.GroupId.Should().Be(liveGroup, "the older snapshot must not overwrite the committed newer live fact after reload");
        final.SourceRevision.Should().Be(2);
    }

    [Fact]
    public async Task Rebuild_EmptySource_ClearsProjectionRows()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var groupId = Guid.CreateVersion7();

        var (context, service) = CreateService();
        SeedRow(context, accountId, workspaceId, itemId, boardId, groupId, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await service.RebuildWorkspaceAsync(workspaceId, CancellationToken.None);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        (await context.WorkspaceWorkItemPlacements.AnyAsync(p => p.WorkspaceId == workspaceId))
            .Should().BeFalse("the producer has no item left, so no row may stay");
    }

    [Fact]
    public async Task Rebuild_MultipleItems_ReconcilesAllAndRemovesMissing()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var keptItem = Guid.CreateVersion7();
        var movedItem = Guid.CreateVersion7();
        var removedItem = Guid.CreateVersion7();
        var groupA = Guid.CreateVersion7();
        var groupB = Guid.CreateVersion7();

        var source = new StubProjectionSource();
        var (context, service) = CreateService(source);
        SeedRow(context, accountId, workspaceId, keptItem, boardId, groupA, false, revision: 1, Now);
        SeedRow(context, accountId, workspaceId, movedItem, boardId, groupA, false, revision: 1, Now);
        SeedRow(context, accountId, workspaceId, removedItem, boardId, groupA, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var snapshot = new List<WorkItemPlacementSnapshot>
        {
            new(accountId, keptItem, boardId, groupA, false, Revision: 1, LastOccurredAt: Now),
            new(accountId, movedItem, boardId, groupB, false, Revision: 2, LastOccurredAt: Now.AddMinutes(1)),
        };

        source.WorkspaceSnapshots = snapshot;
        await service.RebuildWorkspaceAsync(workspaceId, CancellationToken.None);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var rows = await context.WorkspaceWorkItemPlacements
            .Where(p => p.WorkspaceId == workspaceId)
            .ToListAsync();
        rows.Should().HaveCount(2, "the removed item is gone from the producer and must be dropped");
        rows.Single(p => p.ItemId == keptItem).GroupId.Should().Be(groupA);
        rows.Single(p => p.ItemId == movedItem).GroupId.Should().Be(groupB);
    }

    [Fact]
    public async Task Rebuild_ArchivedItem_MatchesProducerTruth()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var groupId = Guid.CreateVersion7();

        var source = new StubProjectionSource();
        var (context, service) = CreateService(source);
        SeedRow(context, accountId, workspaceId, itemId, boardId, groupId, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var snapshot = new List<WorkItemPlacementSnapshot>
        {
            new(accountId, itemId, boardId, groupId, true, Revision: 2, LastOccurredAt: Now.AddMinutes(1)),
        };

        source.WorkspaceSnapshots = snapshot;
        await service.RebuildWorkspaceAsync(workspaceId, CancellationToken.None);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var row = await context.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);
        row.IsArchived.Should().BeTrue("the rebuild must carry the archived producer truth");
    }

    [Fact]
    public async Task Rebuild_Duplicate_IsIdempotent()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var items = Enumerable.Range(0, 3)
            .Select(_ => Guid.CreateVersion7())
            .ToArray();
        var groupId = Guid.CreateVersion7();

        var source = new StubProjectionSource();
        var (context, service) = CreateService(source);
        SeedRow(context, accountId, workspaceId, items[0], boardId, groupId, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var snapshot = items
            .Select(item => new WorkItemPlacementSnapshot(accountId, item, boardId, groupId, false, Revision: 1, LastOccurredAt: Now))
            .ToList();

        source.WorkspaceSnapshots = snapshot;
        await service.RebuildWorkspaceAsync(workspaceId, CancellationToken.None);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        source.WorkspaceSnapshots = snapshot;
        await service.RebuildWorkspaceAsync(workspaceId, CancellationToken.None);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var rows = await context.WorkspaceWorkItemPlacements
            .Where(p => p.WorkspaceId == workspaceId)
            .ToListAsync();
        rows.Should().HaveCount(items.Length, "repeated rebuild of the same snapshot must not duplicate rows");
    }

    [Fact]
    public async Task Rebuild_WorkspaceIsolation_LeavesOtherWorkspaceUntouched()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceA = Guid.CreateVersion7();
        var workspaceB = Guid.CreateVersion7();
        var itemA = Guid.CreateVersion7();
        var itemB = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var groupA = Guid.CreateVersion7();
        var groupB = Guid.CreateVersion7();

        var (context, service) = CreateService();
        SeedRow(context, accountId, workspaceA, itemA, boardId, groupA, false, revision: 1, Now);
        SeedRow(context, accountId, workspaceB, itemB, boardId, groupB, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await service.RebuildWorkspaceAsync(workspaceA, CancellationToken.None);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        (await context.WorkspaceWorkItemPlacements.AnyAsync(p => p.WorkspaceId == workspaceA))
            .Should().BeFalse();
        var rowB = await context.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceB && p.ItemId == itemB);
        rowB.GroupId.Should().Be(groupB, "a rebuild scoped to workspace A must not touch workspace B");
    }

    [Fact]
    public async Task Rebuild_ProducerUnavailable_FailsWithoutMutation_ThenRetryConverges()
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var driftedGroup = Guid.CreateVersion7();
        var producerGroup = Guid.CreateVersion7();

        var (context, service) = CreateService();
        SeedRow(context, accountId, workspaceId, itemId, boardId, driftedGroup, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var snapshot = new List<WorkItemPlacementSnapshot>
        {
            new(accountId, itemId, boardId, producerGroup, false, Revision: 2, LastOccurredAt: Now.AddMinutes(1)),
        };

        // Producer snapshot fetch fails BEFORE any mutation is staged.
        var unavailable = new StubProjectionSource(snapshot, throwOnFetch: true);
        var (failContext, failService) = CreateService(unavailable);
        var handler = RebuildHandler(failService);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new RebuildWorkspacePlacementsCommand(workspaceId), CancellationToken.None));
        failContext.ChangeTracker.Clear();
        var unchanged = await failContext.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);
        unchanged.GroupId.Should().Be(driftedGroup, "an unavailable producer snapshot must not mutate the projection");

        // Recovery: the same use case retried with an available producer converges.
        var available = new StubProjectionSource(snapshot);
        var (retryContext, retryService) = CreateService(available);
        var retryHandler = RebuildHandler(retryService);

        var result = await retryHandler.Handle(new RebuildWorkspacePlacementsCommand(workspaceId), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        await retryContext.SaveChangesAsync();
        retryContext.ChangeTracker.Clear();
        var converged = await retryContext.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspaceId && p.ItemId == itemId);
        converged.GroupId.Should().Be(producerGroup, "rebuild retry after producer recovery must converge to producer truth");
    }

    [Fact]
    public async Task Rebuild_HandlerUnchanged_FakeProducerContract_DrivesProjectedTruth()
    {
        // TAC-AR-001C: the WorkManagement producer implementation is substituted
        // with a fake of the frozen Public contract; the Analytics rebuild
        // handler, port and service run unchanged and project the fake's truth.
        var accountId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var workspace = Domain.Workspaces.Workspaces.Workspace.Create(accountId, ownerId, "SUB WS", $"sub-{Guid.NewGuid():N}", Now);
        var board = Domain.WorkManagement.Boards.Board.Create(accountId, workspace.Id, ownerId, "Board", null, Now);
        var realGroup = Domain.WorkManagement.BoardGroups.BoardGroup.Create(accountId, workspace.Id, board.Id, "Real", Domain.SharedKernel.Color.Create("#808080"), Domain.SharedKernel.Ordering.FractionalIndex.Initial(), ownerId, Now);
        var item = Domain.WorkManagement.Items.BoardItem.CreateRoot(accountId, workspace.Id, board.Id, realGroup.Id, "Task", Domain.SharedKernel.Ordering.FractionalIndex.Initial(), ownerId, Now);

        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            seed.Boards.Add(board);
            seed.BoardGroups.Add(realGroup);
            seed.BoardItems.Add(item);
            await seed.SaveChangesAsync();
        }

        var fakeGroup = Guid.CreateVersion7();
        IWorkItemProjectionSource fakeProducer = new StubProjectionSource(
        [
            new WorkItemPlacementSnapshot(accountId, item.Id, board.Id, fakeGroup, false, Revision: 1, LastOccurredAt: Now.AddMinutes(1)),
        ]);
        IWorkItemProjectionSourceAdapter analyticsPort =
            new Infrastructure.CrossContext.Analytics.WorkManagement.WorkItemProjectionSourceAdapter(fakeProducer);

        var (context, service) = CreateService(analyticsPort);
        var handler = RebuildHandler(service);

        var result = await handler.Handle(new RebuildWorkspacePlacementsCommand(workspace.Id), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var row = await context.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspace.Id && p.ItemId == item.Id);
        row.GroupId.Should().Be(fakeGroup, "Analytics consumes whatever the producer contract reports — the producer implementation is replaceable");

        await using var probe = _db.CreateOwnerContext(SystemTenant());
        var workItem = await probe.BoardItems.SingleAsync(i => i.Id == item.Id);
        workItem.GroupId.Should().Be(realGroup.Id, "the substitution must not touch the real Work producer state");
    }

    [Fact]
    public async Task GetWorkspacePlacements_ProductionHandler_ReadsLocalScopedProjection()
    {
        // AR-FLOW-02 / TAC-AR-008 + TAC-AR-012: the production query handler
        // reads only the Analytics local projection, scoped by Workspace, and
        // tracks the producer revision.
        var (context, service) = CreateService();
        var accountId = Guid.CreateVersion7();
        var workspaceA = Guid.CreateVersion7();
        var workspaceB = Guid.CreateVersion7();
        var boardId = Guid.CreateVersion7();
        var itemA = Guid.CreateVersion7();
        var itemB = Guid.CreateVersion7();
        var groupA = Guid.CreateVersion7();
        var groupB = Guid.CreateVersion7();

        SeedRow(context, accountId, workspaceA, itemA, boardId, groupA, false, revision: 1, Now);
        SeedRow(context, accountId, workspaceB, itemB, boardId, groupB, false, revision: 2, Now.AddMinutes(1));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var visibility = new Mock<IResourceVisibility>();
        visibility.Setup(v => v.VisibleBoardIdsAsync(workspaceA, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([boardId]);
        visibility.Setup(v => v.VisibleArchivedBoardIdsAsync(workspaceA, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Guid>());
        var handler = new GetWorkspacePlacementsQueryHandler(context, visibility.Object, new FakeCurrentRequestContext());
        var result = await handler.Handle(new GetWorkspacePlacementsQuery(workspaceA), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        var placement = result.Data!.Items.Should().ContainSingle().Subject;
        placement.ItemId.Should().Be(itemA);
        placement.GroupId.Should().Be(groupA);
        placement.LastOccurredAt.Should().Be(Now);
        placement.SourceRevision.Should().Be(1, "the query exposes the same producer revision the projection was projected with");
    }

    [Fact]
    public async Task GetWorkspacePlacements_ReadsBoundedCursorPages_AndOnlyBoardsTheCallerMayRead()
    {
        // The placement list is a cursor page (default 50, max 200) and never lists an item on a Board the caller
        // cannot read, so a Workspace member does not learn the placement of a hidden Board's items.
        var (context, service) = CreateService();
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var visibleBoard = Guid.CreateVersion7();
        var hiddenBoard = Guid.CreateVersion7();
        var group = Guid.CreateVersion7();
        var visibleItems = Enumerable.Range(0, 3).Select(_ => Guid.CreateVersion7()).ToList();
        foreach (var item in visibleItems)
            SeedRow(context, accountId, workspaceId, item, visibleBoard, group, false, revision: 1, Now);
        var hiddenItem = Guid.CreateVersion7();
        SeedRow(context, accountId, workspaceId, hiddenItem, hiddenBoard, group, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var visibility = new Mock<IResourceVisibility>();
        visibility.Setup(v => v.VisibleBoardIdsAsync(workspaceId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([visibleBoard]);
        visibility.Setup(v => v.VisibleArchivedBoardIdsAsync(workspaceId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Guid>());
        var handler = new GetWorkspacePlacementsQueryHandler(context, visibility.Object, new FakeCurrentRequestContext());

        var seen = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = (await handler.Handle(new GetWorkspacePlacementsQuery(workspaceId, cursor, 2), CancellationToken.None)).Data!;
            page.Items.Length.Should().BeLessThanOrEqualTo(2);
            seen.AddRange(page.Items.Select(i => i.ItemId));
            cursor = page.NextCursor;
        } while (cursor is not null);

        seen.Should().BeEquivalentTo(visibleItems, "every visible item appears exactly once across the pages");
        seen.Should().NotContain(hiddenItem, "an item on a Board the caller cannot read is never listed");
    }

    [Fact]
    public async Task Rebuild_ThroughPublicItemPlacementContract_KeepsWorkAsProducerAuthority()
    {
        var accountId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var workspace = Domain.Workspaces.Workspaces.Workspace.Create(accountId, ownerId, "WM05 WS", $"wm05-{Guid.NewGuid():N}", Now);
        var board = Domain.WorkManagement.Boards.Board.Create(accountId, workspace.Id, ownerId, "Board", null, Now);
        var groupA = Domain.WorkManagement.BoardGroups.BoardGroup.Create(accountId, workspace.Id, board.Id, "A", Domain.SharedKernel.Color.Create("#808080"), Domain.SharedKernel.Ordering.FractionalIndex.Initial(), ownerId, Now);
        var groupB = Domain.WorkManagement.BoardGroups.BoardGroup.Create(accountId, workspace.Id, board.Id, "B", Domain.SharedKernel.Color.Create("#00FF00"), Domain.SharedKernel.Ordering.FractionalIndex.Create("a1"), ownerId, Now);
        var item = Domain.WorkManagement.Items.BoardItem.CreateRoot(accountId, workspace.Id, board.Id, groupA.Id, "Task", Domain.SharedKernel.Ordering.FractionalIndex.Initial(), ownerId, Now);

        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            seed.Boards.Add(board);
            seed.BoardGroups.Add(groupA);
            seed.BoardGroups.Add(groupB);
            seed.BoardItems.Add(item);
            await seed.SaveChangesAsync();
        }

        // The producer-owned snapshot flows through the published contract,
        // implemented against the Work producer's own DbContext.
        IWorkItemProjectionSource producerSource =
            new WorkItemProjectionSourceService(_db.CreateOwnerContext(SystemTenant()));
        var snapshot = await producerSource.GetWorkspacePlacementsAsync(workspace.Id, CancellationToken.None);

        snapshot.Should().ContainSingle(s => s.ItemId == item.Id);
        var live = snapshot.Single(s => s.ItemId == item.Id);
        live.GroupId.Should().Be(groupA.Id, "the producer snapshot is the rebuild authority");

        // Analytics rebuilds its projection from that producer-owned snapshot.
        var source = new StubProjectionSource(snapshot);
        var (context, service) = CreateService(source);
        SeedRow(context, accountId, workspace.Id, item.Id, board.Id, groupB.Id, false, revision: 1, Now);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await service.RebuildWorkspaceAsync(workspace.Id, CancellationToken.None);
        await context.SaveChangesAsync();

        var row = await context.WorkspaceWorkItemPlacements.SingleAsync(p => p.WorkspaceId == workspace.Id && p.ItemId == item.Id);
        row.GroupId.Should().Be(groupA.Id, "the rebuild restores the Work producer truth over drifted Analytics state");
        row.BoardId.Should().Be(board.Id);
    }

    // ── test doubles ─────────────────────────────────────────────────────

    private sealed class StubProjectionSource : IWorkItemProjectionSourceAdapter, IWorkItemProjectionSource
    {
        private readonly bool _throwOnFetch;

        public StubProjectionSource(IReadOnlyList<WorkItemPlacementSnapshot>? workspace = null, bool throwOnFetch = false)
        {
            WorkspaceSnapshots = workspace ?? [];
            _throwOnFetch = throwOnFetch;
        }

        public IReadOnlyList<WorkItemPlacementSnapshot> WorkspaceSnapshots { get; set; }

        public Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetWorkspacePlacementsAsync(
            Guid workspaceId, CancellationToken cancellationToken)
        {
            if (_throwOnFetch)
                throw new InvalidOperationException("producer snapshot source unavailable");
            return Task.FromResult(WorkspaceSnapshots);
        }

        public Task<WorkItemPlacementSnapshot?> GetItemPlacementAsync(
            Guid workspaceId, Guid itemId, CancellationToken cancellationToken) =>
            Task.FromResult(WorkspaceSnapshots.SingleOrDefault(s => s.ItemId == itemId));

        public Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetSubItemPlacementsAsync(
            Guid workspaceId, Guid parentItemId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WorkItemPlacementSnapshot>>([]);

        public Task<IReadOnlyCollection<Guid>> GetItemsRemovedSinceAsync(
            Guid workspaceId, DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<Guid>>([]);
    }
}
