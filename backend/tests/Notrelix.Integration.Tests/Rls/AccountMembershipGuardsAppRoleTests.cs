using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Identity.Users;
using Notrelix.Infrastructure.Accounts.Admin;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The database guards of the Account administration, called on the application login in a request scope set by hand
/// (the way RlsSessionContext sets it): the four rules of ops.set_account_member_grant, the domain auto-join caller check
/// and its sign-in binding, the closing and reopening guard with its closed_at window, and the workspace routes write
/// policy. Each test names one guard, so removing that guard turns exactly its tests red.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AccountMembershipGuardsAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _owner2 = null!;
    private User _admin = null!;
    private User _member = null!;
    private User _member2 = null!;
    private User _stranger = null!;
    private User _deleted = null!;
    private User _adminB = null!;

    public AccountMembershipGuardsAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        const string hash = "not-a-real-hash";
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-guards@example.com", "Aaa", hash);
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-guards@example.com", "Bbb", hash);
        _owner2 = await AppRoleUsers.AddAsync(_fixture, "owner2-guards@example.com", "Own2", hash);
        _admin = await AppRoleUsers.AddAsync(_fixture, "admin-guards@example.com", "Adm", hash);
        _member = await AppRoleUsers.AddAsync(_fixture, "member-guards@example.com", "Mem", hash);
        _member2 = await AppRoleUsers.AddAsync(_fixture, "member2-guards@example.com", "Mem2", hash);
        _stranger = await AppRoleUsers.AddAsync(_fixture, "stranger-guards@example.com", "Str", hash);
        _deleted = await AppRoleUsers.AddAsync(_fixture, "deleted-guards@example.com", "Del", hash);
        _adminB = await AppRoleUsers.AddAsync(_fixture, "adminb-guards@example.com", "AdmB", hash);
        await AddMemberAsync(_a.AccountId, _a.User, AccountRole.Owner);
        await AddMemberAsync(_a.AccountId, _owner2, AccountRole.Owner);
        await AddMemberAsync(_a.AccountId, _admin, AccountRole.Admin);
        await AddMemberAsync(_a.AccountId, _member, AccountRole.Member);
        await AddMemberAsync(_a.AccountId, _member2, AccountRole.Member);
        await AddMemberAsync(_a.AccountId, _deleted, AccountRole.Member);
        await AddMemberAsync(_b.AccountId, _b.User, AccountRole.Owner);
        await AddMemberAsync(_b.AccountId, _adminB, AccountRole.Admin);
        await OwnerExecAsync("UPDATE account.account_members SET deleted_at = now() WHERE account_id = @a AND user_id = @u", ("a", _a.AccountId), ("u", _deleted.Id));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task AddMemberAsync(Guid accountId, User user, AccountRole role)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AccountMembers.Add(AccountMember.Create(accountId, user.Id, role, user.Id, Now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: accountId, workspaceId: null, userId: user.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: [role.ToString()], permissionCodes: [],
            isAccountAdmin: role is AccountRole.Owner or AccountRole.Admin, isWorkspaceAdmin: false, grantedAt: Now));
        await ctx.SaveChangesAsync();
    }

    private async Task<T> OwnerScalarAsync<T>(string sql, params (string, object)[] p)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
        return (T)Convert.ChangeType(await cmd.ExecuteScalarAsync() ?? default(T)!, typeof(T));
    }

    private Task OwnerExecAsync(string sql, params (string, object)[] p) => OwnerScalarAsync<int>(sql + "; SELECT 0", p);

    private Task<string> GrantOfAsync(Guid account, User user) => OwnerScalarAsync<string>(
        "SELECT array_to_string(role_codes, ',') || '/' || membership_status || '/' || COALESCE(revoked_at::text, '-') FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL",
        ("a", account), ("u", user.Id));

    /// <summary>Runs one statement on the application login in the given request scope; returns the database's refusal text, or null.</summary>
    private async Task<string?> AsAppAsync(Guid? user, Guid? account, string sql, string scope = "app", params (string, object)[] p)
    {
        await using var c = new NpgsqlConnection(_fixture.AppConnectionString);
        await c.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        try
        {
            await using (var set = new NpgsqlCommand(
                "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), set_config('app.request_scope', @s, true)", c, tx))
            {
                set.Parameters.AddWithValue("u", user?.ToString() ?? "");
                set.Parameters.AddWithValue("a", account?.ToString() ?? "");
                set.Parameters.AddWithValue("s", scope);
                await set.ExecuteNonQueryAsync();
            }

            await using var cmd = new NpgsqlCommand(sql, c, tx);
            foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
            await cmd.ExecuteNonQueryAsync();
            await tx.CommitAsync();
            return null;
        }
        catch (PostgresException ex)
        {
            return ex.MessageText;
        }
    }

    private Task<string?> GrantAsync(User caller, Guid account, User target, string role, string state = "Active") =>
        AsAppAsync(caller.Id, account, "SELECT ops.set_account_member_grant(@a, @u, @r, @s, now())", "app",
            ("a", account), ("u", target.Id), ("r", role), ("s", state));

    // ---- ops.set_account_member_grant ---------------------------------------------------------------------------------

    [Fact]
    public async Task SetGrant_ForAPersonWhoIsNotAMember_OrWhoseMembershipIsDeleted_IsRefused()
    {
        (await GrantAsync(_admin, _a.AccountId, _stranger, "Member")).Should().Contain("not a member");
        (await GrantAsync(_admin, _a.AccountId, _deleted, "Member", "Removed")).Should().Contain("not a member");

        (await OwnerScalarAsync<long>("SELECT count(*) FROM authz.access_grants WHERE account_id = @a AND user_id = @u", ("a", _a.AccountId), ("u", _stranger.Id))).Should().Be(0, "no grant row is made for a person outside the Account");
        (await GrantAsync(_admin, _a.AccountId, _member, "SecurityAdmin")).Should().BeNull("a member is still granted");
    }

    [Fact]
    public async Task SetGrant_OnlyAnActiveOwner_GrantsChangesOrRemovesTheOwnerRole()
    {
        (await GrantAsync(_admin, _a.AccountId, _member, "Owner")).Should().Contain("only an Owner");
        (await GrantAsync(_admin, _a.AccountId, _owner2, "Member")).Should().Contain("only an Owner");
        (await GrantAsync(_admin, _a.AccountId, _owner2, "Owner", "Suspended")).Should().Contain("only an Owner");
        (await GrantAsync(_admin, _a.AccountId, _owner2, "Owner", "Removed")).Should().Contain("only an Owner");

        (await GrantOfAsync(_a.AccountId, _member)).Should().StartWith("Member/Active");
        (await GrantOfAsync(_a.AccountId, _owner2)).Should().StartWith("Owner/Active/-");
        (await GrantAsync(_a.User, _a.AccountId, _member, "Owner")).Should().BeNull("an Owner may make an Owner");
        (await GrantOfAsync(_a.AccountId, _member)).Should().StartWith("Owner/Active");
    }

    [Fact]
    public async Task SetGrant_OnlyAnActiveOwner_GrantsChangesOrRemovesTheAdminRole()
    {
        // The guard reads the membership row's role, so the Admin target is made an Admin there as well as in the grant.
        await OwnerExecAsync("UPDATE account.account_members SET role = 'Admin' WHERE account_id = @a AND user_id = @u",
            ("a", _a.AccountId), ("u", _member2.Id));
        (await GrantAsync(_a.User, _a.AccountId, _member2, "Admin")).Should().BeNull("an Owner may make an Admin");

        (await GrantAsync(_admin, _a.AccountId, _member, "Admin")).Should().Contain("only an Owner");
        (await GrantAsync(_admin, _a.AccountId, _member2, "Member")).Should().Contain("only an Owner");
        (await GrantAsync(_admin, _a.AccountId, _member2, "Admin", "Suspended")).Should().Contain("only an Owner");
        (await GrantAsync(_admin, _a.AccountId, _member2, "Admin", "Removed")).Should().Contain("only an Owner");

        (await GrantOfAsync(_a.AccountId, _member)).Should().StartWith("Member/Active");
        (await GrantOfAsync(_a.AccountId, _member2)).Should().StartWith("Admin/Active");
        (await GrantAsync(_a.User, _a.AccountId, _member2, "Member")).Should().BeNull("an Owner may demote an Admin");
        (await GrantOfAsync(_a.AccountId, _member2)).Should().StartWith("Member/Active");
    }

    [Fact]
    public async Task SetGrant_NobodyChangesTheirOwnGrant()
    {
        (await GrantAsync(_a.User, _a.AccountId, _a.User, "Admin")).Should().Contain("own grant");
        (await GrantAsync(_a.User, _a.AccountId, _a.User, "Owner", "Suspended")).Should().Contain("own grant");
        (await GrantAsync(_admin, _a.AccountId, _admin, "Owner")).Should().Contain("own grant");
        (await GrantAsync(_admin, _a.AccountId, _admin, "Member")).Should().Contain("own grant");

        (await GrantOfAsync(_a.AccountId, _a.User)).Should().StartWith("Owner/Active/-");
        (await GrantOfAsync(_a.AccountId, _admin)).Should().StartWith("Admin/Active/-");
    }

    [Fact]
    public async Task SetGrant_TheLastActiveOwner_IsNeverDemotedSuspendedOrRemoved()
    {
        // The Account of _b has exactly one Owner. The refusal text is not asserted: for the Owner's own change the
        // own-grant rule refuses as well, so only the grant staying put is the observable result.
        foreach (var (role, state) in new[] { ("Admin", "Active"), ("Owner", "Suspended"), ("Owner", "Removed") })
            (await GrantAsync(_b.User, _b.AccountId, _b.User, role, state)).Should().NotBeNull($"{role}/{state}");
        (await GrantOfAsync(_b.AccountId, _b.User)).Should().Be("Owner/Active/-");

        // With a second Owner the first can go, as long as one stays: the rule counts active Owners.
        (await GrantAsync(_a.User, _a.AccountId, _owner2, "Admin")).Should().BeNull();
        (await GrantOfAsync(_a.AccountId, _owner2)).Should().StartWith("Admin/Active");
    }

    // ---- ops.step_down_account_owner (048) ----------------------------------------------------------------------------

    private Task<string?> StepDownAsync(User caller, Guid scopeAccount, Guid account, string role) =>
        AsAppAsync(caller.Id, scopeAccount, "SELECT ops.step_down_account_owner(@a, @r, now())", "app", ("a", account), ("r", role));

    [Fact]
    public async Task StepDown_AnOwner_WithAnotherOwnerGrant_LowersOnlyTheirOwnGrant()
    {
        (await StepDownAsync(_a.User, _a.AccountId, _a.AccountId, "Admin")).Should().BeNull();

        (await GrantOfAsync(_a.AccountId, _a.User)).Should().StartWith("Admin/Active/-");
        (await GrantOfAsync(_a.AccountId, _owner2)).Should().StartWith("Owner/Active/-", "nobody else's grant is touched");
        (await GrantOfAsync(_a.AccountId, _admin)).Should().StartWith("Admin/Active/-");
    }

    [Fact]
    public async Task StepDown_TheLastActiveOwner_IsRefused()
    {
        (await StepDownAsync(_b.User, _b.AccountId, _b.AccountId, "Admin")).Should().Contain("last active Owner");
        (await GrantOfAsync(_b.AccountId, _b.User)).Should().Be("Owner/Active/-");
    }

    [Fact]
    public async Task StepDown_ANonOwner_OrAnotherAccountsScope_OrAnOwnerRole_IsRefused()
    {
        (await StepDownAsync(_admin, _a.AccountId, _a.AccountId, "Member")).Should().Contain("only an active Owner");
        (await StepDownAsync(_a.User, _a.AccountId, _b.AccountId, "Admin")).Should().Contain("denied for the current scope");
        (await StepDownAsync(_a.User, _a.AccountId, _a.AccountId, "Owner")).Should().Contain("denied for the current scope");
        (await StepDownAsync(_a.User, _a.AccountId, _a.AccountId, "Nonsense")).Should().Contain("denied for the current scope");
        (await AsAppAsync(_a.User.Id, _a.AccountId, "SELECT ops.step_down_account_owner(@a, 'Admin', now())", "system", ("a", _a.AccountId)))
            .Should().Contain("denied for the current scope");

        (await GrantOfAsync(_a.AccountId, _a.User)).Should().StartWith("Owner/Active/-");
        (await GrantOfAsync(_a.AccountId, _admin)).Should().StartWith("Admin/Active/-");
    }

    [Fact]
    public async Task SetGrant_TheOrdinaryAdministrationWrites_StillWork()
    {
        (await GrantAsync(_admin, _a.AccountId, _member, "BillingAdmin")).Should().BeNull();
        (await GrantAsync(_admin, _a.AccountId, _member, "BillingAdmin", "Suspended")).Should().BeNull();
        (await GrantOfAsync(_a.AccountId, _member)).Should().StartWith("BillingAdmin/Suspended");
        (await GrantAsync(_a.User, _a.AccountId, _member2, "Member", "Removed")).Should().BeNull();
        (await GrantOfAsync(_a.AccountId, _member2)).Should().StartWith("Member/Active/").And.NotEndWith("/-");
        (await GrantAsync(_a.User, _a.AccountId, _admin, "Admin")).Should().BeNull();
        (await GrantAsync(_member, _a.AccountId, _member2, "Member")).Should().NotBeNull("a member is not an administrator");
        (await GrantAsync(_a.User, _b.AccountId, _b.User, "Member")).Should().NotBeNull("another Account's scope is refused");
    }

    // ---- ops.join_account_by_verified_domain ---------------------------------------------------------------------------

    private Task SeedDomainAsync() => OwnerExecAsync("""
        INSERT INTO account.account_domains (id, account_id, domain, verification_status, verified_at, auto_join_enabled, created_at, version)
        VALUES (gen_random_uuid(), @a, 'corp.test', 'Verified', now(), true, now(), 1)
        """, ("a", _a.AccountId));

    private Task<long> MembershipsAsync(User user) =>
        OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE account_id = @a AND user_id = @u", ("a", _a.AccountId), ("u", user.Id));

    private async Task<int> JoinAsync(Guid? signedInAs, User joiner)
    {
        var joined = -1;
        await using var c = new NpgsqlConnection(_fixture.AppConnectionString);
        await c.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_user_id', @u, true)", c, tx))
        {
            set.Parameters.AddWithValue("u", signedInAs?.ToString() ?? "");
            await set.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand("SELECT ops.join_account_by_verified_domain(@u, now())", c, tx))
        {
            cmd.Parameters.AddWithValue("u", joiner.Id);
            joined = (int)(await cmd.ExecuteScalarAsync())!;
        }

        await tx.CommitAsync();
        return joined;
    }

    [Fact]
    public async Task Join_JoinsOnlyThePersonTheRequestIsSignedInAs()
    {
        await SeedDomainAsync();
        var joiner = await AppRoleUsers.AddAsync(_fixture, "p@corp.test", "Joiner", "not-a-real-hash");

        (await JoinAsync(_stranger.Id, joiner)).Should().Be(0, "another person's request cannot add someone");
        (await JoinAsync(null, joiner)).Should().Be(0, "a request without a signed-in person adds nobody");
        (await MembershipsAsync(joiner)).Should().Be(0);

        (await JoinAsync(joiner.Id, joiner)).Should().Be(1);
        (await MembershipsAsync(joiner)).Should().Be(1);
    }

    [Fact]
    public async Task TheSignInHook_BindsTheUserForItsOneCall_AndPutsThePreviousScopeBack()
    {
        await SeedDomainAsync();
        var first = await AppRoleUsers.AddAsync(_fixture, "one@corp.test", "One", "not-a-real-hash");
        var second = await AppRoleUsers.AddAsync(_fixture, "two@corp.test", "Two", "not-a-real-hash");

        foreach (var (joiner, before) in new[] { (first, (Guid?)null), (second, _stranger.Id) })
        {
            await using var ctx = _fixture.CreateAppContext();
            await using var tx = await ctx.Database.BeginTransactionAsync();
            await ctx.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_user_id', {before?.ToString() ?? ""}, true)");
            var store = new AccountAdminStore(ctx, null!);

            (await store.JoinByVerifiedDomainAsync(joiner.Id, Now, default)).Should().Be(1, joiner.Email.Value);

            var after = ctx.Database.SqlQuery<string>($"SELECT COALESCE(current_setting('app.current_user_id', true), '') AS \"Value\"").ToList().Single();
            after.Should().Be(before?.ToString() ?? "", "the binding lasted for the one call only");
            await tx.CommitAsync();
            (await MembershipsAsync(joiner)).Should().Be(1);
        }
    }

    // ---- account.accounts status guard (closed_at) --------------------------------------------------------------------

    private Task<string?> SetStatusAsync(User who, Guid account, string status) =>
        AsAppAsync(who.Id, account, "UPDATE account.accounts SET status = @s WHERE id = @a", "app", ("s", status), ("a", account));

    // The trigger keeps closed_at in step for the owner login too; replica mode lets a row be seeded as an older release left it.
    private Task SeedClosedAsync(string closedAt, string updatedAt) => OwnerExecAsync(
        $"SET session_replication_role = replica; UPDATE account.accounts SET status = 'Closed', closed_at = {closedAt}, updated_at = {updatedAt} WHERE id = @a", ("a", _a.AccountId));

    private Task<string> StateAsync() => OwnerScalarAsync<string>(
        "SELECT status || '/' || CASE WHEN closed_at IS NULL THEN 'null' ELSE 'stamped' END FROM account.accounts WHERE id = @a", ("a", _a.AccountId));

    [Fact]
    public async Task Closing_StampsClosedAt_OnlyForAnActiveOwnerOfThatAccount()
    {
        (await SetStatusAsync(_admin, _a.AccountId, "Closed")).Should().Contain("denied");
        (await StateAsync()).Should().Be("Active/null");

        (await SetStatusAsync(_a.User, _a.AccountId, "Closed")).Should().BeNull();
        (await StateAsync()).Should().Be("Closed/stamped");
        (await OwnerScalarAsync<bool>("SELECT closed_at BETWEEN now() - interval '1 minute' AND now() + interval '1 minute' FROM account.accounts WHERE id = @a", ("a", _a.AccountId))).Should().BeTrue();
    }

    [Fact]
    public async Task Reopening_InsideTheWindow_ClearsClosedAt()
    {
        await SeedClosedAsync("now() - interval '29 days'", "now() - interval '29 days'");

        (await SetStatusAsync(_a.User, _a.AccountId, "Active")).Should().BeNull();

        (await StateAsync()).Should().Be("Active/null");
    }

    [Fact]
    public async Task Reopening_AfterThirtyDaysFromClosing_IsRefused_EvenWhenALaterWriteRefreshedUpdatedAt()
    {
        await SeedClosedAsync("now() - interval '31 days'", "now()");

        (await SetStatusAsync(_a.User, _a.AccountId, "Active")).Should().Contain("denied");

        (await StateAsync()).Should().Be("Closed/stamped");
    }

    [Fact]
    public async Task Reopening_AnAccountWithNoClosedAt_IsRefused()
    {
        await SeedClosedAsync("NULL", "now()");

        (await SetStatusAsync(_a.User, _a.AccountId, "Active")).Should().Contain("denied");
    }

    [Fact]
    public async Task ClosedAt_CannotBeMovedOnItsOwn_ToExtendTheWindow()
    {
        await SeedClosedAsync("now() - interval '31 days'", "now()");

        var refused = await AsAppAsync(_a.User.Id, _a.AccountId, "UPDATE account.accounts SET closed_at = now() WHERE id = @a", "app", ("a", _a.AccountId));

        refused.Should().Contain("denied");
        (await OwnerScalarAsync<bool>("SELECT closed_at < now() - interval '30 days' FROM account.accounts WHERE id = @a", ("a", _a.AccountId))).Should().BeTrue();
    }

    // ---- account.workspace_routes -------------------------------------------------------------------------------------

    private async Task<Guid> SeedRouteAsync(string slug)
    {
        var id = Guid.NewGuid();
        await OwnerExecAsync(
            "INSERT INTO account.workspace_routes (id, account_id, route_slug, is_default, version, created_at, is_deleted) VALUES (@i, @a, @s, false, 1, now(), false)",
            ("i", id), ("a", _a.AccountId), ("s", slug));
        return id;
    }

    [Fact]
    public async Task Routes_ReadFollowsAccountAccess_ButEveryWriteNeedsAnAccountAdministrator()
    {
        var route = await SeedRouteAsync("seed");

        async Task<long> CountAsAsync(User who)
        {
            await using var c = new NpgsqlConnection(_fixture.AppConnectionString);
            await c.OpenAsync();
            await using var tx = await c.BeginTransactionAsync();
            await using (var set = new NpgsqlCommand("SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), set_config('app.request_scope', 'app', true)", c, tx))
            {
                set.Parameters.AddWithValue("u", who.Id.ToString());
                set.Parameters.AddWithValue("a", _a.AccountId.ToString());
                await set.ExecuteNonQueryAsync();
            }

            await using var cmd = new NpgsqlCommand("SELECT count(*) FROM account.workspace_routes", c, tx);
            return (long)(await cmd.ExecuteScalarAsync())!;
        }

        (await CountAsAsync(_member)).Should().Be(1, "a member reads the Account's routes");

        (await AsAppAsync(_member.Id, _a.AccountId,
            "INSERT INTO account.workspace_routes (id, account_id, route_slug, is_default, version, created_at, is_deleted) VALUES (gen_random_uuid(), @a, 'by-member', false, 1, now(), false)",
            "app", ("a", _a.AccountId))).Should().Contain("row-level security");
        (await AsAppAsync(_member.Id, _a.AccountId, "UPDATE account.workspace_routes SET route_slug = 'renamed' WHERE id = @i", "app", ("i", route))).Should().BeNull("an update a policy hides touches no row");
        (await AsAppAsync(_member.Id, _a.AccountId, "DELETE FROM account.workspace_routes WHERE id = @i", "app", ("i", route))).Should().BeNull();
        (await OwnerScalarAsync<string>("SELECT route_slug FROM account.workspace_routes WHERE id = @i", ("i", route))).Should().Be("seed");
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.workspace_routes WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(1);

        (await AsAppAsync(_admin.Id, _a.AccountId,
            "INSERT INTO account.workspace_routes (id, account_id, route_slug, is_default, version, created_at, is_deleted) VALUES (gen_random_uuid(), @a, 'by-admin', false, 1, now(), false)",
            "app", ("a", _a.AccountId))).Should().BeNull();
        (await AsAppAsync(_admin.Id, _a.AccountId, "UPDATE account.workspace_routes SET route_slug = 'renamed' WHERE id = @i", "app", ("i", route))).Should().BeNull();
        (await OwnerScalarAsync<string>("SELECT route_slug FROM account.workspace_routes WHERE id = @i", ("i", route))).Should().Be("renamed");
        (await AsAppAsync(_admin.Id, _a.AccountId, "DELETE FROM account.workspace_routes WHERE id = @i", "app", ("i", route))).Should().BeNull();
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.workspace_routes WHERE id = @i", ("i", route))).Should().Be(0);
    }
}
