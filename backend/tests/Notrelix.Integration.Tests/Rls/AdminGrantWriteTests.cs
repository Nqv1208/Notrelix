using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Admin-driven grant writes under the application role. The application role has no write policy on
/// <c>authz.access_grants</c>; adding, removing, suspending, re-activating and re-roling a member, creating a
/// workspace and transferring ownership write the grant through the owner-defined bounded functions, which
/// land only inside the account and workspace the request is scoped to. Application authorization stays the
/// authority; the function is the bound underneath it.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AdminGrantWriteTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _bob = null!;

    public AdminGrantWriteTests(AppRoleTestContainer fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-grant@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-grant@example.com", "Bbb", "hash");
        _bob = await AppRoleUsers.AddAsync(_fixture, "bob-grant@example.com", "Bob", "hash");

        // Tenant A's owner is also the account's owner (an account-level grant and member row), which the
        // workspace creation authorizes against.
        var now = DateTimeOffset.UtcNow;
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AccountMembers.Add(AccountMember.Create(_a.AccountId, _a.User.Id, AccountRole.Owner, _a.User.Id, now));
        // Bob belongs to the account (adding a member directly needs that) but to no workspace yet.
        ctx.AccountMembers.Add(AccountMember.Create(_a.AccountId, _bob.Id, AccountRole.Member, _a.User.Id, now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: _a.AccountId, workspaceId: null, userId: _a.User.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: ["Owner"], permissionCodes: [], isAccountAdmin: true,
            isWorkspaceAdmin: false, grantedAt: now));
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static string Jwt(WebApplicationFactory<Program> factory, User user, Guid? sessionId = null)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(user, sessionId);
    }

    private HttpClient ClientFor(WebApplicationFactory<Program> factory, User user, Guid? sessionId = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", Jwt(factory, user, sessionId));
        return client;
    }

    /// <summary>A real fresh step-up proof in the host's own proof store, bound to the person, the session and the purpose.</summary>
    private static async Task<string> ProofAsync(
        WebApplicationFactory<Program> factory, User user, Guid sessionId, StepUpPurpose purpose, string? target = null)
    {
        using var scope = factory.Services.CreateScope();
        var granted = await scope.ServiceProvider.GetRequiredService<ISecurityStepUpService>()
            .GrantOAuthProofAsync(user.Id, sessionId, purpose, target, CancellationToken.None);
        granted.Succeeded.Should().BeTrue();
        return granted.Data!.ProofToken;
    }

    private async Task<string> OwnerScalarAsync(string sql, params (string, object)[] p)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        return await ScalarAsync(c, null, sql, p);
    }

    private static async Task<string> ScalarAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, params (string, object)[] p)
    {
        await using var command = new NpgsqlCommand(sql, c, tx);
        foreach (var (name, value) in p)
            command.Parameters.AddWithValue(name, value);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? "";
    }

    /// <summary>The member version an editor read before it writes.</summary>
    private Task<string> MemberVersionAsync(Guid workspaceId, Guid userId) =>
        OwnerScalarAsync(
            "SELECT version FROM workspace.workspace_members WHERE workspace_id = @w AND user_id = @u",
            ("w", workspaceId), ("u", userId));

    private async Task<HttpResponseMessage> MemberActionAsync(HttpClient owner, Guid userId, string action) =>
        await owner.PostAsJsonAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/members/{userId}/{action}",
            new { expectedVersion = long.Parse(await MemberVersionAsync(_a.WorkspaceId, userId)) });

    private async Task<HttpResponseMessage> RemoveMemberAsync(HttpClient owner, Guid userId) =>
        await owner.DeleteAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/members/{userId}?expectedVersion={await MemberVersionAsync(_a.WorkspaceId, userId)}");

    private Task<string> GrantOfAsync(Guid workspaceId, Guid userId, string column) =>
        OwnerScalarAsync(
            $"SELECT {column} FROM authz.access_grants WHERE workspace_id = @w AND user_id = @u",
            ("w", workspaceId), ("u", userId));

    private async Task<HttpStatusCode> WorkspaceReadAsync(WebApplicationFactory<Program> factory, User user, Guid workspaceId)
    {
        using var client = ClientFor(factory, user);
        return (await client.GetAsync($"/api/v1/workspaces/{workspaceId}")).StatusCode;
    }

    // ------------------------------------------------------------------------------------------------
    // The use cases, over the real host as the application role
    // ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheMemberLifecycle_UnderTheAppRole_WritesAndEndsTheGrantsThroughTheBoundedFunctions()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(factory, _a.User);

        (await WorkspaceReadAsync(factory, _bob, _a.WorkspaceId)).Should().NotBe(HttpStatusCode.OK, "a stranger has no access yet");

        // Add
        var add = await owner.PostAsJsonAsync($"/api/v1/workspaces/{_a.WorkspaceId}/members/add",
            new { userId = _bob.Id, role = "Member" });
        add.IsSuccessStatusCode.Should().BeTrue(await add.Content.ReadAsStringAsync());
        (await GrantOfAsync(_a.WorkspaceId, _bob.Id, "role_codes[1] || ':' || is_workspace_admin || ':' || (revoked_at IS NULL)"))
            .Should().Be("Member:false:true");
        (await WorkspaceReadAsync(factory, _bob, _a.WorkspaceId)).Should().Be(HttpStatusCode.OK, "the new grant admits the member");

        // Change role
        var role = await owner.PatchAsJsonAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/members/{_bob.Id}",
            new { role = "Admin", expectedVersion = long.Parse(await MemberVersionAsync(_a.WorkspaceId, _bob.Id)) });
        role.IsSuccessStatusCode.Should().BeTrue(await role.Content.ReadAsStringAsync());
        (await GrantOfAsync(_a.WorkspaceId, _bob.Id, "role_codes[1] || ':' || is_workspace_admin")).Should().Be("Admin:true");

        // Suspend
        var suspend = await owner.PostAsJsonAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/members/{_bob.Id}/suspend",
            new { expectedVersion = long.Parse(await MemberVersionAsync(_a.WorkspaceId, _bob.Id)) });
        suspend.IsSuccessStatusCode.Should().BeTrue(await suspend.Content.ReadAsStringAsync());
        (await GrantOfAsync(_a.WorkspaceId, _bob.Id, "revoked_at IS NOT NULL")).Should().Be("True");
        (await WorkspaceReadAsync(factory, _bob, _a.WorkspaceId)).Should().NotBe(HttpStatusCode.OK, "a suspended member is out");

        // Activate
        var activate = await owner.PostAsJsonAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/members/{_bob.Id}/activate",
            new { expectedVersion = long.Parse(await MemberVersionAsync(_a.WorkspaceId, _bob.Id)) });
        activate.IsSuccessStatusCode.Should().BeTrue(await activate.Content.ReadAsStringAsync());
        (await GrantOfAsync(_a.WorkspaceId, _bob.Id, "revoked_at IS NULL")).Should().Be("True");

        // Remove
        var remove = await owner.DeleteAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/members/{_bob.Id}?expectedVersion={await MemberVersionAsync(_a.WorkspaceId, _bob.Id)}");
        remove.IsSuccessStatusCode.Should().BeTrue(await remove.Content.ReadAsStringAsync());
        (await GrantOfAsync(_a.WorkspaceId, _bob.Id, "revoked_at IS NOT NULL")).Should().Be("True");
        (await WorkspaceReadAsync(factory, _bob, _a.WorkspaceId)).Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ALeavingMember_RevokesTheirOwnGrant()
    {
        var bob = await AppRoleMembers.AddAsync(_fixture, _a, "Leaver", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        (await WorkspaceReadAsync(factory, bob, _a.WorkspaceId)).Should().Be(HttpStatusCode.OK);

        using var client = ClientFor(factory, bob);
        var leave = await client.DeleteAsync($"/api/v1/account/workspaces/{_a.WorkspaceId}");
        leave.IsSuccessStatusCode.Should().BeTrue(await leave.Content.ReadAsStringAsync());
        (await GrantOfAsync(_a.WorkspaceId, bob.Id, "revoked_at IS NOT NULL")).Should().Be("True");
        (await WorkspaceReadAsync(factory, bob, _a.WorkspaceId)).Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreatingAWorkspace_UnderTheAppRole_WritesTheCreatorsOwnerGrant()
    {
        // The tenant already holds one workspace, which is the whole Free allowance: put the account on Pro.
        var seed = new Notrelix.Testing.Application.Fakes.FakeCurrentTenantContext();
        seed.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(seed))
        {
            var now = DateTimeOffset.UtcNow;
            owner.Subscriptions.Add(Notrelix.Infrastructure.Billing.PlanCatalogSeed.CreateProSubscription(_a.AccountId, now.AddDays(-1), now.AddDays(30)));
            await owner.SaveChangesAsync();
        }

        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(factory, _a.User);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/accounts/{_a.AccountId}/workspaces")
        {
            Content = JsonContent.Create(new { name = "Second Space", description = "d", isPersonal = false }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var response = await client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = await response.Content.ReadFromJsonAsync<Guid>();

        (await GrantOfAsync(created, _a.User.Id, "role_codes[1] || ':' || is_workspace_admin || ':' || (revoked_at IS NULL)"))
            .Should().Be("Owner:true:true");
        (await WorkspaceReadAsync(factory, _a.User, created)).Should().Be(HttpStatusCode.OK, "the creator can use the workspace right away");
    }

    [Fact]
    public async Task TransferringOwnership_UnderTheAppRole_MovesTheOwnerGrant()
    {
        var bob = await AppRoleMembers.AddAsync(_fixture, _a, "Heir", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        var sessionId = Guid.CreateVersion7();
        using var client = ClientFor(factory, _a.User, sessionId);
        var version = await OwnerScalarAsync("SELECT version FROM workspace.workspaces WHERE id = @w", ("w", _a.WorkspaceId));
        var proof = await ProofAsync(factory, _a.User, sessionId, StepUpPurpose.TransferWorkspaceOwnership, StepUpTarget.OwnershipTransfer(_a.WorkspaceId, bob.Id));

        var response = await client.PostAsJsonAsync($"/api/v1/workspaces/{_a.WorkspaceId}/transfer-ownership",
            new { newOwnerId = bob.Id, expectedVersion = long.Parse(version), stepUpToken = proof });
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());

        (await GrantOfAsync(_a.WorkspaceId, bob.Id, "role_codes[1]")).Should().Be("Owner");
        (await GrantOfAsync(_a.WorkspaceId, _a.User.Id, "role_codes[1]")).Should().Be("Admin");
    }

    [Fact]
    public async Task TransferringOwnership_WithoutAFreshProof_UnderTheAppRole_IsRefused_AndTheOwnerGrantStays()
    {
        var bob = await AppRoleMembers.AddAsync(_fixture, _a, "Heir", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        var sessionId = Guid.CreateVersion7();
        using var client = ClientFor(factory, _a.User, sessionId);
        var version = long.Parse(await OwnerScalarAsync("SELECT version FROM workspace.workspaces WHERE id = @w", ("w", _a.WorkspaceId)));
        var otherPurpose = await ProofAsync(factory, _a.User, sessionId, StepUpPurpose.RevokeOtherSessions);

        var none = await client.PostAsJsonAsync($"/api/v1/workspaces/{_a.WorkspaceId}/transfer-ownership",
            new { newOwnerId = bob.Id, expectedVersion = version });
        var wrongPurpose = await client.PostAsJsonAsync($"/api/v1/workspaces/{_a.WorkspaceId}/transfer-ownership",
            new { newOwnerId = bob.Id, expectedVersion = version, stepUpToken = otherPurpose });

        none.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await none.Content.ReadAsStringAsync()).Should().Contain("identity.security.step-up-required");
        wrongPurpose.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await wrongPurpose.Content.ReadAsStringAsync()).Should().Contain("identity.security.step-up-invalid");
        (await GrantOfAsync(_a.WorkspaceId, _a.User.Id, "role_codes[1]")).Should().Be("Owner");
        (await GrantOfAsync(_a.WorkspaceId, bob.Id, "role_codes[1]")).Should().Be("Admin");
    }

    [Fact]
    public async Task AnotherTenantsOwner_CannotChangeThisTenantsMembers()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(factory, _b.User);

        var add = await client.PostAsJsonAsync($"/api/v1/workspaces/{_a.WorkspaceId}/members/add",
            new { userId = _bob.Id, role = "Member" });
        add.IsSuccessStatusCode.Should().BeFalse();
        (await OwnerScalarAsync("SELECT count(*) FROM authz.access_grants WHERE user_id = @u", ("u", _bob.Id))).Should().Be("0");
    }

    // ------------------------------------------------------------------------------------------------
    // Derived access ends with the membership, in the same write
    // ------------------------------------------------------------------------------------------------

    private async Task AddAccountGrantAsync(User user, bool admin)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: _a.AccountId, workspaceId: null, userId: user.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: [admin ? "Admin" : "Member"], permissionCodes: [], isAccountAdmin: admin,
            isWorkspaceAdmin: false, grantedAt: DateTimeOffset.UtcNow));
        await ctx.SaveChangesAsync();
    }

    private async Task<Guid> AddSecondWorkspaceAsync(User member)
    {
        var now = DateTimeOffset.UtcNow;
        var workspace = Notrelix.Domain.Workspaces.Workspaces.Workspace.Create(
            _a.AccountId, _a.User.Id, "Second", $"ws2-{Guid.NewGuid():N}"[..16], now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Workspaces.Add(workspace);
        ctx.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, workspace.Id, member.Id, WorkspaceRole.Member, _a.User.Id, now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: _a.AccountId, workspaceId: workspace.Id, userId: member.Id, sourceContext: "Workspace",
            membershipStatus: "Active", roleCodes: ["Member"], permissionCodes: [], isAccountAdmin: false,
            isWorkspaceAdmin: false, grantedAt: now));
        await ctx.SaveChangesAsync();
        return workspace.Id;
    }

    private Task<string> AccountGrantStateAsync(Guid userId) =>
        OwnerScalarAsync(
            "SELECT CASE WHEN revoked_at IS NULL THEN 'active' ELSE 'revoked' END FROM authz.access_grants " +
            "WHERE account_id = @a AND workspace_id IS NULL AND user_id = @u",
            ("a", _a.AccountId), ("u", userId));

    [Fact]
    public async Task ALeavingMember_LosesTheAccountGrant_OnlyWhenTheLastWorkspaceIsLeft()
    {
        var bob = await AppRoleMembers.AddAsync(_fixture, _a, "TwoSpaces", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        await AddAccountGrantAsync(bob, admin: false);
        var second = await AddSecondWorkspaceAsync(bob);
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(factory, bob);

        (await client.DeleteAsync($"/api/v1/account/workspaces/{_a.WorkspaceId}")).IsSuccessStatusCode.Should().BeTrue();
        (await AccountGrantStateAsync(bob.Id)).Should().Be("active", "another workspace of the account is still held");

        var leaveLast = await client.DeleteAsync($"/api/v1/account/workspaces/{second}");
        leaveLast.IsSuccessStatusCode.Should().BeTrue(await leaveLast.Content.ReadAsStringAsync());
        (await AccountGrantStateAsync(bob.Id)).Should().Be("revoked", "no workspace of the account is held any more");
    }

    [Fact]
    public async Task ARemovedMember_LosesTheAccountGrant_ButAnAccountAdministratorKeepsIt()
    {
        var plain = await AppRoleMembers.AddAsync(_fixture, _a, "PlainOne", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var admin = await AppRoleMembers.AddAsync(_fixture, _a, "AdminOne", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        await AddAccountGrantAsync(plain, admin: false);
        await AddAccountGrantAsync(admin, admin: true);
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(factory, _a.User);

        (await RemoveMemberAsync(owner, plain.Id)).IsSuccessStatusCode.Should().BeTrue();
        (await RemoveMemberAsync(owner, admin.Id)).IsSuccessStatusCode.Should().BeTrue();

        (await AccountGrantStateAsync(plain.Id)).Should().Be("revoked");
        (await AccountGrantStateAsync(admin.Id)).Should().Be("active", "an account administrator's grant is an Account role");
    }

    private Task<string> AssignmentCountAsync(Guid userId) =>
        OwnerScalarAsync(
            "SELECT count(*) FROM governance.member_role_assignments WHERE member_id = @u AND workspace_id = @w",
            ("u", userId), ("w", _a.WorkspaceId));

    private Task AssignAsync(Guid userId) =>
        OwnerScalarAsync(
            "INSERT INTO governance.member_role_assignments (id, account_id, workspace_id, member_id, custom_role_id, assigned_at) " +
            "SELECT gen_random_uuid(), account_id, workspace_id, user_id, gen_random_uuid(), now() FROM workspace.workspace_members " +
            "WHERE user_id = @u AND workspace_id = @w RETURNING 1", ("u", userId), ("w", _a.WorkspaceId));

    [Fact]
    public async Task CustomRoleAssignments_AreClearedWhenAMemberIsRemoved_OrReactivated()
    {
        var bob = await AppRoleMembers.AddAsync(_fixture, _a, "Configured", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(factory, _a.User);
        var path = $"/api/v1/workspaces/{_a.WorkspaceId}/members";

        await AssignAsync(bob.Id);
        (await MemberActionAsync(owner, bob.Id, "suspend")).IsSuccessStatusCode.Should().BeTrue();
        (await AssignmentCountAsync(bob.Id)).Should().Be("1", "a suspension is reversible and keeps the configuration until reactivation");
        (await MemberActionAsync(owner, bob.Id, "activate")).IsSuccessStatusCode.Should().BeTrue();
        (await AssignmentCountAsync(bob.Id)).Should().Be("0", "a reactivated member returns to the built-in role");

        await AssignAsync(bob.Id);
        (await MemberActionAsync(owner, bob.Id, "suspend")).IsSuccessStatusCode.Should().BeTrue();
        // Adding back is for a person already in the Account.
        await OwnerScalarAsync(
            "INSERT INTO account.account_members (id, account_id, user_id, role, status, created_at) " +
            "VALUES (gen_random_uuid(), @a, @u, 'Member', 'Active', now()) RETURNING 1",
            ("a", _a.AccountId), ("u", bob.Id));
        var readd = await owner.PostAsJsonAsync($"{path}/add", new { userId = bob.Id, role = "Member" });
        readd.IsSuccessStatusCode.Should().BeTrue(await readd.Content.ReadAsStringAsync());
        (await AssignmentCountAsync(bob.Id)).Should().Be("0", "a suspended member added back is configured again");

        await AssignAsync(bob.Id);
        (await RemoveMemberAsync(owner, bob.Id)).IsSuccessStatusCode.Should().BeTrue();
        (await AssignmentCountAsync(bob.Id)).Should().Be("0", "a removed member keeps no custom role");

    }

    [Fact]
    public async Task ALeavingMember_LosesCustomRoleAssignments()
    {
        var bob = await AppRoleMembers.AddAsync(_fixture, _a, "LeaverRole", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        await AssignAsync(bob.Id);
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(factory, bob);

        (await client.DeleteAsync($"/api/v1/account/workspaces/{_a.WorkspaceId}")).IsSuccessStatusCode.Should().BeTrue();
        (await AssignmentCountAsync(bob.Id)).Should().Be("0");
    }

    // ------------------------------------------------------------------------------------------------
    // The bound, proven directly on the function under the application role
    // ------------------------------------------------------------------------------------------------

    private const string Upsert = "SELECT ops.upsert_access_grant(@a, @w, @u, @r, now())";
    private const string Revoke = "SELECT ops.revoke_access_grant(@a, @w, @u, now())";

    private async Task<(NpgsqlConnection, NpgsqlTransaction)> BeginAsync(
        Guid? user, Guid? account, Guid? workspace, string scope = "app")
    {
        var c = new NpgsqlConnection(_fixture.AppConnectionString);
        await c.OpenAsync();
        var tx = await c.BeginTransactionAsync();
        await ScalarAsync(c, tx,
            "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), " +
            "set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', @s, true)",
            ("u", user?.ToString() ?? ""), ("a", account?.ToString() ?? ""), ("w", workspace?.ToString() ?? ""), ("s", scope));
        return (c, tx);
    }

    private static async Task ExpectDeniedAsync(NpgsqlConnection c, NpgsqlTransaction tx, string sql, params (string, object)[] p)
    {
        await using var savepoint = new NpgsqlCommand("SAVEPOINT s", c, tx);
        await savepoint.ExecuteNonQueryAsync();
        var act = () => ScalarAsync(c, tx, sql, p);
        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().BeOneOf("42501", "22023");
        await using var rollback = new NpgsqlCommand("ROLLBACK TO SAVEPOINT s", c, tx);
        await rollback.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task WithoutAScope_NoGrantCanBeWrittenOrRevoked()
    {
        var (c, tx) = await BeginAsync(null, null, null);
        await using (c)
        await using (tx)
        {
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _bob.Id), ("r", "Member"));
            await ExpectDeniedAsync(c, tx, Revoke, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _a.User.Id));
        }
    }

    [Fact]
    public async Task AGrantLandsOnlyInsideTheScopesOwnAccountAndWorkspace()
    {
        var (c, tx) = await BeginAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId);
        await using (c)
        await using (tx)
        {
            await ScalarAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _bob.Id), ("r", "Member"));
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _b.AccountId), ("w", _b.WorkspaceId), ("u", _bob.Id), ("r", "Member"));
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _b.WorkspaceId), ("u", _bob.Id), ("r", "Member"));
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _b.AccountId), ("w", _a.WorkspaceId), ("u", _bob.Id), ("r", "Member"));
            await ExpectDeniedAsync(c, tx, Revoke, ("a", _b.AccountId), ("w", _b.WorkspaceId), ("u", _b.User.Id));
        }
    }

    [Fact]
    public async Task OwnerIsGrantedOnlyByTheCurrentOwner_AndAnAdminCannotSelfPromote()
    {
        var admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");

        var (c, tx) = await BeginAsync(admin.Id, _a.AccountId, _a.WorkspaceId);
        await using (c)
        await using (tx)
        {
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", admin.Id), ("r", "Owner"));
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _bob.Id), ("r", "Owner"));
            await ScalarAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _bob.Id), ("r", "Guest"));
        }

        (c, tx) = await BeginAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId);
        await using (c)
        await using (tx)
        {
            await ScalarAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", admin.Id), ("r", "Owner"));
        }
    }

    [Fact]
    public async Task ANewWorkspaceOwnerGrant_IsForTheCallerOnly_OfANewWorkspace_InTheirOwnAccount()
    {
        var fresh = Guid.NewGuid();
        var (c, tx) = await BeginAsync(_a.User.Id, _a.AccountId, null);
        await using (c)
        await using (tx)
        {
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", fresh), ("u", _bob.Id), ("r", "Owner"));
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _a.User.Id), ("r", "Owner"));
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _b.AccountId), ("w", fresh), ("u", _a.User.Id), ("r", "Owner"));
            await ScalarAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", fresh), ("u", _a.User.Id), ("r", "Owner"));
        }

        // A caller with no access to the account cannot create into it.
        (c, tx) = await BeginAsync(_bob.Id, _a.AccountId, null);
        await using (c)
        await using (tx)
        {
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", Guid.NewGuid()), ("u", _bob.Id), ("r", "Owner"));
        }
    }

    [Fact]
    public async Task TheAccountLevelGrant_IsMemberOnly_AndNeverReplacesAnAdministratorsGrant()
    {
        var (c, tx) = await BeginAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId);
        await using (c)
        await using (tx)
        {
            await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", DBNull.Value), ("u", _bob.Id), ("r", "Admin"));
            await ScalarAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", DBNull.Value), ("u", _bob.Id), ("r", "Member"));
            await ScalarAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", DBNull.Value), ("u", _a.User.Id), ("r", "Member"));
            await tx.CommitAsync();
        }

        (await OwnerScalarAsync(
            "SELECT is_account_admin::text || ':' || role_codes[1] FROM authz.access_grants WHERE workspace_id IS NULL AND user_id = @u",
            ("u", _a.User.Id))).Should().Be("true:Owner", "the Member write did not downgrade the account owner");
        (await OwnerScalarAsync(
            "SELECT role_codes[1] FROM authz.access_grants WHERE workspace_id IS NULL AND user_id = @u", ("u", _bob.Id)))
            .Should().Be("Member");
    }

    [Fact]
    public async Task OtherScopes_CannotUseTheTenantPaths()
    {
        foreach (var scope in new[] { "user", "token", "credential" })
        {
            var (c, tx) = await BeginAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId, scope);
            await using (c)
            await using (tx)
            {
                await ExpectDeniedAsync(c, tx, Upsert, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _bob.Id), ("r", "Member"));
                await ExpectDeniedAsync(c, tx, Revoke, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _a.User.Id));
            }
        }
    }

    [Fact]
    public async Task TheApplicationRole_StillHasNoBroadWritePolicyOnGrants()
    {
        var (c, tx) = await BeginAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId);
        await using (c)
        await using (tx)
        {
            await ExpectDeniedAsync(c, tx,
                "INSERT INTO authz.access_grants (id, account_id, workspace_id, user_id, source_context, membership_status, role_codes, permission_codes, is_account_admin, is_workspace_admin, granted_at, updated_at) " +
                "VALUES (gen_random_uuid(), @a, @w, @u, 'Workspace', 'Active', ARRAY['Owner'], ARRAY[]::text[], false, true, now(), now())",
                ("a", _a.AccountId), ("w", _a.WorkspaceId), ("u", _bob.Id));

            // The one update the role holds is ending its OWN active grant; rewriting it is refused.
            await ExpectDeniedAsync(c, tx,
                "UPDATE authz.access_grants SET role_codes = ARRAY['Owner'], is_workspace_admin = true WHERE workspace_id = @w",
                ("w", _a.WorkspaceId));

            await using (var delete = new NpgsqlCommand("DELETE FROM authz.access_grants WHERE workspace_id = @w", c, tx))
            {
                delete.Parameters.AddWithValue("w", _a.WorkspaceId);
                (await delete.ExecuteNonQueryAsync()).Should().Be(0);
            }
        }
    }
}
