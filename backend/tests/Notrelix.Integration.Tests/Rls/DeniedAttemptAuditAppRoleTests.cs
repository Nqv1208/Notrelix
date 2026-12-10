using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notrelix.API;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Identity.Tokens;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// A refused attempt on the application role with row-level security enforced. A refused attempt at a governed action (API tokens)
/// leaves one Denied row in the workspace audit log, written in its own transaction as the refused person; the refusal keeps
/// its status code; a person outside the workspace gets the unknown-id answer and writes nothing; identical repeats inside
/// the window write one row; and only a workspace Owner or Admin reads the rows.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class DeniedAttemptAuditAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private User _mia = null!;
    private User _ana = null!;

    public DeniedAttemptAuditAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "denied-owner@example.com", "Gov", "hash");
        _mia = await AppRoleMembers.AddAsync(_fixture, _a, "Mia", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _ana = await AppRoleMembers.AddAsync(_fixture, _a, "Ana", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        await MarkWorkspaceAdminAsync(_ana.Id);
    }

    // The shared helper seeds an Admin's access grant without the workspace-admin flag that the projection sets for
    // an Owner or Admin; the read policy reads that flag, so this test sets it as the projection would.
    private async Task MarkWorkspaceAdminAsync(Guid userId)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var update = new Npgsql.NpgsqlCommand(
            "UPDATE authz.access_grants SET is_workspace_admin = true WHERE workspace_id = @w AND user_id = @u",
            connection);
        update.Parameters.AddWithValue("w", _a.WorkspaceId);
        update.Parameters.AddWithValue("u", userId);
        await update.ExecuteNonQueryAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Member_DeniedAnApiTokenRevoke_KeepsThe403_AndLeavesOneDeniedRowAsTheMember()
    {
        var tokenId = await SeedTokenAsync(_mia.Id, "mia-cli");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var mia = await ClientFor(_mia, factory);

        var response = await mia.DeleteAsync($"/api/v1/workspaces/{_a.WorkspaceId}/api-tokens/{tokenId}");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "the refusal is unchanged by the audit write");
        var row = (await WorkspaceRowsAsync()).Should().ContainSingle(r => r.Outcome == "Denied").Subject;
        row.Action.Should().Be("AccessDenied");
        row.ActorUserId.Should().Be(_mia.Id);
        row.ActorType.Should().Be("User");
        row.WorkspaceId.Should().Be(_a.WorkspaceId);
        row.MetadataJson.RootElement.GetProperty("permission").GetString().Should().Be("ManageApiTokens");
    }

    [Fact]
    public async Task RepeatedIdenticalDenials_InsideTheWindow_WriteOneRow()
    {
        var tokenId = await SeedTokenAsync(_mia.Id, "mia-laptop");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var mia = await ClientFor(_mia, factory);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            (await mia.DeleteAsync($"/api/v1/workspaces/{_a.WorkspaceId}/api-tokens/{tokenId}"))
                .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        (await WorkspaceRowsAsync()).Count(r => r.Outcome == "Denied").Should().Be(1,
            "one actor and one action write at most one row per five-minute window");
    }

    [Fact]
    public async Task PersonOutsideTheWorkspace_GetsTheUnknownIdAnswer_AndWritesNoRowInThatWorkspace()
    {
        var outsider = await AppRoleTenants.SeedAsync(_fixture, "outsider-owner@example.com", "Other", "hash");
        var tokenId = await SeedTokenAsync(_mia.Id, "mia-tablet");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var stranger = await ClientFor(outsider.User, factory);

        var response = await stranger.DeleteAsync($"/api/v1/workspaces/{_a.WorkspaceId}/api-tokens/{tokenId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound, "a non-member is answered as for a missing workspace");
        (await WorkspaceRowsAsync()).Should().NotContain(r => r.Outcome == "Denied");
    }

    [Fact]
    public async Task OnlyWorkspaceAdminAndOwner_ReadTheDeniedRows_AMemberReadsNone()
    {
        var tokenId = await SeedTokenAsync(_mia.Id, "mia-desk");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var mia = await ClientFor(_mia, factory);
        (await mia.DeleteAsync($"/api/v1/workspaces/{_a.WorkspaceId}/api-tokens/{tokenId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await ReadDeniedRowsAsync(_a.AccountId, _a.WorkspaceId, _ana.Id)).Should().HaveCount(1, "a workspace Admin reads the rows");
        (await ReadDeniedRowsAsync(_a.AccountId, _a.WorkspaceId, _a.User.Id)).Should().HaveCount(1, "the workspace Owner reads the rows");
        (await ReadDeniedRowsAsync(_a.AccountId, _a.WorkspaceId, _mia.Id)).Should().BeEmpty("a plain Member reads none");
    }

    private async Task<Guid> SeedTokenAsync(Guid userId, string name)
    {
        var now = DateTimeOffset.UtcNow;
        var token = ApiToken.Create(_a.AccountId, _a.WorkspaceId, userId, name, $"hash-{Guid.NewGuid():N}", null, userId, now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.ApiTokens.Add(token);
        await ctx.SaveChangesAsync();
        return token.Id;
    }

    private async Task<List<AuditLog>> WorkspaceRowsAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.RecordedAt)
            .ToListAsync();
    }

    private async Task<List<AuditLog>> ReadDeniedRowsAsync(Guid accountId, Guid workspaceId, Guid userId)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, userId);
        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);
        return await db.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && a.Outcome == "Denied")
            .ToListAsync();
    }

    private static async Task<HttpClient> ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }
}
