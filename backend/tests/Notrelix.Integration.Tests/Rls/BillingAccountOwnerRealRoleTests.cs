using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Who holds billing, over HTTP on the application role: an active account Owner, and a person an account Owner delegates
/// through a custom role. A workspace Owner holds nothing for being one, so an account Admin who creates a workspace does not
/// reach the account's billing from it.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingAccountOwnerRealRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _admin = null!;

    public BillingAccountOwnerRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "account-owner-a@example.com", "OwnerA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "account-owner-b@example.com", "OwnerB", "hash");
        _admin = await AppRoleUsers.AddAsync(_fixture, "account-admin@example.com", "Admin", "hash");
        await SeedAsync((db, now) =>
        {
            AddAccountMember(db, _a, _a.User, AccountRole.Owner, now);
            AddAccountMember(db, _b, _b.User, AccountRole.Owner, now);
            AddAccountMember(db, _a, _admin, AccountRole.Admin, now);
        });
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        _ = _host.Services; // the host start seeds the plan catalog
        await SeedAsync((db, now) => db.Subscriptions.Add(Subscription.Create(
            _a.AccountId, PlanCatalogSeed.EnterpriseId, SubscriptionTier.Enterprise, now.AddDays(-1), now.AddDays(30), null, now)));
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task AnAccountAdmin_WhoCreatesAWorkspace_HoldsNoBillingThere()
    {
        var created = await SendAsync(_admin, HttpMethod.Post, $"/api/v1/accounts/{_a.AccountId}/workspaces", new { name = "Admin's own" });
        created.Status.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created], created.Text);
        var workspaceId = await ScalarAsync<Guid>("SELECT id FROM workspace.workspaces WHERE name = 'Admin''s own'");
        (await ScalarAsync<string>(
            "SELECT role FROM workspace.workspace_members WHERE workspace_id = @w AND user_id = @u",
            ("w", workspaceId), ("u", _admin.Id))).Should().Be("Owner");

        await RefusedEverywhereAsync(_admin, workspaceId);

        // The names to ask are readable; nothing of the plan comes with them.
        var whom = await SendAsync(_admin, HttpMethod.Get, $"/api/v1/workspaces/{workspaceId}/billing/managers");
        whom.Status.Should().Be(HttpStatusCode.OK, whom.Text);
        Names(whom.Body).Should().Equal("OwnerA");

        // The account Owner is no member there yet: the workspace does not exist for them.
        (await SendAsync(_a.User, HttpMethod.Get, $"/api/v1/workspaces/{workspaceId}/billing/subscription"))
            .Status.Should().Be(HttpStatusCode.NotFound);

        // As a plain member of the Admin's workspace, the account Owner holds billing there.
        await SeedAsync((db, now) => AddWorkspaceMember(db, workspaceId, _a.User, WorkspaceRole.Member, now));
        var read = await SendAsync(_a.User, HttpMethod.Get, $"/api/v1/workspaces/{workspaceId}/billing/subscription");
        read.Status.Should().Be(HttpStatusCode.OK, read.Text);
        read.Body.GetProperty("cancellation").GetProperty("canManage").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task AWorkspaceOwner_GetsBilling_OnlyWhileAnAccountOwnerDelegatesIt()
    {
        Guid roleId = default;
        await SeedAsync((db, now) =>
        {
            AddWorkspaceMember(db, _a.WorkspaceId, _admin, WorkspaceRole.Owner, now);
            var role = CustomRole.Create(_a.AccountId, "Billing", null, CustomRoleBase.Admin, ["ViewBilling", "ManageBilling"], [], _a.User.Id, now);
            db.CustomRoles.Add(role);
            roleId = role.Id;
        });
        var billing = $"/api/v1/workspaces/{_a.WorkspaceId}/billing";
        var assignment = $"/api/v1/workspaces/{_a.WorkspaceId}/members/{_admin.Id}/custom-role";

        await RefusedEverywhereAsync(_admin, _a.WorkspaceId);

        // A workspace Owner cannot take it for themselves.
        var self = await SendAsync(_admin, HttpMethod.Put, assignment, new { roleId });
        self.Status.Should().NotBe(HttpStatusCode.OK, self.Text);
        self.Text.Should().Contain("Governance_Role_BillingOwnerOnly");

        var given = await SendAsync(_a.User, HttpMethod.Put, assignment, new { roleId });
        ((int)given.Status).Should().BeInRange(200, 204, given.Text);

        foreach (var path in new[] { "/subscription", "/capabilities", "/invoices" })
            (await SendAsync(_admin, HttpMethod.Get, billing + path)).Status.Should().Be(HttpStatusCode.OK, path);
        (await SendAsync(_admin, HttpMethod.Get, $"/api/v1/workspaces/{_a.WorkspaceId}/usage-report")).Status.Should().Be(HttpStatusCode.OK);
        (await AuditSummariesAsync(_admin)).Should().Contain("paid");
        Names((await SendAsync(_a.User, HttpMethod.Get, billing + "/managers")).Body).Should().Equal("OwnerA", "Admin");

        var taken = await SendAsync(_a.User, HttpMethod.Delete, assignment);
        ((int)taken.Status).Should().BeInRange(200, 204, taken.Text);
        await RefusedEverywhereAsync(_admin, _a.WorkspaceId);
    }

    [Fact]
    public async Task AnotherAccountsOwner_GetsNothing()
    {
        foreach (var path in new[] { "/subscription", "/managers", "/capabilities" })
        {
            var read = await SendAsync(_b.User, HttpMethod.Get, $"/api/v1/workspaces/{_a.WorkspaceId}/billing{path}");
            read.Status.Should().Be(HttpStatusCode.NotFound, path);
        }
    }

    // ───────────────────────── Helpers ─────────────────────────

    private async Task RefusedEverywhereAsync(User who, Guid workspaceId)
    {
        var billing = $"/api/v1/workspaces/{workspaceId}/billing";
        var operation = Guid.NewGuid();
        (HttpMethod, string, object?)[] requests =
        [
            (HttpMethod.Get, billing + "/subscription", null),
            (HttpMethod.Get, billing + "/plan", null),
            (HttpMethod.Get, billing + "/capabilities", null),
            (HttpMethod.Get, billing + "/invoices", null),
            (HttpMethod.Get, billing + "/payment-methods", null),
            (HttpMethod.Post, billing + "/portal", new { operationId = operation }),
            (HttpMethod.Post, billing + "/checkout", new { operationId = operation, planCode = "pro" }),
            (HttpMethod.Post, billing + "/subscription/cancel", new { operationId = operation, expectedVersion = 1 }),
            (HttpMethod.Post, billing + "/trial", new { planCode = "pro" }),
            (HttpMethod.Get, $"/api/v1/workspaces/{workspaceId}/usage-report", null),
        ];
        foreach (var (method, url, body) in requests)
        {
            var answer = await SendAsync(who, method, url, body);
            answer.Status.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}: {answer.Text}");
        }

        (await AuditSummariesAsync(who)).Should().NotContain("paid");
    }

    private async Task<string> AuditSummariesAsync(User who)
    {
        if (await ScalarAsync<long>("SELECT count(*) FROM account.account_admin_changes WHERE summary = 'paid'") == 0)
        {
            await SeedAsync((db, now) => db.AccountAdminChanges.Add(AccountAdminChange.Record(
                _a.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, null, "paid", now.AddMinutes(-1))));
        }

        var page = await SendAsync(who, HttpMethod.Get, "/api/v1/accounts/audit", accountId: _a.AccountId);
        page.Status.Should().Be(HttpStatusCode.OK, page.Text);
        return string.Join(",", page.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("summary").GetString()));
    }

    private static IEnumerable<string?> Names(JsonElement managers) =>
        managers.EnumerateArray().Select(m => m.GetProperty("name").GetString()).ToArray();

    private static void AddAccountMember(ApplicationDbContext db, AppRoleTenant tenant, User user, AccountRole role, DateTimeOffset now)
    {
        db.AccountMembers.Add(AccountMember.Create(tenant.AccountId, user.Id, role, tenant.User.Id, now));
        db.AccessGrants.Add(new AccessGrant(
            accountId: tenant.AccountId, workspaceId: null, userId: user.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: [role.ToString()], permissionCodes: [], isAccountAdmin: true, isWorkspaceAdmin: false, grantedAt: now));
    }

    private void AddWorkspaceMember(ApplicationDbContext db, Guid workspaceId, User user, WorkspaceRole role, DateTimeOffset now)
    {
        db.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, workspaceId, user.Id, role, _a.User.Id, now));
        db.AccessGrants.Add(new AccessGrant(
            accountId: _a.AccountId, workspaceId: workspaceId, userId: user.Id, sourceContext: "Workspace",
            membershipStatus: "Active", roleCodes: [role.ToString()], permissionCodes: [], isAccountAdmin: false,
            isWorkspaceAdmin: role == WorkspaceRole.Owner, grantedAt: now));
    }

    private async Task SeedAsync(Action<ApplicationDbContext, DateTimeOffset> seed)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        seed(owner, DateTimeOffset.UtcNow);
        await owner.SaveChangesAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Text)> SendAsync(
        User who, HttpMethod method, string url, object? body = null, Guid? accountId = null)
    {
        using var client = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (accountId is { } account) request.Headers.Add("X-Account-Id", account.ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement, text);
    }
}
