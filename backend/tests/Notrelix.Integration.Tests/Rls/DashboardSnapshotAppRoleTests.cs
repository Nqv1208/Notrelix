using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Dashboard snapshots over HTTP on the application role: a snapshot keeps the figures it was stored with while the live dashboard
/// follows the boards, says what changed since, is read with the schema it was stored with, and is the dashboard owner's alone.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class DashboardSnapshotAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private Guid _keptBoard;
    private Guid _goneBoard;
    private WebApplicationFactory<Program>? _factory;

    public DashboardSnapshotAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    private string Workspace => $"/api/v1/workspaces/{_a.WorkspaceId}";

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-snapshot@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-snapshot@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "SnapshotMember", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        _keptBoard = AddBoard(ctx, "Kept", items: 1);
        _goneBoard = AddBoard(ctx, "Gone", items: 2);
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private Guid AddBoard(Notrelix.Infrastructure.Data.ApplicationDbContext ctx, string title, int items)
    {
        var board = Board.Create(_a.AccountId, _a.WorkspaceId, _a.User.Id, title, null, Now, BoardVisibility.Workspace);
        var group = BoardGroup.Create(
            _a.AccountId, _a.WorkspaceId, board.Id, "G", Color.Create("#808080"), FractionalIndex.Create("a0"), _a.User.Id, Now);
        ctx.Boards.Add(board);
        ctx.BoardGroups.Add(group);
        for (var i = 0; i < items; i++)
            ctx.BoardItems.Add(BoardItem.CreateRoot(
                _a.AccountId, _a.WorkspaceId, board.Id, group.Id, $"{title} {i}", FractionalIndex.Create($"a{i}"), _a.User.Id, Now));
        return board.Id;
    }

    private async Task<(HttpStatusCode Status, JsonNode? Body)> SendAsync(
        User who, HttpMethod method, string url, object? body = null, string? key = null)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text));
    }

    private async Task<JsonNode> OkAsync(User who, HttpMethod method, string url, object? body = null, string? key = null)
    {
        var (status, answer) = await SendAsync(who, method, url, body, key);
        ((int)status).Should().BeInRange(200, 299, $"{method} {url} answered {answer?.ToJsonString()}");
        return answer ?? new JsonObject();
    }

    /// <summary>A dashboard of the person with one "items by status" widget over the whole workspace, or over the boards given.</summary>
    private async Task<string> DashboardAsync(User owner, params Guid[] boards)
    {
        var id = (await OkAsync(owner, HttpMethod.Post, $"{Workspace}/dashboards", new { name = "Numbers" })).GetValue<Guid>();
        var root = $"{Workspace}/dashboards/{id}";
        object scope = boards.Length == 0 ? new { } : new { boardIds = boards };
        await OkAsync(owner, HttpMethod.Post, $"{root}/widgets", new
        {
            title = "Status",
            type = "ItemsByStatus",
            config = new { scope, weeks = 8 },
            x = 0,
            y = 0,
            w = 4,
            h = 1,
            expectedVersion = 1,
        });
        return root;
    }

    private async Task<string> CapturedAsync(User owner, string dashboard)
    {
        (await OkAsync(owner, HttpMethod.Post, $"{dashboard}/snapshots"))["stored"]!.GetValue<int>().Should().Be(1);
        var entry = (await OkAsync(owner, HttpMethod.Get, $"{dashboard}/snapshots"))["items"]!.AsArray().Should().ContainSingle().Subject!;
        entry["schemaVersion"]!.GetValue<int>().Should().Be(2);
        return $"{dashboard}/snapshots/{entry["id"]!.GetValue<Guid>()}";
    }

    private static string[] Notes(JsonNode snapshot) => snapshot["notes"]!.AsArray().Select(n => n!.GetValue<string>()).ToArray();

    private async Task<int> SqlAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(sql, owner);
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value);
        return await command.ExecuteNonQueryAsync();
    }

    private async Task<long> VersionOfAsync(Guid board)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.Boards.IgnoreQueryFilters().Where(b => b.Id == board).Select(b => b.Version).SingleAsync();
    }

    [Fact]
    public async Task ADeletedBoard_LeavesTheLiveFigures_AndTheOldSnapshotKeepsItsOwnWithANote()
    {
        var dashboard = await DashboardAsync(_a.User);
        var snapshot = await CapturedAsync(_a.User, dashboard);
        var before = await OkAsync(_a.User, HttpMethod.Get, snapshot);
        before["state"]!.GetValue<string>().Should().Be("Ready");
        before["figures"]!["total"]!.GetValue<int>().Should().Be(3);
        Notes(before).Should().BeEmpty();
        await OkAsync(_a.User, HttpMethod.Post, $"{Workspace}/work-placements/rebuild");
        (await OkAsync(_a.User, HttpMethod.Get, $"{Workspace}/metrics/work-item-count"))["active"]!.GetValue<int>().Should().Be(3);

        await OkAsync(_a.User, HttpMethod.Delete, $"/api/v1/boards/{_goneBoard}?expectedVersion={await VersionOfAsync(_goneBoard)}");

        (await OkAsync(_a.User, HttpMethod.Get, dashboard))["widgets"]![0]!["figures"]!["total"]!.GetValue<int>()
            .Should().Be(1, "the live dashboard counts what exists now");
        (await OkAsync(_a.User, HttpMethod.Get, $"{Workspace}/work-report"))["report"]!["total"]!.GetValue<int>().Should().Be(1);
        (await OkAsync(_a.User, HttpMethod.Get, $"{Workspace}/metrics/work-item-count"))["active"]!.GetValue<int>()
            .Should().Be(1, "the projected Metric leaves the board out as well");

        var after = await OkAsync(_a.User, HttpMethod.Get, snapshot);
        after["figures"]!.ToJsonString().Should().Be(before["figures"]!.ToJsonString(), "a snapshot is what was reported then");
        after["sourceCutoff"]!.ToJsonString().Should().Be(before["sourceCutoff"]!.ToJsonString());
        Notes(after).Should().Equal("SourceDeleted");
        after["deletedBoards"]!.GetValue<int>().Should().Be(1);
    }

    [Fact]
    public async Task ASnapshotIsTheOwnersAlone_EvenWhenTheDashboardIsShared()
    {
        var dashboard = await DashboardAsync(_a.User);
        var snapshot = await CapturedAsync(_a.User, dashboard);
        await OkAsync(_a.User, HttpMethod.Put, $"{dashboard}/visibility", new { visibility = "Workspace", expectedVersion = 2 });
        (await SendAsync(_member, HttpMethod.Get, dashboard)).Status.Should().Be(HttpStatusCode.OK, "the member opens the shared dashboard");

        foreach (var who in new[] { _member, _b.User })
        {
            (await SendAsync(who, HttpMethod.Get, snapshot)).Status.Should().Be(HttpStatusCode.NotFound);
            (await SendAsync(who, HttpMethod.Get, $"{dashboard}/snapshots")).Status.Should().Be(HttpStatusCode.NotFound);
            (await SendAsync(who, HttpMethod.Post, $"{dashboard}/snapshots")).Status.Should().Be(HttpStatusCode.NotFound);
        }

        // A snapshot answers only under the dashboard it was made from.
        var other = await DashboardAsync(_a.User);
        (await SendAsync(_a.User, HttpMethod.Get, $"{other}/snapshots/{snapshot[(snapshot.LastIndexOf('/') + 1)..]}"))
            .Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ABoardTheOwnerMayNoLongerRead_HidesTheFigures()
    {
        var snapshot = await CapturedAsync(_member, await DashboardAsync(_member));
        (await OkAsync(_member, HttpMethod.Get, snapshot))["figures"]!["total"]!.GetValue<int>().Should().Be(3);

        await SqlAsync("UPDATE work.boards SET visibility = 'Private' WHERE id = @id", ("id", _goneBoard));

        var hidden = await OkAsync(_member, HttpMethod.Get, snapshot);
        hidden["state"]!.GetValue<string>().Should().Be("NotReadable");
        hidden["figures"].Should().BeNull();
        Notes(hidden).Should().BeEmpty("a board that is hidden is not called deleted");
    }

    [Fact]
    public async Task ASchemaOneRow_IsReadAsItWas_AndASchemaWithoutAReaderIsRefused()
    {
        var snapshot = await CapturedAsync(_a.User, await DashboardAsync(_a.User, _keptBoard));
        var id = Guid.Parse(snapshot[(snapshot.LastIndexOf('/') + 1)..]);
        var stored = $$$"""
            {"title":"Old status","widgetType":"ItemsByStatus","config":{"scope":{"boardIds":["{{{_keptBoard}}}"]},"weeks":8},
             "figures":{"state":"Ready","someBoardsHidden":false,"boardCount":1,"total":41,"done":7,"byStatus":[]}}
            """;
        (await SqlAsync(
            "UPDATE reporting.reporting_snapshots SET schema_version = 1, metric_version = 2, data = @d::jsonb WHERE id = @id",
            ("d", stored), ("id", id))).Should().Be(1);

        var old = await OkAsync(_a.User, HttpMethod.Get, snapshot);
        old["schemaVersion"]!.GetValue<int>().Should().Be(1);
        old["title"]!.GetValue<string>().Should().Be("Old status");
        old["figures"]!["total"]!.GetValue<int>().Should().Be(41, "the recorded figure, not a new count");
        old["figures"]!["done"]!.GetValue<int>().Should().Be(7);
        Notes(old).Should().Equal("MetricVersionChanged");

        await SqlAsync("UPDATE reporting.reporting_snapshots SET schema_version = 9 WHERE id = @id", ("id", id));
        var (status, problem) = await SendAsync(_a.User, HttpMethod.Get, snapshot);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        problem!.ToJsonString().Should().Contain("Analytics_Snapshot_UnknownSchema").And.NotContain("Old status", "nothing of a row it cannot read is shown");
    }

    [Fact]
    public async Task ARetriedCaptureStoresOnce_AndTheListPagesNewestFirst()
    {
        var dashboard = await DashboardAsync(_a.User);
        var key = Guid.NewGuid().ToString("D");
        await OkAsync(_a.User, HttpMethod.Post, $"{dashboard}/snapshots", key: key);
        (await OkAsync(_a.User, HttpMethod.Post, $"{dashboard}/snapshots", key: key))["stored"]!.GetValue<int>().Should().Be(1, "the first answer");
        await SqlAsync(
            """
            INSERT INTO reporting.reporting_snapshots
                (id, account_id, workspace_id, report_type, schema_version, data, captured_at, subject_id, metric_id, metric_version, source_cutoff)
            SELECT gen_random_uuid(), account_id, workspace_id, report_type, schema_version, data, captured_at, subject_id, metric_id,
                   metric_version, source_cutoff - n * interval '1 day'
            FROM reporting.reporting_snapshots, generate_series(1, 2) n
            """);

        var cutoffs = new List<DateTimeOffset>();
        string? cursor = null;
        do
        {
            var page = await OkAsync(_a.User, HttpMethod.Get, $"{dashboard}/snapshots?limit=2{(cursor is null ? "" : $"&cursor={cursor}")}");
            cutoffs.AddRange(page["items"]!.AsArray().Select(e => e!["sourceCutoff"]!.GetValue<DateTimeOffset>()));
            cursor = page["nextCursor"]?.GetValue<string>();
        }
        while (cursor is not null);

        cutoffs.Should().HaveCount(3).And.OnlyHaveUniqueItems().And.BeInDescendingOrder();
        (await SendAsync(_a.User, HttpMethod.Get, $"{dashboard}/snapshots?cursor=nonsense")).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task NoForeignKeyCarriesADeletionFromASourceIntoAnalytics()
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT coalesce(string_agg(c.conrelid::regclass || ' -> ' || c.confrelid::regclass, ', '), '')
            FROM pg_constraint c
            JOIN pg_class child ON child.oid = c.conrelid
            JOIN pg_class parent ON parent.oid = c.confrelid
            WHERE c.contype = 'f'
              AND child.relnamespace IN ('reporting'::regnamespace, 'analytics'::regnamespace)
              AND parent.relnamespace NOT IN ('reporting'::regnamespace, 'analytics'::regnamespace)
            """, owner);
        ((string)(await command.ExecuteScalarAsync())!).Should().BeEmpty("a source deletion reaches Analytics as a fact, not as a cascade (ANA-017)");
    }
}
