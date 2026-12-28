using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.API;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Placements.Services;
using Notrelix.Application.Features.Analytics.Projections.WorkItemPlacement;
using Notrelix.Application.Features.WorkManagement.Public.ItemPlacement;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Analytics;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// The reconcile of the placement projection on the real roles. The sweep compares every workspace over the worker login,
/// stores totals and changes nothing until repair is on; the workspace route names the rows that differ to a person who
/// manages the workspace, on the boards that person may read.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class PlacementReconciliationIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Settled = DateTimeOffset.UtcNow.AddHours(-1);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private WebApplicationFactory<Program> _host = null!;

    public PlacementReconciliationIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-reconcile@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-reconcile@example.com", "Bbb", "hash");
        // No hosted worker: its own first pass would race the passes the tests run by hand.
        _host = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "api" });
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private ApplicationDbContext OwnerContext() => _fixture.CreateOwnerContext(SystemTenant());

    private static WorkspaceWorkItemPlacementProjection Row(BoardItem item, Guid? group = null) =>
        WorkspaceWorkItemPlacementProjection.Upsert(
            item.AccountId, item.WorkspaceId, item.Id, item.BoardId, group ?? item.GroupId, item.IsArchived, item.Version, Settled);

    /// <summary>Items on a board whose rows are right, except what the caller leaves out or changes.</summary>
    private async Task<List<BoardItem>> ItemsAsync(AppRoleTenant tenant, Guid boardId, int count, DateTimeOffset at)
    {
        var group = BoardGroup.Create(tenant.AccountId, tenant.WorkspaceId, boardId, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), tenant.User.Id, at);
        var items = Enumerable.Range(0, count)
            .Select(i => BoardItem.CreateRoot(tenant.AccountId, tenant.WorkspaceId, boardId, group.Id, $"Task {i}", FractionalIndex.Create($"a{i}"), tenant.User.Id, at))
            .ToList();
        await using var owner = OwnerContext();
        owner.BoardGroups.Add(group);
        owner.BoardItems.AddRange(items);
        await owner.SaveChangesAsync();
        return items;
    }

    private async Task ProjectAsync(params WorkspaceWorkItemPlacementProjection[] rows)
    {
        await using var owner = OwnerContext();
        owner.WorkspaceWorkItemPlacements.AddRange(rows);
        await owner.SaveChangesAsync();
    }

    /// <summary>Workspace A: one right row, one missing, one of a deleted item, one in the wrong group.</summary>
    private async Task<(Guid Missing, Guid Extra, Guid Stale)> DriftAsync()
    {
        var items = await ItemsAsync(_a, _a.BoardId, 4, Settled);
        await ProjectAsync(Row(items[0]), Row(items[2]), Row(items[3], group: Guid.CreateVersion7()));
        await using var owner = OwnerContext();
        (await owner.BoardItems.SingleAsync(i => i.Id == items[2].Id)).Delete(_a.User.Id, Settled);
        await owner.SaveChangesAsync();
        return (items[1].Id, items[2].Id, items[3].Id);
    }

    private async Task<HashSet<(Guid Item, Guid Group)>> RowsAsync(Guid workspaceId)
    {
        await using var owner = OwnerContext();
        return (await owner.WorkspaceWorkItemPlacements.AsNoTracking().Where(p => p.WorkspaceId == workspaceId).ToListAsync())
            .Select(p => (p.ItemId, p.GroupId)).ToHashSet();
    }

    private async Task<ProjectionCheck?> StoredCheckAsync()
    {
        await using var owner = OwnerContext();
        return await owner.ProjectionChecks.AsNoTracking().SingleOrDefaultAsync();
    }

    private async Task<T> OnWorkerAsync<T>(Func<PlacementReconciler, Task<T>> run, bool repair = false, Guid? failFor = null)
    {
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var source = services.GetRequiredService<IWorkItemProjectionSourceAdapter>();
        return await run(new PlacementReconciler(
            context,
            services.GetRequiredService<ICurrentTenantContext>(),
            services.GetRequiredService<IRlsSessionContext>(),
            new WorkspaceWorkItemPlacementService(
                context,
                failFor is { } failing ? new FailsFor(failing, source) : source,
                services.GetRequiredService<IPlacementProjectionLock>()),
            services.GetRequiredService<IDateTimeProvider>(),
            Options.Create(new PlacementReconciliationOptions { Repair = repair }),
            NullLogger<PlacementReconciler>.Instance));
    }

    [Fact]
    public async Task APass_CountsWhatDiffersInEveryWorkspace_AndChangesNothing()
    {
        await DriftAsync();
        await ProjectAsync((await ItemsAsync(_b, _b.BoardId, 2, Settled)).Select(i => Row(i)).ToArray());
        var before = await RowsAsync(_a.WorkspaceId);

        var pass = await OnWorkerAsync(r => r.RunOnceAsync(CancellationToken.None));

        pass.Should().Be(new ProjectionPass(Workspaces: 2, Drifted: 1, Missing: 1, Extra: 1, Stale: 1, Failed: 0, Repaired: 0));
        (await RowsAsync(_a.WorkspaceId)).Should().BeEquivalentTo(before, "a pass only reports");
        var stored = await StoredCheckAsync();
        (stored!.Workspaces, stored.Drifted, stored.ExtraRows).Should().Be((2, 1, 1));
        stored.VerifiedThrough.Should().BeNull("the projection was not equal to the boards");
    }

    [Fact]
    public async Task WithRepairOn_ThePassMakesTheRowsRight_AndTheNextOneFindsNothing()
    {
        var (missing, extra, stale) = await DriftAsync();

        var repaired = await OnWorkerAsync(r => r.RunOnceAsync(CancellationToken.None), repair: true);
        var again = await OnWorkerAsync(r => r.RunOnceAsync(CancellationToken.None), repair: true);

        (repaired.Drifted, repaired.Repaired).Should().Be((1, 1));
        again.Should().Be(ProjectionPass.Empty with { Workspaces = 2 });
        var rows = await RowsAsync(_a.WorkspaceId);
        rows.Select(r => r.Item).Should().Contain([missing, stale]).And.NotContain(extra);
        rows.Select(r => r.Group).Distinct().Should().ContainSingle("the stale row is back in the group its board shows");
        (await StoredCheckAsync())!.VerifiedThrough.Should().BeCloseTo(DateTimeOffset.UtcNow - PlacementComparison.SettleTime, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task AChangeWhoseFactMayStillArrive_IsNotDrift()
    {
        var items = await ItemsAsync(_a, _a.BoardId, 3, DateTimeOffset.UtcNow);
        await ProjectAsync(Row(items[1]), Row(items[2], group: Guid.CreateVersion7()));
        await using (var owner = OwnerContext())
        {
            (await owner.BoardItems.SingleAsync(i => i.Id == items[1].Id)).Delete(_a.User.Id, DateTimeOffset.UtcNow);
            await owner.SaveChangesAsync();
        }

        (await OnWorkerAsync(r => r.RunOnceAsync(CancellationToken.None))).Drifted.Should().Be(0);
    }

    [Fact]
    public async Task APassIsNotRepeatedBeforeItIsDue_UnlessRepairWasSwitchedOnForKnownDrift()
    {
        await DriftAsync();

        (await OnWorkerAsync(r => r.RunIfDueAsync(CancellationToken.None))).Should().BeTrue("there was no pass yet");
        (await OnWorkerAsync(r => r.RunIfDueAsync(CancellationToken.None))).Should().BeFalse();
        (await OnWorkerAsync(r => r.RunIfDueAsync(CancellationToken.None), repair: true)).Should().BeTrue("the operator asked for the repair");
        (await OnWorkerAsync(r => r.RunIfDueAsync(CancellationToken.None), repair: true)).Should().BeFalse("it is repaired");
    }

    private sealed class FailsFor(Guid workspaceId, IWorkItemProjectionSourceAdapter inner) : IWorkItemProjectionSourceAdapter
    {
        public Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetWorkspacePlacementsAsync(Guid id, CancellationToken ct) =>
            id == workspaceId ? throw new InvalidOperationException("source unavailable") : inner.GetWorkspacePlacementsAsync(id, ct);
        public Task<WorkItemPlacementSnapshot?> GetItemPlacementAsync(Guid id, Guid itemId, CancellationToken ct) => inner.GetItemPlacementAsync(id, itemId, ct);
        public Task<IReadOnlyList<WorkItemPlacementSnapshot>> GetSubItemPlacementsAsync(Guid id, Guid parentItemId, CancellationToken ct) => inner.GetSubItemPlacementsAsync(id, parentItemId, ct);
        public Task<IReadOnlyCollection<Guid>> GetItemsRemovedSinceAsync(Guid id, DateTimeOffset since, CancellationToken ct) => inner.GetItemsRemovedSinceAsync(id, since, ct);
    }

    [Fact]
    public async Task AWorkspaceThatCannotBeCompared_IsCounted_AndDoesNotStopTheOthers()
    {
        await DriftAsync();

        var pass = await OnWorkerAsync(r => r.RunOnceAsync(CancellationToken.None), failFor: _b.WorkspaceId);

        (pass.Workspaces, pass.Failed, pass.Drifted).Should().Be((2, 1, 1));
        (await StoredCheckAsync())!.VerifiedThrough.Should().BeNull("one workspace is not known to be right");
    }

    [Fact]
    public void AnIntervalOutsideTheBounds_IsRefusedAtStart()
    {
        var validator = new PlacementReconciliationOptionsValidator();

        validator.Validate(null, new()).Succeeded.Should().BeTrue();
        validator.Validate(null, new() { Interval = TimeSpan.FromSeconds(1) }).Failed.Should().BeTrue();
    }

    // ── The workspace route ──────────────────────────────────────────────

    private async Task<(HttpStatusCode Status, JsonNode? Json)> DriftRouteAsync(User who, Guid workspaceId)
    {
        using var client = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        using var response = await client.GetAsync($"/api/v1/workspaces/{workspaceId}/work-placements/drift");
        var body = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, response.IsSuccessStatusCode ? JsonNode.Parse(body) : null);
    }

    private static List<(string Kind, Guid Item)> Named(JsonNode json) =>
        json["rows"]!.AsArray().Select(r => (r!["kind"]!.GetValue<string>(), r["itemId"]!.GetValue<Guid>())).ToList();

    [Fact]
    public async Task TheOwnerSeesEachRowThatDiffersByName_AndARebuildClearsTheReport()
    {
        var (missing, extra, stale) = await DriftAsync();

        var (status, json) = await DriftRouteAsync(_a.User, _a.WorkspaceId);

        status.Should().Be(HttpStatusCode.OK);
        json!["inSync"]!.GetValue<bool>().Should().BeFalse();
        (json["sourceRows"]!.GetValue<int>(), json["projectedRows"]!.GetValue<int>()).Should().Be((3, 3));
        Named(json).Should().BeEquivalentTo([("Missing", missing), ("Extra", extra), ("Stale", stale)]);

        using (var client = _host.CreateClient())
        {
            using var scope = _host.Services.CreateScope();
            client.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_a.User));
            (await client.PostAsync($"/api/v1/workspaces/{_a.WorkspaceId}/work-placements/rebuild", null)).EnsureSuccessStatusCode();
        }

        var (_, clean) = await DriftRouteAsync(_a.User, _a.WorkspaceId);
        clean!["inSync"]!.GetValue<bool>().Should().BeTrue();
        Named(clean).Should().BeEmpty();
    }

    [Fact]
    public async Task ARowOnABoardTheCallerCannotRead_IsCountedAndNotNamed()
    {
        var admin = await AppRoleMembers.AddAsync(_fixture, _a, "DriftAdmin", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        var other = await AppRoleMembers.AddAsync(_fixture, _a, "PrivateOwner", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var board = Board.Create(_a.AccountId, _a.WorkspaceId, other.Id, "Private board", null, Settled, BoardVisibility.Private);
        await using (var owner = OwnerContext())
        {
            owner.Boards.Add(board);
            await owner.SaveChangesAsync();
        }

        await ItemsAsync(_a, board.Id, 1, Settled);

        var (_, json) = await DriftRouteAsync(admin, _a.WorkspaceId);

        json!["missing"]!.GetValue<int>().Should().Be(1);
        Named(json).Should().BeEmpty("an Admin manages the workspace but may not read a private board without a grant");
        var (_, all) = await DriftRouteAsync(_a.User, _a.WorkspaceId);
        Named(all!).Should().ContainSingle("the Owner may read every board");
    }

    [Fact]
    public async Task AMemberIsRefused_AndAnotherAccountIsAnsweredLikeAMadeUpWorkspace()
    {
        var member = await AppRoleMembers.AddAsync(_fixture, _a, "DriftMember", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        (await DriftRouteAsync(member, _a.WorkspaceId)).Status.Should().Be(HttpStatusCode.Forbidden);
        var made = await DriftRouteAsync(_b.User, Guid.NewGuid());
        (await DriftRouteAsync(_b.User, _a.WorkspaceId)).Status.Should().Be(made.Status);
        made.Status.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
    }
}
