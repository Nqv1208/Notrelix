using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Fields;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;
using Xunit.Abstractions;
using JsonValue = Notrelix.Domain.SharedKernel.JsonValue;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// A report on the size the product promises (10 000 items on 200 boards) over HTTP on the application role, beside a
/// larger neighbour workspace: the figures are right, no item is loaded, and the number of queries is the one a small
/// workspace needs. The response time is written to the test output and never asserted, because a shared CI machine
/// cannot keep a time; the budget is 3 seconds at the 95th percentile.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class WorkReportScaleIntegrationTests : IAsyncLifetime
{
    private const int Boards = 200;
    private const int Items = 10_000;
    private const int NeighbourItems = 30_000;

    /// <summary>Requests per report for the written times: a few in CI, more for a measurement (NOTRELIX_REPORT_REQUESTS=40).</summary>
    private static readonly int Timed =
        int.TryParse(Environment.GetEnvironmentVariable("NOTRELIX_REPORT_REQUESTS"), out var n) && n > 0 ? n : 3;

    private readonly AppRoleTestContainer _fixture;
    private readonly ITestOutputHelper _output;
    private AppRoleTenant _large = null!;
    private AppRoleTenant _small = null!;
    private WebApplicationFactory<Program> _host = null!;

    public WorkReportScaleIntegrationTests(AppRoleTestContainer fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _large = await AppRoleTenants.SeedAsync(_fixture, "scale-large@example.com", "Large", "hash");
        _small = await AppRoleTenants.SeedAsync(_fixture, "scale-small@example.com", "Small", "hash");
        var neighbour = await AppRoleTenants.SeedAsync(_fixture, "scale-neighbour@example.com", "Neighbour", "hash");
        await SeedAsync(_large, Boards, Items);
        await SeedAsync(_small, 1, 8);
        await SeedAsync(neighbour, Boards, NeighbourItems);
        await OwnerAsync("ANALYZE");

        _host = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "api" });
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private async Task OwnerAsync(string sql)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c) { CommandTimeout = 120 };
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Boards with a group and a Status field through the Domain, then items copied in the database from one real item:
    /// every item has a status, two in three have an assignee, half are done and one in ten is open and overdue.
    /// </summary>
    private async Task SeedAsync(AppRoleTenant tenant, int boards, int items)
    {
        var now = DateTimeOffset.UtcNow;
        var past = now.AddDays(-60);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);

        Guid templateItem = default;
        for (var n = 0; n < boards; n++)
        {
            var board = n == 0
                ? await owner.Boards.SingleAsync(b => b.Id == tenant.BoardId)
                : Board.Create(tenant.AccountId, tenant.WorkspaceId, tenant.User.Id, $"Board {n}", null, past);
            if (n > 0) owner.Boards.Add(board);
            var group = BoardGroup.Create(tenant.AccountId, tenant.WorkspaceId, board.Id, "Work", Color.Create("#808080"), FractionalIndex.Create("a0"), tenant.User.Id, past);
            var status = BoardField.Create(
                tenant.AccountId, tenant.WorkspaceId, board.Id, "Status", FieldType.Status,
                FieldSettings.Create(JsonValue.Create("{\"transitions\":[]}")), FractionalIndex.Create("a0"), tenant.User.Id, past, isSystem: true);
            status.AddDefaultStatusOptions(tenant.User.Id, past);
            owner.AddRange(group, status);
            if (n > 0) continue;

            var item = BoardItem.CreateRoot(tenant.AccountId, tenant.WorkspaceId, board.Id, group.Id, "Template", FractionalIndex.Create("a0"), tenant.User.Id, past);
            item.UpdateFieldValue(status, FieldValue.Create(JsonValue.Create($"\"{status.Options.First().Id}\"")), tenant.User.Id, past);
            templateItem = item.Id;
            owner.BoardItems.Add(item);
            owner.BoardItemMembers.Add(BoardItemMember.Create(tenant.AccountId, tenant.WorkspaceId, board.Id, item.Id, tenant.User.Id, tenant.User.Id, past));
        }

        await owner.SaveChangesAsync();

        await OwnerAsync($"""
            CREATE TEMP TABLE plan AS
            WITH board AS (
                SELECT b.id AS board_id, g.id AS group_id, f.id AS field_id, (row_number() OVER (ORDER BY b.id) - 1) AS n,
                       (SELECT array_agg(o.id ORDER BY o.id) FROM work.field_options o WHERE o.field_id = f.id) AS options
                  FROM work.boards b
                  JOIN work.board_groups g ON g.board_id = b.id
                  JOIN work.board_fields f ON f.board_id = b.id
                 WHERE b.workspace_id = '{tenant.WorkspaceId}')
            SELECT i, gen_random_uuid() AS item_id, board_id, group_id, field_id, options[1 + (i / {boards}) % array_length(options, 1)] AS option_id
              FROM generate_series(0, {items - 2}) i JOIN board ON board.n = i % {boards};

            INSERT INTO work.board_items
            SELECT (jsonb_populate_record(t, jsonb_build_object(
                'id', p.item_id, 'board_id', p.board_id, 'group_id', p.group_id, 'name', 'Item ' || p.i, 'item_key', 'K-' || (p.i + 1000),
                'position', 'b' || lpad(p.i::text, 8, '0') || '1',
                'completed_at', CASE WHEN p.i % 2 = 0 THEN now() - make_interval(days => p.i % 50) END,
                'due_at', CASE WHEN p.i % 10 = 1 THEN now() - interval '1 day' END))).*
              FROM plan p, work.board_items t WHERE t.id = '{templateItem}';

            INSERT INTO work.board_item_values
            SELECT (jsonb_populate_record(t, jsonb_build_object('id', gen_random_uuid(), 'item_id', p.item_id, 'field_id', p.field_id) ||
                    jsonb_build_object('value', to_jsonb(p.option_id::text)))).*
              FROM plan p, work.board_item_values t WHERE t.item_id = '{templateItem}';

            INSERT INTO work.board_item_members
            SELECT (jsonb_populate_record(t, jsonb_build_object('id', gen_random_uuid(), 'item_id', p.item_id, 'board_id', p.board_id))).*
              FROM plan p, work.board_item_members t WHERE t.item_id = '{templateItem}' AND p.i % 3 < 2;

            DROP TABLE plan;
            """);
    }

    /// <summary>Every query the host runs while it is attached, with the number of rows read from it.</summary>
    private sealed class QueryLog : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly string _server;
        private readonly ConcurrentBag<IDisposable> _subscriptions = [];
        public ConcurrentQueue<(string Sql, int Rows)> Queries { get; } = [];

        public QueryLog(string connectionString)
        {
            _server = Server(connectionString);
            _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        // Other test databases run in the same process.
        private static string Server(string connectionString)
        {
            var parts = new NpgsqlConnectionStringBuilder(connectionString);
            return $"{parts.Host}:{parts.Port}";
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == DbLoggerCategory.Name) _subscriptions.Add(listener.Subscribe(this));
        }

        public void OnNext(KeyValuePair<string, object?> entry)
        {
            if (entry.Value is DataReaderDisposingEventData reader && Server(reader.Command.Connection!.ConnectionString) == _server)
                Queries.Enqueue((reader.Command.CommandText, reader.ReadCount));
        }

        public void OnCompleted() { }
        public void OnError(Exception error) { }
        public void Dispose() { foreach (var s in _subscriptions) s.Dispose(); }
    }

    private HttpClient ClientOf(AppRoleTenant tenant)
    {
        var client = _host.CreateClient();
        using var scope = _host.Services.CreateScope();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(tenant.User));
        return client;
    }

    private static async Task<JsonNode> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync($"/api/v1{path}");
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue($"GET {path} answered {(int)response.StatusCode}: {body}");
        return JsonNode.Parse(body)!;
    }

    private async Task<List<(string Sql, int Rows)>> QueriesOfAsync(HttpClient client, string path)
    {
        await GetAsync(client, path); // the first request also reads what later ones find cached
        using var log = new QueryLog(_fixture.AppConnectionString);
        await GetAsync(client, path);
        return log.Queries.ToList();
    }

    private static string Path(string report, AppRoleTenant tenant) => report switch
    {
        "workspace" => $"/workspaces/{tenant.WorkspaceId}/work-report?weeks=26",
        "person" => $"/workspaces/{tenant.WorkspaceId}/work-report?weeks=26&assigneeId={tenant.User.Id}",
        "board" => $"/boards/{tenant.BoardId}/report?weeks=26",
        "metric" => $"/workspaces/{tenant.WorkspaceId}/metrics/work-item-count",
        _ => throw new ArgumentOutOfRangeException(nameof(report)),
    };

    [Fact]
    public async Task AReportOverTenThousandItems_IsRight_LoadsNoItem_AndNeedsNoMoreQueriesThanASmallOne()
    {
        using var large = ClientOf(_large);
        using var small = ClientOf(_small);

        var report = (await GetAsync(large, Path("workspace", _large)))["report"]!;
        report["total"]!.GetValue<int>().Should().Be(Items, "the neighbour's items are not counted");
        report["done"]!.GetValue<int>().Should().Be(Items / 2);
        report["byStatus"]!.AsArray().Sum(s => s!["count"]!.GetValue<int>()).Should().Be(Items);

        foreach (var name in new[] { "workspace", "person", "board", "metric" })
        {
            var atScale = await QueriesOfAsync(large, Path(name, _large));
            var atRest = await QueriesOfAsync(small, Path(name, _small));

            atScale.Should().NotBeEmpty("the log must have seen the request");
            atScale.Should().HaveSameCount(atRest, $"the '{name}' report must not query per board or per item");
            // The widest read is one row per status option of each board: four or five options on 200 boards.
            atScale.Max(q => q.Rows).Should().BeLessThanOrEqualTo(Boards * 6, $"the '{name}' report must not load items: {atScale.MaxBy(q => q.Rows).Sql}");
            _output.WriteLine($"{name}: {atScale.Count} queries, widest {atScale.Max(q => q.Rows)} rows, {await TimesAsync(large, Path(name, _large))}");
        }
    }

    private static async Task<string> TimesAsync(HttpClient client, string path)
    {
        var times = new List<double>();
        for (var i = 0; i < Timed; i++)
        {
            var started = Stopwatch.GetTimestamp();
            await GetAsync(client, path);
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        times.Sort();
        return $"p50 {times[Timed / 2]:F0} ms, p95 {times[(int)Math.Ceiling(Timed * 0.95) - 1]:F0} ms, max {times[^1]:F0} ms over {Timed} requests";
    }
}
