using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Npgsql;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// 054_item_value_read_fast_path.sql and 057_child_row_read_fast_path.sql change how the read policy of seven tables without a
/// workspace column is answered, never what it shows. For each table every person reads the ids of its rows under the policy of 008 and
/// under the new one: both lists must be the same, and hold every row below the Workspaces the person belongs to and no other. The rule
/// is the Workspace's, as before: which boards of it a member or a guest may open is decided by the Application, not by these policies.
/// The second test reads the plan: a row asks its own parent only, however many parents other customers have.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ChildRowReadPolicyTests(AppRoleTestContainer fixture) : IAsyncLifetime
{
    private static readonly (string Table, string Key, string Parent)[] Children =
    [
        ("board_item_values", "item_id", "board_items"),
        ("field_options", "field_id", "board_fields"),
        ("board_members", "board_id", "boards"),
        ("checklist_items", "checklist_id", "checklists"),
        ("approval_steps", "approval_request_id", "approval_requests"),
        ("saved_filter_rules", "saved_filter_id", "saved_filters"),
        ("saved_filter_sort_rules", "saved_filter_id", "saved_filters"),
    ];

    /// <summary>The tables whose read policy 054 and 057 rewrite.</summary>
    internal static readonly string[] Tables = [.. Children.Select(c => $"work.{c.Table}")];

    private static readonly string[] Parents = [.. Children.Select(c => c.Parent).Distinct()];

    /// <summary>A person, the Workspace they ask for, and the Workspace whose rows they may read.</summary>
    private sealed record Person(string Name, Guid? User, AppRoleTenant? Tenant, AppRoleTenant? Reads, bool Invitation = false);

    private readonly List<Person> _people = [];
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(fixture, "child-rows-a@example.com", "ChildA", "hash");
        _b = await AppRoleTenants.SeedAsync(fixture, "child-rows-b@example.com", "ChildB", "hash");
        var sibling = await SiblingWorkspaceAsync(_a);

        await using var owner = new NpgsqlConnection(fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await SeedBoardsAsync(owner, _a, sibling, _b);
        foreach (var tenant in new[] { _a, sibling, _b }) await SeedChildrenAsync(owner, tenant);
        await SeedRowsWithoutAParentAsync(owner);

        async Task<Guid> Add(AppRoleTenant tenant, string name, WorkspaceRole role, WorkspaceMemberStatus status = WorkspaceMemberStatus.Active) =>
            (await AppRoleMembers.AddAsync(fixture, tenant, name, role, status, "hash")).Id;

        var boardGuest = await Add(_a, "BoardGuest", WorkspaceRole.Guest);
        var itemGuest = await Add(_a, "ItemGuest", WorkspaceRole.Guest);
        // The guest's one board is the private one.
        await RunAsync(owner, "UPDATE work.board_members SET user_id = @u WHERE id = (SELECT m.id FROM work.board_members m JOIN work.boards b ON b.id = m.board_id WHERE b.workspace_id = @w AND b.visibility = 'Private' LIMIT 1)", ("u", boardGuest), ("w", _a.WorkspaceId));
        // The invitation of an anonymous preview names that board too: it shows the board, never who is on it.
        await RunAsync(owner, "UPDATE workspace.workspace_invitations SET resource_kind = 'work-management.board', resource_level = 'Viewer', role = 'Guest', resource_id = (SELECT id FROM work.boards WHERE workspace_id = @w AND visibility = 'Private' LIMIT 1) WHERE token_hash = @h", ("w", _a.WorkspaceId), ("h", _a.InvitationTokenHash));

        _people.AddRange(
        [
            new("owner", _a.User.Id, _a, _a),
            new("admin", await Add(_a, "Admin", WorkspaceRole.Admin), _a, _a),
            new("member", await Add(_a, "Member", WorkspaceRole.Member), _a, _a),
            new("guest with one board", boardGuest, _a, _a),
            new("guest with one item", itemGuest, _a, _a),
            new("removed member", await Add(_a, "Removed", WorkspaceRole.Member, WorkspaceMemberStatus.Removed), _a, null),
            new("suspended member", await Add(_a, "Suspended", WorkspaceRole.Member, WorkspaceMemberStatus.Suspended), _a, null),
            // Holds no grant yet: only ops.has_workspace_access() lets this person in, the list of grants does not know them.
            new("person accepting the invitation", (await AppRoleUsers.AddAsync(fixture, _a.InvitationEmail, "Invitee", "hash")).Id, _a, _a, Invitation: true),
            // These two ask for A and hold a grant elsewhere: they read their own Workspace's rows and none of A's.
            new("person of another workspace of the account", await Add(sibling, "Sibling", WorkspaceRole.Member), _a, sibling),
            new("person of another account", _b.User.Id, _a, _b),
            new("anonymous invitation preview", null, _a, null, Invitation: true),
            new("login without a tenant context", null, null, null),
        ]);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task EveryPersonReadsTheSameRowsAsUnderThePolicyBefore()
    {
        await using var owner = new NpgsqlConnection(fixture.OwnerConnectionString);
        await owner.OpenAsync();
        var original = await ScriptAsync("008_policies_workspace_scoped_domain.sql");
        var fast = await ScriptAsync("054_item_value_read_fast_path.sql") + await ScriptAsync("057_child_row_read_fast_path.sql");

        Dictionary<string, List<Guid>> before;
        List<string> policiesBefore;
        try
        {
            foreach (var (table, _, _) in Children)
            {
                var rule = Regex.Match(original, $@"apply_scope_expression_policies\('work', '{table}',\s*'(?<rule>EXISTS [^;]*)'\);");
                rule.Success.Should().BeTrue($"008 gives work.{table} its rule");
                await RunAsync(owner, $"ALTER POLICY p_app_select ON work.{table} USING ({rule.Groups["rule"].Value})");
            }

            (await FastPathTablesAsync(owner)).Should().BeEmpty("the policies of 008 are in force for the first reading");
            before = await ReadAllAsync();
            policiesBefore = await PoliciesAsync(owner);
        }
        finally
        {
            // Whatever happened above, leave the database as the apply leaves it for the tests that follow.
            await RunAsync(owner, fast);
        }

        (await FastPathTablesAsync(owner)).Should().BeEquivalentTo(Children.Select(c => $"{c.Table}.p_app_select"), "054 and 057 rewrite the read policy of the seven tables and no write policy");
        (await PoliciesAsync(owner)).Except(policiesBefore).Select(policy => policy.Split(' ')[0]).Should().BeEquivalentTo(
            Children.Select(c => $"work.{c.Table}.p_app_select"), "no other policy of the database changes, of any table, command or role");
        var after = await ReadAllAsync();

        foreach (var (table, key, parent) in Children)
        {
            var all = await IdsAsync(owner, null, $"SELECT id FROM work.{table} ORDER BY id");
            var orphans = table == "board_item_values" ? 3 : 1;
            all.Should().HaveCount(12 + orphans, $"each of the three workspaces holds one row of {table} below its visible, private, archived and deleted board, and {orphans} belong to nothing the policy accepts");
            foreach (var person in _people)
            {
                var reader = $"{table} | {person.Name}";
                var expected = person.Reads is null
                    ? []
                    : await IdsAsync(owner, null, $"SELECT c.id FROM work.{table} c JOIN work.{parent} p ON p.id = c.{key} WHERE p.workspace_id = '{person.Reads.WorkspaceId}'{(table == "board_item_values" ? " AND EXISTS (SELECT 1 FROM work.board_fields f WHERE f.id = c.field_id AND f.board_id = p.board_id)" : "")} ORDER BY c.id");
                expected.Should().HaveCount(person.Reads is null ? 0 : 4, reader);
                after[reader].Should().Equal(before[reader], reader);
                after[reader].Should().Equal(expected, reader);
            }
        }
    }

    [Theory]
    [InlineData("never collected")]
    [InlineData("current")]
    [InlineData("of a much smaller table")]
    public async Task ARowAsksItsOwnParentAndNoParentOfAnotherWorkspace(string statistics)
    {
        const int foreignParents = 400;
        const int rowsPerForeignParent = 25;
        await using var owner = new NpgsqlConnection(fixture.OwnerConnectionString);
        await owner.OpenAsync();
        if (statistics == "of a much smaller table") await AnalyzeAsync(owner);
        await SeedManyAsync(owner, _b, foreignParents, rowsPerForeignParent);
        if (statistics == "current") await AnalyzeAsync(owner);
        // The number of calls is counted for this login only, and only while this test runs.
        await RunAsync(owner, "ALTER ROLE notrelix_app SET track_functions = 'all'");
        await RunAsync(owner, $"ALTER ROLE {new NpgsqlConnectionStringBuilder(fixture.AppConnectionString).Username} SET track_functions = 'all'");
        try
        {
            var failures = new List<string>();
            foreach (var (table, key, parent) in Children)
            {
                var own = await IdsAsync(owner, null, $"SELECT id FROM work.{parent} WHERE workspace_id = '{_a.WorkspaceId}'");
                var foreign = await IdsAsync(owner, null, $"SELECT id FROM work.{parent} WHERE workspace_id = '{_b.WorkspaceId}'");
                own.Should().HaveCount(4);
                foreign.Should().HaveCount(4 + foreignParents);
                foreach (var (reader, tenant, parents, rows) in new[]
                {
                    ("the small workspace, one parent", _a, own.Take(1), 1),
                    ("the small workspace, all its parents", _a, own, 4),
                    ("the large workspace, all its parents", _b, foreign, 4 + (foreignParents * rowsPerForeignParent)),
                })
                {
                    var query = $"SELECT id FROM work.{table} WHERE {key} = ANY (ARRAY[{string.Join(",", parents.Select(id => $"'{id}'"))}]::uuid[])";
                    // The owner sees also the values the policy must hide, those whose field belongs to another board.
                    var asked = (await IdsAsync(owner, null, query)).Count;
                    // A row the caller reads costs no call. A value whose field lies in another workspace costs one: that is how it is refused.
                    var refused = table != "board_item_values" ? 0
                        : (await IdsAsync(owner, null, $"SELECT c.id FROM ({query.Replace("SELECT id", "SELECT id, field_id")}) c JOIN work.board_fields f ON f.id = c.field_id WHERE f.workspace_id <> '{tenant.WorkspaceId}'")).Count;
                    refused.Should().BeLessThanOrEqualTo(1, "one such value is planted");
                    var plan = await PlanAsync(tenant, parent, query);
                    if (plan.Rows != rows) failures.Add($"{table}, {reader}: {plan.Rows} rows instead of {rows}");
                    if (plan.ParentsRead > asked) failures.Add($"{table}, {reader}: read {plan.ParentsRead} rows of {parent} for {asked} rows");
                    if (plan.AccessCalls != refused) failures.Add($"{table}, {reader}: {plan.AccessCalls} calls of ops.has_workspace_access() instead of {refused}");
                }
            }

            string.Join("\n", failures).Should().BeEmpty();
        }
        finally
        {
            await RunAsync(owner, "ALTER ROLE notrelix_app RESET track_functions");
            await RunAsync(owner, $"ALTER ROLE {new NpgsqlConnectionStringBuilder(fixture.AppConnectionString).Username} RESET track_functions");
        }
    }

    private sealed record Plan(double Rows, double ParentsRead, long AccessCalls);

    /// <summary>Runs the query as the owner of the Workspace and counts what the policy did for it.</summary>
    private async Task<Plan> PlanAsync(AppRoleTenant tenant, string parent, string sql)
    {
        await using var app = new NpgsqlConnection(fixture.AppConnectionString + ";Pooling=false");
        await app.OpenAsync();
        await using var tx = await app.BeginTransactionAsync();
        await RunAsync(app, "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', 'app', true)",
            ("u", tenant.User.Id.ToString()), ("a", tenant.AccountId.ToString()), ("w", tenant.WorkspaceId.ToString()));
        await using var explain = new NpgsqlCommand($"EXPLAIN (ANALYZE, FORMAT JSON) {sql}", app, tx);
        var root = JsonNode.Parse((string)(await explain.ExecuteScalarAsync())!)![0]!["Plan"]!;
        await using var calls = new NpgsqlCommand("SELECT coalesce(sum(calls), 0)::bigint, current_setting('track_functions') FROM pg_stat_xact_user_functions WHERE schemaname = 'ops' AND funcname = 'has_workspace_access'", app, tx);
        await using var r = await calls.ExecuteReaderAsync();
        await r.ReadAsync();
        r.GetString(1).Should().Be("all", "without counting, no call would be found");
        return new Plan(root["Actual Rows"]!.GetValue<double>(), RowsRead(root, parent), r.GetInt64(0));
    }

    private static double RowsRead(JsonNode node, string table)
    {
        double Of(string name) => node[name]?.GetValue<double>() ?? 0;
        var here = node["Relation Name"]?.GetValue<string>() == table ? (Of("Actual Rows") + Of("Rows Removed by Filter")) * Of("Actual Loops") : 0;
        return here + (node["Plans"]?.AsArray().Sum(child => RowsRead(child!, table)) ?? 0);
    }

    private static Task AnalyzeAsync(NpgsqlConnection owner) =>
        RunAsync(owner, $"ANALYZE {string.Join(", ", Parents.Concat(Children.Select(c => c.Table)).Select(t => $"work.{t}"))}");

    private async Task<Dictionary<string, List<Guid>>> ReadAllAsync()
    {
        var read = new Dictionary<string, List<Guid>>();
        foreach (var person in _people)
        {
            await using var app = new NpgsqlConnection(fixture.AppConnectionString);
            await app.OpenAsync();
            await using var tx = await app.BeginTransactionAsync();
            if (person.Tenant is { } tenant)
            {
                await RunAsync(app,
                    "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', 'app', true)",
                    ("u", person.User?.ToString() ?? ""), ("a", tenant.AccountId.ToString()), ("w", tenant.WorkspaceId.ToString()));
                if (person.Invitation)
                {
                    await RunAsync(app, "SELECT count(*) FROM ops.enter_token_scope('workspace-invitation', @h, @v)", ("h", tenant.InvitationTokenHash), ("v", tenant.InvitationHashVersion));
                    if (person.User is { } invitee)
                        (await IdsAsync(app, tx, $"SELECT '{invitee}'::uuid WHERE ops.enter_invitee_scope('{invitee}')")).Should().ContainSingle("the scope of the person accepting must open");
                    else
                        (await IdsAsync(app, tx, "SELECT id FROM work.boards")).Should().ContainSingle("the preview shows the board the invitation names");
                }
            }

            foreach (var (table, _, _) in Children)
                read[$"{table} | {person.Name}"] = await IdsAsync(app, tx, $"SELECT id FROM work.{table} ORDER BY id");
        }

        return read;
    }

    /// <summary>Every policy of the database in full, its name first.</summary>
    private static async Task<List<string>> PoliciesAsync(NpgsqlConnection owner)
    {
        await using var q = new NpgsqlCommand(
            "SELECT schemaname || '.' || tablename || '.' || policyname || ' ' || permissive || ' ' || cmd || ' ' || roles::text || ' ' || coalesce(qual, '-') || ' ' || coalesce(with_check, '-') FROM pg_policies ORDER BY 1", owner);
        var policies = new List<string>();
        await using var r = await q.ExecuteReaderAsync();
        while (await r.ReadAsync()) policies.Add(r.GetString(0));
        return policies;
    }

    /// <summary>The policies of the seven tables that hold the fast path.</summary>
    private static async Task<List<string>> FastPathTablesAsync(NpgsqlConnection owner)
    {
        await using var q = new NpgsqlCommand(
            "SELECT tablename || '.' || policyname FROM pg_policies WHERE schemaname = 'work' AND tablename = ANY (@t) AND (qual LIKE '%accessible_workspace_pairs%' OR with_check LIKE '%accessible_workspace_pairs%')", owner);
        q.Parameters.AddWithValue("t", Children.Select(c => c.Table).ToArray());
        var found = new List<string>();
        await using var r = await q.ExecuteReaderAsync();
        while (await r.ReadAsync()) found.Add(r.GetString(0));
        return found;
    }

    private async Task<AppRoleTenant> SiblingWorkspaceAsync(AppRoleTenant tenant)
    {
        var now = DateTimeOffset.UtcNow;
        var workspace = Workspace.Create(tenant.AccountId, tenant.User.Id, "Sibling WS", $"ws-{Guid.NewGuid():N}"[..16], now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var context = fixture.CreateOwnerContext(system);
        context.Workspaces.Add(workspace);
        await context.SaveChangesAsync();
        return tenant with { WorkspaceId = workspace.Id };
    }

    /// <summary>Each workspace ends with four boards: open to the workspace, private, archived and deleted, all copies of A's own.</summary>
    private static async Task SeedBoardsAsync(NpgsqlConnection owner, AppRoleTenant source, params AppRoleTenant[] others)
    {
        foreach (var tenant in others.Prepend(source))
        {
            var kinds = new List<string> { "'visibility', 'Private'", "'is_archived', true", "'deleted_at', now()" };
            if (tenant.BoardId == source.BoardId && tenant.WorkspaceId != source.WorkspaceId) kinds.Add("'visibility', 'Workspace'");
            foreach (var kind in kinds)
                await RunAsync(owner, $"INSERT INTO work.boards SELECT (jsonb_populate_record(b, jsonb_build_object('id', gen_random_uuid(), 'account_id', @a, 'workspace_id', @w, {kind}))).* FROM work.boards b WHERE b.id = @b",
                    ("a", tenant.AccountId), ("w", tenant.WorkspaceId), ("b", source.BoardId));
        }
    }

    /// <summary>
    /// Below every board one row of each table, each below a parent of its own. The parents of an archived or deleted board are
    /// deleted too, where they can be. Written as the owner with foreign keys not enforced: the subject is the policy, not the schema.
    /// </summary>
    private static async Task SeedChildrenAsync(NpgsqlConnection owner, AppRoleTenant tenant)
    {
        await RunAsync(owner, "SET session_replication_role = replica");
        foreach (var board in await IdsAsync(owner, null, $"SELECT id FROM work.boards WHERE workspace_id = '{tenant.WorkspaceId}'"))
        {
            var ids = Parents.ToDictionary(parent => parent, parent => parent == "boards" ? board : Guid.NewGuid());
            foreach (var parent in Parents.Where(parent => parent != "boards"))
                await InsertAsync(owner, parent, new()
                {
                    ["id"] = $"'{ids[parent]}'",
                    ["account_id"] = $"'{tenant.AccountId}'",
                    ["workspace_id"] = $"'{tenant.WorkspaceId}'",
                    ["board_id"] = $"'{board}'",
                    ["deleted_at"] = $"(SELECT CASE WHEN is_archived THEN now() ELSE deleted_at END FROM work.boards WHERE id = '{board}')",
                });
            foreach (var (table, key, parent) in Children)
                await InsertAsync(owner, table, new() { ["field_id"] = $"'{ids["board_fields"]}'", [key] = $"'{ids[parent]}'" });
        }

        await RunAsync(owner, "RESET session_replication_role");
    }

    /// <summary>
    /// Rows nobody reads: in each table one whose parent does not exist, and two values of an item whose field belongs to another board
    /// of the Workspace and to a board of another Workspace.
    /// </summary>
    private async Task SeedRowsWithoutAParentAsync(NpgsqlConnection owner)
    {
        await RunAsync(owner, "SET session_replication_role = replica");
        foreach (var (table, _, _) in Children) await InsertAsync(owner, table, []);
        var item = $"(SELECT id FROM work.board_items WHERE workspace_id = '{_a.WorkspaceId}' ORDER BY id LIMIT 1)";
        foreach (var fieldsOf in new[] { _a, _b })
            await InsertAsync(owner, "board_item_values", new()
            {
                ["item_id"] = item,
                ["field_id"] = $"(SELECT id FROM work.board_fields WHERE workspace_id = '{fieldsOf.WorkspaceId}' AND board_id <> (SELECT board_id FROM work.board_items WHERE id = {item}) LIMIT 1)",
            });
        await RunAsync(owner, "RESET session_replication_role");
    }

    /// <summary>Many more parents of one Workspace, each with many rows. The parents other than boards hang below one board.</summary>
    private static async Task SeedManyAsync(NpgsqlConnection owner, AppRoleTenant tenant, int parents, int rows)
    {
        await RunAsync(owner, "SET session_replication_role = replica");
        foreach (var parent in Parents)
            await InsertAsync(owner, parent, new()
            {
                ["account_id"] = $"'{tenant.AccountId}'",
                ["workspace_id"] = $"'{tenant.WorkspaceId}'",
                ["board_id"] = $"'{tenant.BoardId}'",
            }, $"generate_series(1, {parents}) n");
        foreach (var (table, key, parent) in Children)
            await InsertAsync(owner, table, new()
            {
                ["field_id"] = $"(ARRAY(SELECT id FROM work.board_fields WHERE board_id = '{tenant.BoardId}'))[n]",
                [key] = "p.id",
            }, $"work.{parent} p, generate_series(1, {rows}) n WHERE p.workspace_id = '{tenant.WorkspaceId}' AND NOT EXISTS (SELECT 1 FROM work.{table} c WHERE c.{key} = p.id)");
        await RunAsync(owner, "RESET session_replication_role");
    }

    /// <summary>One row with the given values, or one for each row of the source; every other required column gets a value of its type.</summary>
    private static async Task InsertAsync(NpgsqlConnection owner, string table, Dictionary<string, string> given, string? source = null)
    {
        var columns = new Dictionary<string, string>();
        await using (var q = new NpgsqlCommand(
            "SELECT column_name, udt_name, is_nullable = 'NO' AND column_default IS NULL FROM information_schema.columns WHERE table_schema = 'work' AND table_name = @t AND is_generated = 'NEVER' AND is_identity = 'NO'", owner))
        {
            q.Parameters.AddWithValue("t", table);
            await using var r = await q.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                if (given.TryGetValue(r.GetString(0), out var value)) columns[r.GetString(0)] = value;
                else if (r.GetBoolean(2)) columns[r.GetString(0)] = Any(r.GetString(1));
            }
        }

        await RunAsync(owner, $"INSERT INTO work.{table} ({string.Join(", ", columns.Keys)}) SELECT {string.Join(", ", columns.Values)}{(source is null ? "" : $" FROM {source}")}");
    }

    private static string Any(string type) => type switch
    {
        "uuid" => "gen_random_uuid()",
        "bool" => "false",
        "int4" or "int8" or "numeric" => "1",
        "timestamptz" => "now()",
        "jsonb" => "'{}'",
        _ => "left(md5(random()::text), 12)",
    };

    private static async Task<List<Guid>> IdsAsync(NpgsqlConnection connection, NpgsqlTransaction? tx, string sql)
    {
        await using var q = new NpgsqlCommand(sql, connection, tx);
        var ids = new List<Guid>();
        await using var r = await q.ExecuteReaderAsync();
        while (await r.ReadAsync()) ids.Add(r.GetGuid(0));
        return ids;
    }

    private static async Task RunAsync(NpgsqlConnection connection, string sql, params (string Name, object Value)[] args)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ScriptAsync(string name)
    {
        await using var stream = typeof(Notrelix.Infrastructure.Data.Rls.RlsPolicyApplier).Assembly.GetManifestResourceStream($"Notrelix.Infrastructure.Data.Rls.RlsSqlScripts.{name}")!;
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }
}
