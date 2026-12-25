using System.Text.RegularExpressions;
using Npgsql;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// 057_child_row_read_fast_path.sql changes how the read policy of five tables without a workspace column is answered, never what it
/// shows. For each table every person reads the ids of its rows under the policy of 008 and under the one of 057: both lists must be the
/// same, the people of a Workspace read every row below it and nothing of another one, and everybody else reads nothing. The rule is the
/// Workspace's, as before: which boards of it a member or a guest may open is decided by the Application, not by these policies.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ChildRowReadPolicyTests(AppRoleTestContainer fixture) : IAsyncLifetime
{
    private static readonly (string Table, string Key, string Parent)[] Children =
    [
        ("board_members", "board_id", "boards"),
        ("checklist_items", "checklist_id", "checklists"),
        ("approval_steps", "approval_request_id", "approval_requests"),
        ("saved_filter_rules", "saved_filter_id", "saved_filters"),
        ("saved_filter_sort_rules", "saved_filter_id", "saved_filters"),
    ];

    internal static IEnumerable<string> Tables => Children.Select(c => $"work.{c.Table}");

    private sealed record Person(string Name, Guid? User, AppRoleTenant? Tenant, bool Reads, bool Invitation = false);

    private readonly List<Person> _people = [];
    private AppRoleTenant _a = null!;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(fixture, "child-rows-a@example.com", "ChildA", "hash");
        var b = await AppRoleTenants.SeedAsync(fixture, "child-rows-b@example.com", "ChildB", "hash");
        var sibling = await SiblingWorkspaceAsync(_a);

        await using var owner = new NpgsqlConnection(fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await SeedBoardsAsync(owner, _a, sibling, b);
        foreach (var tenant in new[] { _a, sibling, b }) await SeedChildrenAsync(owner, tenant);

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
            new("owner", _a.User.Id, _a, true),
            new("admin", await Add(_a, "Admin", WorkspaceRole.Admin), _a, true),
            new("member", await Add(_a, "Member", WorkspaceRole.Member), _a, true),
            new("guest with one board", boardGuest, _a, true),
            new("guest with one item", itemGuest, _a, true),
            new("removed member", await Add(_a, "Removed", WorkspaceRole.Member, WorkspaceMemberStatus.Removed), _a, false),
            new("person of another workspace of the account", await Add(sibling, "Sibling", WorkspaceRole.Member), _a, false),
            new("person of another account", b.User.Id, _a, false),
            new("anonymous invitation preview", null, _a, false, Invitation: true),
            new("login without a tenant context", null, null, false),
        ]);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task EveryPersonReadsTheSameRowsAsUnderThePolicyBefore()
    {
        await using var owner = new NpgsqlConnection(fixture.OwnerConnectionString);
        await owner.OpenAsync();
        var original = await ScriptAsync("008_policies_workspace_scoped_domain.sql");
        var fast = await ScriptAsync("057_child_row_read_fast_path.sql");

        Dictionary<string, List<Guid>> before;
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
        }
        finally
        {
            // Whatever happened above, leave the database as the apply leaves it for the tests that follow.
            await RunAsync(owner, fast);
        }

        (await FastPathTablesAsync(owner)).Should().BeEquivalentTo(Children.Select(c => $"{c.Table}.p_app_select"), "057 rewrites the read policy of the five tables and no write policy");
        var after = await ReadAllAsync();

        foreach (var (table, key, parent) in Children)
        {
            var all = await IdsAsync(owner, null, $"SELECT id FROM work.{table} ORDER BY id");
            var ofTheWorkspace = await IdsAsync(owner, null, $"SELECT c.id FROM work.{table} c JOIN work.{parent} p ON p.id = c.{key} WHERE p.workspace_id = '{_a.WorkspaceId}' ORDER BY c.id");
            ofTheWorkspace.Should().HaveCount(4, $"one row of {table} below the workspace's visible, private, archived and deleted parent");
            all.Should().HaveCount(12, "each of the three workspaces holds as many");
            foreach (var person in _people)
            {
                var reader = $"{table} | {person.Name}";
                after[reader].Should().Equal(before[reader], reader);
                after[reader].Should().Equal(person.Reads ? ofTheWorkspace : [], reader);
            }
        }
    }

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
                    (await IdsAsync(app, tx, "SELECT id FROM work.boards")).Should().ContainSingle("the preview shows the board the invitation names");
                }
            }

            foreach (var (table, _, _) in Children)
                read[$"{table} | {person.Name}"] = await IdsAsync(app, tx, $"SELECT id FROM work.{table} ORDER BY id");
        }

        return read;
    }

    /// <summary>The policies of the five tables that hold the fast path.</summary>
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
            var kinds = new List<string> { "'visibility', 'Private'", "'is_archived', true, 'archived_at', now()", "'deleted_at', now()" };
            if (tenant.BoardId == source.BoardId && tenant.WorkspaceId != source.WorkspaceId) kinds.Add("'visibility', 'Workspace'");
            foreach (var kind in kinds)
                await RunAsync(owner, $"INSERT INTO work.boards SELECT (jsonb_populate_record(b, jsonb_build_object('id', gen_random_uuid(), 'account_id', @a, 'workspace_id', @w, {kind}))).* FROM work.boards b WHERE b.id = @b",
                    ("a", tenant.AccountId), ("w", tenant.WorkspaceId), ("b", source.BoardId));
        }
    }

    /// <summary>
    /// Below every board one member, one checklist with an item, one approval request with a step and one saved filter with a rule of
    /// each kind. The parents of an archived or deleted board are deleted too, where they can be. Written as the owner with foreign
    /// keys not enforced: the subject is the policy, not the schema.
    /// </summary>
    private static async Task SeedChildrenAsync(NpgsqlConnection owner, AppRoleTenant tenant)
    {
        await RunAsync(owner, "SET session_replication_role = replica");
        var boards = await IdsAsync(owner, null, $"SELECT id FROM work.boards WHERE workspace_id = '{tenant.WorkspaceId}'");
        foreach (var board in boards)
        {
            foreach (var parent in new[] { "checklists", "approval_requests", "saved_filters" })
                await InsertAsync(owner, parent, new()
                {
                    ["account_id"] = $"'{tenant.AccountId}'",
                    ["workspace_id"] = $"'{tenant.WorkspaceId}'",
                    ["board_id"] = $"'{board}'",
                    ["deleted_at"] = $"(SELECT coalesce(deleted_at, archived_at) FROM work.boards WHERE id = '{board}')",
                });
            await InsertAsync(owner, "board_members", new() { ["board_id"] = $"'{board}'" });
        }

        foreach (var (table, key, parent) in Children.Where(c => c.Parent != "boards"))
            foreach (var id in await IdsAsync(owner, null, $"SELECT id FROM work.{parent} WHERE workspace_id = '{tenant.WorkspaceId}'"))
                await InsertAsync(owner, table, new() { [key] = $"'{id}'" });
        await RunAsync(owner, "RESET session_replication_role");
    }

    /// <summary>One row with the given values; every other required column gets a value of its type.</summary>
    private static async Task InsertAsync(NpgsqlConnection owner, string table, Dictionary<string, string> given)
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

        await RunAsync(owner, $"INSERT INTO work.{table} ({string.Join(", ", columns.Keys)}) VALUES ({string.Join(", ", columns.Values)})");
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
