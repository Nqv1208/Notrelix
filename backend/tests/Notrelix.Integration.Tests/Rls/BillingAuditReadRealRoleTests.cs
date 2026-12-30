using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The account audit over HTTP on the application role: an account Admin manages the account but does not see billing, so the
/// billing entries are left out of their page and its "more" flag. Who holds ViewBilling in a workspace of the account sees them.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingAuditReadRealRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;

    public BillingAuditReadRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-audit@example.com", "BillingAudit", "hash");
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task BillingEntries_AreShownOnlyToWhoHoldsViewBilling()
    {
        var admin = await AppRoleUsers.AddAsync(_fixture, "audit-admin@example.com", "Admin", "hash");
        var now = DateTimeOffset.UtcNow;
        await SeedAsync(db =>
        {
            AddAccountMember(db, _a.User, AccountRole.Owner, now);
            AddAccountMember(db, admin, AccountRole.Admin, now);
            db.AccountAdminChanges.Add(AccountAdminChange.Record(_a.AccountId, AccountAdminChangeKinds.BillingSubscriptionChanged, null, "older billing", now.AddMinutes(-3)));
            db.AccountAdminChanges.Add(AccountAdminChange.Record(_a.AccountId, AccountAdminChangeKinds.AccountRenamed, _a.User.Id, "renamed", now.AddMinutes(-2)));
            db.AccountAdminChanges.Add(AccountAdminChange.Record(_a.AccountId, AccountAdminChangeKinds.BillingPaymentMethodChanged, _a.User.Id, "newest billing", now.AddMinutes(-1)));
        });

        (await ReadAsync(_a.User, "?limit=1")).Should().Be(("newest billing", true), "a workspace Owner holds ViewBilling");
        (await ReadAsync(admin, "?limit=1")).Should().Be(("renamed", false), "nothing shows that billing rows were left out");
        (await ReadAsync(admin, $"?kind={AccountAdminChangeKinds.BillingSubscriptionChanged}")).Should().Be(("", false));

        await SeedAsync(db =>
        {
            var role = CustomRole.Create(_a.AccountId, "Reads billing", null, CustomRoleBase.Member, ["ViewBilling"], [], _a.User.Id, now);
            db.CustomRoles.Add(role);
            db.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, _a.WorkspaceId, admin.Id, WorkspaceRole.Member, _a.User.Id, now));
            db.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, admin.Id, role.Id, now));
            // The grant Workspaces projects when a person joins: the row-level policy reads it.
            db.AccessGrants.Add(new AccessGrant(
                accountId: _a.AccountId, workspaceId: _a.WorkspaceId, userId: admin.Id, sourceContext: "Workspace",
                membershipStatus: "Active", roleCodes: ["Member"], permissionCodes: [], isAccountAdmin: false, isWorkspaceAdmin: false, grantedAt: now));
        });

        (await ReadAsync(admin, "?limit=1")).Should().Be(("newest billing", true), "the custom role adds ViewBilling");
    }

    private void AddAccountMember(Notrelix.Infrastructure.Data.ApplicationDbContext db, User user, AccountRole role, DateTimeOffset now)
    {
        db.AccountMembers.Add(AccountMember.Create(_a.AccountId, user.Id, role, _a.User.Id, now));
        db.AccessGrants.Add(new AccessGrant(
            accountId: _a.AccountId, workspaceId: null, userId: user.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: [role.ToString()], permissionCodes: [], isAccountAdmin: true, isWorkspaceAdmin: false, grantedAt: now));
    }

    private async Task SeedAsync(Action<Notrelix.Infrastructure.Data.ApplicationDbContext> seed)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        seed(owner);
        await owner.SaveChangesAsync();
    }

    /// <summary>The summaries of the page, comma separated, and whether more is said to follow.</summary>
    private async Task<(string Summaries, bool HasMore)> ReadAsync(User who, string query)
    {
        using var client = _host.CreateClient();
        using var scope = _host.Services.CreateScope();
        client.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        client.DefaultRequestHeaders.Add("X-Account-Id", _a.AccountId.ToString("D"));
        using var response = await client.GetAsync($"/api/v1/accounts/audit{query}");
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        var page = JsonDocument.Parse(text).RootElement;
        return (string.Join(",", page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("summary").GetString())),
            page.GetProperty("hasMore").GetBoolean());
    }
}
