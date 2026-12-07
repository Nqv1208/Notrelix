using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The workspace audit rows are readable on the application role by the workspace's Owner or Admin only: an Owner of another
/// workspace and a plain Member of the same workspace read none of them, and the Owner reads the row. Proven on the real
/// policy (audit.audit_logs) with row-level security enforced.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AuditLogWorkspaceReadAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Notrelix.Domain.Identity.Users.User _member = null!;
    private Guid _rowId;

    public AuditLogWorkspaceReadAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "audit-read-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "audit-read-b@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        var row = new AuditLog(
            _a.WorkspaceId, _a.User.Id, "User", "IntegrationConnected", "integrations.connection", Guid.CreateVersion7(),
            null, null, "Info", "Succeeded", null, null, null, null, null, null, null, null, DateTimeOffset.UtcNow);
        _rowId = row.Id;

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.EnterpriseAuditLogs.Add(row);
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<List<Guid>> ReadRowIdsAsync(Guid accountId, Guid workspaceId, Guid userId)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, userId);

        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);

        return await db.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId && a.ResourceKind == "integrations.connection")
            .Select(a => a.Id)
            .ToListAsync();
    }

    [Fact]
    public async Task WorkspaceOwner_ReadsTheRow()
    {
        var ids = await ReadRowIdsAsync(_a.AccountId, _a.WorkspaceId, _a.User.Id);

        ids.Should().ContainSingle(id => id == _rowId);
    }

    [Fact]
    public async Task OwnerOfAnotherWorkspace_ReadsNone()
    {
        var ids = await ReadRowIdsAsync(_b.AccountId, _b.WorkspaceId, _b.User.Id);

        ids.Should().BeEmpty();
    }

    [Fact]
    public async Task PlainMemberOfTheSameWorkspace_ReadsNone()
    {
        var ids = await ReadRowIdsAsync(_a.AccountId, _a.WorkspaceId, _member.Id);

        ids.Should().BeEmpty();
    }
}
