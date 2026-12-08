using Microsoft.Extensions.Options;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-AUT-J05: the rule change rows are readable on the application role by the workspace's Owner or Admin only. A person's
/// enable row and a platform's disable row are both read by a workspace Admin; a Member of the same workspace and an Admin
/// of another workspace read none. Proven on the real policy (audit.audit_logs) with row-level security enforced.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationRuleAuditAppRoleTests : IAsyncLifetime
{
    private const string RuleKind = "automation.rule";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Notrelix.Domain.Identity.Users.User _admin = null!;
    private Notrelix.Domain.Identity.Users.User _member = null!;
    private Notrelix.Domain.Identity.Users.User _adminOfB = null!;
    private Guid _personRowId;
    private Guid _systemRowId;

    public AutomationRuleAuditAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "rule-audit-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "rule-audit-b@example.com", "Bbb", "hash");
        _admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _adminOfB = await AppRoleMembers.AddAsync(_fixture, _b, "AdmB", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");

        // The helper seeds every non-owner grant with the workspace-admin flag off; an Admin's grant carries it in production.
        await MarkWorkspaceAdminAsync(_a, _admin);
        await MarkWorkspaceAdminAsync(_b, _adminOfB);

        var ruleId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var person = new AuditLog(
            _a.WorkspaceId, _a.User.Id, "User", "AutomationRuleEnabled", RuleKind, ruleId,
            null, null, "Info", "Succeeded", null, null, null, null, null, null, null, null, now);
        var system = new AuditLog(
            _a.WorkspaceId, null, "System", "AutomationRuleDisabled", RuleKind, ruleId,
            null, null, "Info", "Succeeded", null, null, null, null, null, null, null, null, now.AddSeconds(1));
        _personRowId = person.Id;
        _systemRowId = system.Id;

        var platform = new FakeCurrentTenantContext();
        platform.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(platform);
        ctx.EnterpriseAuditLogs.AddRange(person, system);
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task MarkWorkspaceAdminAsync(AppRoleTenant tenant, Notrelix.Domain.Identity.Users.User user)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var update = new Npgsql.NpgsqlCommand(
            "UPDATE authz.access_grants SET is_workspace_admin = true WHERE workspace_id = @w AND user_id = @u", connection);
        update.Parameters.AddWithValue("w", tenant.WorkspaceId);
        update.Parameters.AddWithValue("u", user.Id);
        await update.ExecuteNonQueryAsync();
    }

    private async Task<List<Guid>> ReadRuleRowIdsAsync(Guid accountId, Guid workspaceId, Guid userId)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, userId);

        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);

        return await db.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId && a.ResourceKind == RuleKind)
            .Select(a => a.Id)
            .ToListAsync();
    }

    [Fact]
    public async Task WorkspaceAdmin_ReadsThePersonAndTheSystemRuleRows()
    {
        var ids = await ReadRuleRowIdsAsync(_a.AccountId, _a.WorkspaceId, _admin.Id);

        ids.Should().Contain(_personRowId).And.Contain(_systemRowId);
    }

    [Fact]
    public async Task WorkspaceOwner_ReadsTheRuleRows()
    {
        var ids = await ReadRuleRowIdsAsync(_a.AccountId, _a.WorkspaceId, _a.User.Id);

        ids.Should().Contain(_personRowId).And.Contain(_systemRowId);
    }

    [Fact]
    public async Task PlainMemberOfTheSameWorkspace_ReadsNone()
    {
        var ids = await ReadRuleRowIdsAsync(_a.AccountId, _a.WorkspaceId, _member.Id);

        ids.Should().BeEmpty();
    }

    [Fact]
    public async Task AdminOfAnotherWorkspace_ReadsNone()
    {
        var ids = await ReadRuleRowIdsAsync(_b.AccountId, _b.WorkspaceId, _adminOfB.Id);

        ids.Should().BeEmpty();
    }
}
