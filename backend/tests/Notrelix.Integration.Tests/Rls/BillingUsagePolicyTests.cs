using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;
using Xunit.Abstractions;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Billing meters seats and storage across every workspace of an account, while a workspace-level caller's
/// rows stop at the workspaces they hold. The definer functions return counts only, and only for a workspace
/// the caller holds; they never widen what a table exposes.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingUsagePolicyTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _secondWorkspaceId;

    private readonly ITestOutputHelper _output;

    public BillingUsagePolicyTests(AppRoleTestContainer fixture, ITestOutputHelper output) => (_fixture, _output) = (fixture, output);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-a@example.com", "BillingA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-b@example.com", "BillingB", "hash");
        await SeedSecondWorkspaceOfAccountAAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// A second workspace of account A that the caller (owner of the first workspace) does not hold, with one
    /// member of its own and one guest, and an attachment row of 1000 bytes in the first workspace.
    /// </summary>
    private async Task SeedSecondWorkspaceOfAccountAAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var second = Workspace.Create(_a.AccountId, _a.User.Id, "Second WS", $"ws2-{Guid.NewGuid():N}"[..16], now);
        _secondWorkspaceId = second.Id;
        var colleague = await AppRoleUsers.AddAsync(_fixture, $"colleague-{Guid.NewGuid():N}@example.com", "Colleague", "hash");
        var guest = await AppRoleUsers.AddAsync(_fixture, $"guest-{Guid.NewGuid():N}@example.com", "Guest", "hash");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Workspaces.Add(second);
        ctx.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, second.Id, colleague.Id, WorkspaceRole.Member, _a.User.Id, now));
        ctx.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, second.Id, guest.Id, WorkspaceRole.Guest, _a.User.Id, now));
        await ctx.SaveChangesAsync();
        Colleague = colleague.Id;
        Guest = guest.Id;
    }

    private Guid Colleague { get; set; }
    private Guid Guest { get; set; }

    private async Task<T> AsCallerOfAAsync<T>(Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> work)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand(
            "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), " +
            "set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', 'app', true)",
            connection, transaction))
        {
            scope.Parameters.AddWithValue("u", _a.User.Id.ToString());
            scope.Parameters.AddWithValue("a", _a.AccountId.ToString());
            scope.Parameters.AddWithValue("w", _a.WorkspaceId.ToString());
            await scope.ExecuteNonQueryAsync();
        }

        return await work(connection, transaction);
    }

    /// <summary>The counts, or null when the function returns no row.</summary>
    private static async Task<(int Members, int Guests, long Bytes)?> UsageAsync(
        NpgsqlConnection c, NpgsqlTransaction t, Guid account, Guid? workspace)
    {
        await using var command = new NpgsqlCommand(
            "SELECT member_seats, guest_seats, storage_bytes FROM ops.billing_account_usage(@a, @w)", c, t);
        command.Parameters.AddWithValue("a", account);
        command.Parameters.Add(new NpgsqlParameter("w", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)workspace ?? DBNull.Value });
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt64(2));
    }

    private static async Task<bool> HasSeatAsync(
        NpgsqlConnection c, NpgsqlTransaction t, Guid account, Guid workspace, Guid user, bool guest)
    {
        await using var command = new NpgsqlCommand("SELECT ops.billing_has_seat(@a, @w, @u, @g)", c, t);
        command.Parameters.AddWithValue("a", account);
        command.Parameters.AddWithValue("w", workspace);
        command.Parameters.AddWithValue("u", user);
        command.Parameters.AddWithValue("g", guest);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task Usage_SumsTheWholeAccountEvenThoughTheCallerHoldsOneWorkspace()
    {
        await AsCallerOfAAsync(async (c, t) =>
        {
            await using var rows = new NpgsqlCommand(
                "SELECT count(*) FROM workspace.workspace_members WHERE workspace_id = @w", c, t);
            rows.Parameters.AddWithValue("w", _secondWorkspaceId);
            ((long)(await rows.ExecuteScalarAsync())!).Should().Be(0, "the table itself hides the second workspace");

            var usage = await UsageAsync(c, t, _a.AccountId, _a.WorkspaceId);

            usage!.Value.Members.Should().Be(2, "the owner of the first workspace plus the colleague of the second");
            usage.Value.Guests.Should().Be(1);
            return 0;
        });
    }

    [Fact]
    public async Task Usage_AnswersNothingForAWorkspaceTheCallerDoesNotHold_NeverAZero()
    {
        await AsCallerOfAAsync(async (c, t) =>
        {
            (await UsageAsync(c, t, _b.AccountId, _b.WorkspaceId)).Should().BeNull("another tenant's workspace, and a zero would read as free seats");
            (await UsageAsync(c, t, _a.AccountId, _secondWorkspaceId)).Should().BeNull("a workspace of the account the caller does not hold");
            (await UsageAsync(c, t, _b.AccountId, null)).Should().BeNull("another tenant's account");
            return 0;
        });
    }

    [Fact]
    public async Task Usage_WithNoWorkspaceNamed_AnswersWhoHoldsTheAccount_TheSameCounts()
    {
        await AsCallerOfAAsync(async (c, t) =>
        {
            var named = await UsageAsync(c, t, _a.AccountId, _a.WorkspaceId);
            (await UsageAsync(c, t, _a.AccountId, null)).Should().Be(named);
            return 0;
        });
    }

    [Fact]
    public async Task Seat_IsHeldWhenThePersonHoldsTheKindOfSeatAnywhereInTheAccount()
    {
        await AsCallerOfAAsync(async (c, t) =>
        {
            (await HasSeatAsync(c, t, _a.AccountId, _a.WorkspaceId, Colleague, guest: false)).Should().BeTrue();
            (await HasSeatAsync(c, t, _a.AccountId, _a.WorkspaceId, Colleague, guest: true)).Should().BeFalse();
            (await HasSeatAsync(c, t, _a.AccountId, _a.WorkspaceId, Guest, guest: true)).Should().BeTrue();
            (await HasSeatAsync(c, t, _a.AccountId, _a.WorkspaceId, Guid.NewGuid(), guest: false)).Should().BeFalse();
            (await HasSeatAsync(c, t, _b.AccountId, _b.WorkspaceId, _b.User.Id, guest: false))
                .Should().BeFalse("a workspace the caller does not hold answers nothing");
            return 0;
        });
    }

    // ───────────────────────── Stored bytes ─────────────────────────

    /// <summary>Raw rows: <paramref name="count"/> files of <paramref name="bytes"/> each; no parent rows are needed for a sum.</summary>
    private async Task StoreFilesAsync(string account, int count, long bytes, string key = "'k/' || gen_random_uuid()", string purgedAt = "NULL")
        => await AsOwnerAsync(
            $"""
             SET session_replication_role = replica;
             INSERT INTO collab.attachments
                 (id, account_id, workspace_id, type, resource_type, resource_id, file_name, file_size, mime_type, storage_key, created_at, deleted_at, purged_at)
             SELECT gen_random_uuid(), {account}, '{_secondWorkspaceId}', 'Document', 'documents.page', gen_random_uuid(), 'f', {bytes}, 'application/zip', {key},
                    now(), {purgedAt}, {purgedAt}
               FROM generate_series(1, {count}) AS n;
             """);

    private async Task AsOwnerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The stored bytes, or null when the caller may not read them.</summary>
    private static async Task<long?> StorageAsync(NpgsqlConnection c, NpgsqlTransaction t, Guid account, Guid? workspace)
    {
        await using var command = new NpgsqlCommand("SELECT ops.billing_storage_used(@a, @w)", c, t);
        command.Parameters.AddWithValue("a", account);
        command.Parameters.Add(new NpgsqlParameter("w", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)workspace ?? DBNull.Value });
        return await command.ExecuteScalarAsync() as long?;
    }

    [Fact]
    public async Task Storage_SumsEveryStoredFileOfTheAccount_ButNoLinkAndNoErasedFile()
    {
        await StoreFilesAsync($"'{_a.AccountId}'", count: 3, bytes: 1000);
        await StoreFilesAsync($"'{_a.AccountId}'", count: 1, bytes: 50_000, key: "NULL");
        await StoreFilesAsync($"'{_a.AccountId}'", count: 1, bytes: 70_000, purgedAt: "now()");
        await StoreFilesAsync($"'{_b.AccountId}'", count: 1, bytes: 900_000);

        await AsCallerOfAAsync(async (c, t) =>
        {
            (await StorageAsync(c, t, _a.AccountId, _a.WorkspaceId)).Should().Be(3000, "the files sit in a workspace the caller does not hold");
            (await StorageAsync(c, t, _a.AccountId, null)).Should().Be(3000);
            (await UsageAsync(c, t, _a.AccountId, _a.WorkspaceId))!.Value.Bytes.Should().Be(3000, "the plan page shows the same number");
            return 0;
        });
    }

    [Fact]
    public async Task Storage_AnswersNothingWithoutAccess_NeverAZero()
    {
        await AsCallerOfAAsync(async (c, t) =>
        {
            (await StorageAsync(c, t, _b.AccountId, _b.WorkspaceId)).Should().BeNull("another tenant's workspace, and a zero would read as free space");
            (await StorageAsync(c, t, _b.AccountId, null)).Should().BeNull("another tenant's account");
            (await StorageAsync(c, t, _a.AccountId, _secondWorkspaceId)).Should().BeNull("a workspace of the account the caller does not hold");
            return 0;
        });
    }

    /// <summary>
    /// Every upload runs this sum, so it must reach the account's own files through its index and never read another
    /// account's rows. Whether the table is visited as well depends on what a concurrent snapshot lets VACUUM mark.
    /// </summary>
    [Fact]
    public async Task Storage_IsSummedThroughItsIndex_WhateverOtherAccountsStore()
    {
        await StoreFilesAsync($"'{_a.AccountId}'", count: 2_000, bytes: 10);
        await StoreFilesAsync("md5((n % 40)::text)::uuid", count: 40_000, bytes: 10);
        await AsOwnerAsync("VACUUM (ANALYZE) collab.attachments");

        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            EXPLAIN (ANALYZE, BUFFERS, COSTS OFF)
            SELECT COALESCE(SUM(a.file_size), 0)::bigint
              FROM collab.attachments a
             WHERE a.account_id = @a AND a.storage_key IS NOT NULL AND a.purged_at IS NULL
            """, connection);
        command.Parameters.AddWithValue("a", _a.AccountId);
        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) plan.Add(reader.GetString(0));
        var text = string.Join(Environment.NewLine, plan);
        _output.WriteLine(text);

        text.Should().Contain("ix_attachments_account_stored_bytes").And.Contain($"account_id = '{_a.AccountId}'");
        text.Should().NotContain("Seq Scan").And.NotContain("Rows Removed by Filter");
    }
}
