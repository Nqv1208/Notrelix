using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Accounts.Scim;
using Notrelix.Domain.Accounts.Domains;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Accounts.Scim;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Directory provisioning (SCIM) over the production host on the application-role login: a directory token acts on its own
/// Account only, provisioning creates a Member (never Owner or Admin), adds the chosen workspaces through the seat gate,
/// deprovisioning ends access at once and keeps content, the last Owner is untouched, and losing the plan stops additions
/// but not removals. Needs Docker locally.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ScimProvisioningAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly string Password = string.Concat((char)65, (char)97, (char)49, (char)33, Guid.NewGuid().ToString("N"));

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private string _tokenA = null!;
    private string _tokenB = null!;
    private string _hash = null!;
    private WebApplicationFactory<Program>? _factory;

    public ScimProvisioningAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        using (var f = AppRoleHost.CreateFactory(_fixture, _fixture.OwnerConnectionString))
        using (var scope = f.Services.CreateScope())
            _hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(Password);

        _a = await AppRoleTenants.SeedAsync(_fixture, "a-scim@example.com", "Ascim", _hash);
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-scim@example.com", "Bscim", _hash);
        _tokenA = await SeedAccountAsync(_a, "acme.com", [_a.WorkspaceId]);
        _tokenB = await SeedAccountAsync(_b, "other.example", []);
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<string> SeedAccountAsync(AppRoleTenant tenant, string domain, Guid[] workspaces)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.AccountMembers.Add(AccountMember.Create(tenant.AccountId, tenant.User.Id, AccountRole.Owner, tenant.User.Id, Now));
        owner.AccessGrants.Add(new AccessGrant(tenant.AccountId, null, tenant.User.Id, "Account", "Active", ["Owner"], [], true, false, Now));
        owner.Subscriptions.Add(Subscription.Create(
            tenant.AccountId, PlanCatalogSeed.EnterpriseId, SubscriptionTier.Enterprise, Now.AddDays(-1), Now.AddDays(30), null, Now));
        var claim = AccountDomain.Create(tenant.AccountId, domain, tenant.User.Id, Now);
        claim.Verify(Now, tenant.User.Id);
        owner.AccountDomains.Add(claim);
        var token = ScimTokens.Create();
        var directory = ScimDirectory.Create(tenant.AccountId, "SCIM");
        directory.UpdateCredentials(ScimTokens.Hash(token));
        directory.SetWorkspaceDefaults(workspaces, "Member");
        owner.ScimDirectories.Add(directory);
        await owner.SaveChangesAsync();
        return token;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, string? token, object? body = null)
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(method, "/scim/v2" + path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/scim+json");
        var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> CreateAsync(string token, string userName, string externalId) =>
        SendAsync(HttpMethod.Post, "/Users", token, new { userName, externalId, active = true, name = new { givenName = "Ann", familyName = "Lee" } });

    private Task<(HttpStatusCode Status, JsonElement Body)> SetActiveAsync(string token, string id, bool active) =>
        SendAsync(HttpMethod.Patch, $"/Users/{id}", token,
            new { Operations = new[] { new { op = "Replace", path = "active", value = active ? "True" : "False" } } });

    private async Task<string> ScalarAsync(string sql, params (string, object)[] p)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
        return Convert.ToString(await cmd.ExecuteScalarAsync()) ?? "";
    }

    private Task<string> MemberAsync(Guid account, string email) => ScalarAsync(
        "SELECT m.role || ':' || m.status FROM account.account_members m JOIN identity.users u ON u.id = m.user_id WHERE m.account_id = @a AND u.normalized_email = @e",
        ("a", account), ("e", email));

    private Task<string> WorkspaceMemberAsync(string email) => ScalarAsync(
        "SELECT m.role || ':' || m.status FROM workspace.workspace_members m JOIN identity.users u ON u.id = m.user_id WHERE m.workspace_id = @w AND u.normalized_email = @e",
        ("w", _a.WorkspaceId), ("e", email));

    [Fact]
    public async Task Provisioning_AddsAMember_AndDeprovisioningEndsAccessAtOnce()
    {
        var created = await CreateAsync(_tokenA, "Ann@Acme.com", "ext-1");
        created.Status.Should().Be(HttpStatusCode.Created, created.Body.ToString());
        var id = created.Body.GetProperty("id").GetString()!;
        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().Be("Member:Active");
        (await WorkspaceMemberAsync("ann@acme.com")).Should().Be("Member:Active");

        // Idempotent on userName and externalId.
        var again = await CreateAsync(_tokenA, "ann@acme.com", "ext-1");
        again.Body.GetProperty("id").GetString().Should().Be(id);

        var listed = await SendAsync(HttpMethod.Get, "/Users?filter=" + Uri.EscapeDataString("externalId eq \"ext-1\""), _tokenA);
        listed.Body.GetProperty("totalResults").GetInt32().Should().Be(1);

        var userId = await ScalarAsync("SELECT id::text FROM identity.users WHERE normalized_email = 'ann@acme.com'");
        await ScalarAsync("""
            INSERT INTO identity.user_sessions (id, user_id, status, client_kind, expires_at, refresh_token_hash, created_at, version)
            VALUES (gen_random_uuid(), @u::uuid, 'Active', 'web', now() + interval '1 day', 'x', now(), 0)
            """, ("u", userId));

        var off = await SetActiveAsync(_tokenA, id, false);
        off.Status.Should().Be(HttpStatusCode.OK, off.Body.ToString());
        off.Body.GetProperty("active").GetBoolean().Should().BeFalse();
        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().Be("Member:Suspended");
        (await WorkspaceMemberAsync("ann@acme.com")).Should().Be("Member:Suspended");
        (await ScalarAsync("SELECT count(*) FROM authz.access_grants WHERE user_id = @u::uuid AND revoked_at IS NULL", ("u", userId))).Should().Be("0");
        (await ScalarAsync("SELECT status FROM identity.user_sessions WHERE user_id = @u::uuid", ("u", userId))).Should().Be("Revoked");

        var on = await SetActiveAsync(_tokenA, id, true);
        on.Status.Should().Be(HttpStatusCode.OK, on.Body.ToString());
        (await WorkspaceMemberAsync("ann@acme.com")).Should().Be("Member:Active");

        (await SendAsync(HttpMethod.Delete, $"/Users/{id}", _tokenA)).Status.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Get, $"/Users/{id}", _tokenA)).Status.Should().Be(HttpStatusCode.NotFound);
        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().Be("Member:Suspended");
    }

    [Fact]
    public async Task AToken_ActsOnItsOwnAccountAndVerifiedDomainsOnly_AndNeverOnTheLastOwner()
    {
        (await SendAsync(HttpMethod.Get, "/Users", null)).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, "/ServiceProviderConfig", ScimTokens.Create())).Status.Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, "/ServiceProviderConfig", _tokenA)).Status.Should().Be(HttpStatusCode.OK);

        var id = (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Body.GetProperty("id").GetString()!;
        (await SendAsync(HttpMethod.Get, $"/Users/{id}", _tokenB)).Status.Should().Be(HttpStatusCode.NotFound);
        (await SetActiveAsync(_tokenB, id, false)).Status.Should().Be(HttpStatusCode.NotFound);
        // acme.com is not a verified domain of the second Account.
        (await CreateAsync(_tokenB, "bo@acme.com", "ext-2")).Status.Should().Be(HttpStatusCode.BadRequest);

        // An Owner on the verified domain: linked, and the last one can never be deactivated.
        var owner = await AppRoleUsers.AddAsync(_fixture, "boss@acme.com", "Boss", _hash);
        await ScalarAsync("UPDATE account.account_members SET user_id = @u WHERE account_id = @a AND role = 'Owner'", ("u", owner.Id), ("a", _a.AccountId));
        var boss = await CreateAsync(_tokenA, "boss@acme.com", "ext-boss");
        boss.Status.Should().Be(HttpStatusCode.Created, boss.Body.ToString());
        var refused = await SetActiveAsync(_tokenA, boss.Body.GetProperty("id").GetString()!, false);
        refused.Status.Should().Be(HttpStatusCode.Forbidden);
        (await MemberAsync(_a.AccountId, "boss@acme.com")).Should().Be("Owner:Active");
        (await ScalarAsync("SELECT count(*) FROM account.scim_sync_runs WHERE account_id = @a AND status = 'Failed'", ("a", _a.AccountId)))
            .Should().Be("1");

        await ScalarAsync("UPDATE account.scim_directories SET bearer_token_hash = NULL WHERE account_id = @a", ("a", _a.AccountId));
        (await SendAsync(HttpMethod.Get, "/Users", _tokenA)).Status.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>The directory's word is about access, not about what it last sent: a person let back in by hand is ended again.</summary>
    [Fact]
    public async Task ADeactivation_EndsSomebodyAnAdministratorLetBackIn_AndARepeatEndsNothingTwice()
    {
        const string audits = "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'DirectoryMemberDeprovisioned'";
        var id = (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Body.GetProperty("id").GetString()!;
        await SetActiveAsync(_tokenA, id, false);
        (await SetActiveAsync(_tokenA, id, false)).Status.Should().Be(HttpStatusCode.OK);
        (await ScalarAsync(audits, ("a", _a.AccountId))).Should().Be("1");

        await ScalarAsync("UPDATE account.account_members m SET status = 'Active' FROM identity.users u WHERE u.id = m.user_id AND u.normalized_email = 'ann@acme.com'");
        await ScalarAsync("UPDATE workspace.workspace_members m SET status = 'Active' FROM identity.users u WHERE u.id = m.user_id AND u.normalized_email = 'ann@acme.com'");
        (await SetActiveAsync(_tokenA, id, false)).Status.Should().Be(HttpStatusCode.OK);

        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().Be("Member:Suspended");
        (await WorkspaceMemberAsync("ann@acme.com")).Should().Be("Member:Suspended");
        (await ScalarAsync(audits, ("a", _a.AccountId))).Should().Be("2");
    }

    /// <summary>A member of the Account the directory first reports as inactive loses access, not only the link.</summary>
    [Fact]
    public async Task AMemberFirstReportedInactive_LosesAccess()
    {
        var first = (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Body.GetProperty("id").GetString()!;
        await ScalarAsync("DELETE FROM account.scim_users WHERE id = @i::uuid", ("i", first));

        var created = await SendAsync(HttpMethod.Post, "/Users", _tokenA, new { userName = "ann@acme.com", externalId = "ext-1", active = false });

        created.Status.Should().Be(HttpStatusCode.Created, created.Body.ToString());
        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().Be("Member:Suspended");
        (await WorkspaceMemberAsync("ann@acme.com")).Should().Be("Member:Suspended");
    }

    /// <summary>Removed from the Account by hand, but still in a workspace: the directory's word ends that too.</summary>
    [Fact]
    public async Task ADeactivation_EndsWorkspaceAccessLeftBehindARemovedMembership()
    {
        var id = (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Body.GetProperty("id").GetString()!;
        await ScalarAsync("UPDATE account.account_members m SET status = 'Removed' FROM identity.users u WHERE u.id = m.user_id AND u.normalized_email = 'ann@acme.com'");

        (await SetActiveAsync(_tokenA, id, false)).Status.Should().Be(HttpStatusCode.OK);

        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().Be("Member:Removed");
        (await WorkspaceMemberAsync("ann@acme.com")).Should().Be("Member:Suspended");
    }

    /// <summary>Suspended by an administrator with a custom role, then let back in by the directory: the role stays gone.</summary>
    [Fact]
    public async Task AReactivation_DoesNotBringACustomRoleBack()
    {
        var id = (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Body.GetProperty("id").GetString()!;
        await SetActiveAsync(_tokenA, id, false);
        await ScalarAsync("""
            INSERT INTO governance.member_role_assignments (id, account_id, workspace_id, member_id, custom_role_id, assigned_at)
            SELECT gen_random_uuid(), m.account_id, m.workspace_id, m.user_id, gen_random_uuid(), now()
              FROM workspace.workspace_members m JOIN identity.users u ON u.id = m.user_id
             WHERE u.normalized_email = 'ann@acme.com' AND m.workspace_id = @w
            """, ("w", _a.WorkspaceId));

        (await SetActiveAsync(_tokenA, id, true)).Status.Should().Be(HttpStatusCode.OK);

        (await WorkspaceMemberAsync("ann@acme.com")).Should().Be("Member:Active");
        (await ScalarAsync("SELECT count(*) FROM governance.member_role_assignments WHERE workspace_id = @w", ("w", _a.WorkspaceId))).Should().Be("0");
    }

    /// <summary>A directory renames its own people only while they belong to no other organization.</summary>
    [Fact]
    public async Task ADirectory_CannotRenameSomebodyWhoMovedToAnotherOrganization()
    {
        const string name = "SELECT name FROM identity.users WHERE normalized_email = 'ann@acme.com'";
        var id = (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Body.GetProperty("id").GetString()!;
        Task<(HttpStatusCode Status, JsonElement Body)> RenameAsync(string to) => SendAsync(HttpMethod.Patch, $"/Users/{id}", _tokenA,
            new { Operations = new[] { new { op = "replace", path = "displayName", value = to } } });

        (await RenameAsync("Ann Park")).Status.Should().Be(HttpStatusCode.OK);
        (await ScalarAsync(name)).Should().Be("Ann Park");

        await SetActiveAsync(_tokenA, id, false);
        await ScalarAsync("""
            INSERT INTO account.account_members (id, account_id, user_id, role, status, created_at, created_by)
            SELECT gen_random_uuid(), @b, u.id, 'Member', 'Active', now(), u.id FROM identity.users u WHERE u.normalized_email = 'ann@acme.com'
            """, ("b", _b.AccountId));
        await RenameAsync("Somebody Else");
        (await ScalarAsync(name)).Should().Be("Ann Park");
    }

    /// <summary>Anybody can register a colleague's address; until it is confirmed, that sign-in must not get the Account.</summary>
    [Fact]
    public async Task SomebodyWhoRegisteredAColleaguesAddress_WithoutConfirmingIt_IsNeverTakenIn()
    {
        var squatter = await AppRoleUsers.AddAsync(_fixture, "ann@acme.com", "Squatter", _hash);
        await ScalarAsync("UPDATE identity.users SET email_confirmed = false, email_confirmed_at = NULL WHERE id = @u", ("u", squatter.Id));

        (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Status.Should().Be(HttpStatusCode.Forbidden);
        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().BeEmpty();

        await ScalarAsync("UPDATE identity.users SET email_confirmed = true WHERE id = @u", ("u", squatter.Id));
        (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Status.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ABodyOverTheLimit_IsRefused_EvenWithoutADeclaredLength()
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/scim/v2/Users")
        {
            Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { userName = new string('a', 70_000) })))),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokenA);
        request.Headers.TransferEncodingChunked = true;
        (await client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);

        var malformed = await SendAsync(HttpMethod.Patch, $"/Users/{Guid.NewGuid()}", _tokenA, new { Operations = new[] { new { op = 1 } } });
        malformed.Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ASeatRefusal_WritesNobody_AndALostPlanStillRemoves()
    {
        var id = (await CreateAsync(_tokenA, "ann@acme.com", "ext-1")).Body.GetProperty("id").GetString()!;
        // One seat in total is granted and it is taken.
        await ScalarAsync("""
            INSERT INTO billing.entitlements (id, account_id, target_scope, feature_code, limit_value, is_unlimited, status, source, created_at, version)
            VALUES (gen_random_uuid(), @a, 'Account', 'MEMBER_SEAT', 1, false, 'Active', 'Manual', now(), 0)
            """, ("a", _a.AccountId));
        var full = await CreateAsync(_tokenA, "bo@acme.com", "ext-2");
        full.Status.Should().Be(HttpStatusCode.Forbidden, full.Body.ToString());
        (await ScalarAsync("SELECT count(*) FROM identity.users WHERE normalized_email = 'bo@acme.com'")).Should().Be("0");

        await ScalarAsync("DELETE FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId));
        (await CreateAsync(_tokenA, "cy@acme.com", "ext-3")).Status.Should().Be(HttpStatusCode.Forbidden);
        var off = await SetActiveAsync(_tokenA, id, false);
        off.Status.Should().Be(HttpStatusCode.OK, off.Body.ToString());
        (await MemberAsync(_a.AccountId, "ann@acme.com")).Should().Be("Member:Suspended");
    }
}
