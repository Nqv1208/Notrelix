using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-AUT-N06 on the application role over real PostgreSQL: the Owner and an Admin pause and resume all automation of their
/// workspace with the version they read, pausing twice is a no-op, a stale version is refused, each change writes one audit row,
/// a Member of the workspace and the Owner of another workspace are refused, and one workspace's pause is invisible to another.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationWorkspacePauseAppRoleTests : IAsyncLifetime
{
    private static readonly HttpStatusCode[] Refusals = [HttpStatusCode.Forbidden, HttpStatusCode.NotFound];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _admin = null!;
    private User _member = null!;

    public AutomationWorkspacePauseAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "pause-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "pause-b@example.com", "Bbb", "hash");
        _admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        // The helper seeds every non-owner grant with the workspace-admin flag off; an Admin's grant carries it in production.
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var update = new Npgsql.NpgsqlCommand(
            "UPDATE authz.access_grants SET is_workspace_admin = true WHERE workspace_id = @w AND user_id = @u", connection);
        update.Parameters.AddWithValue("w", _a.WorkspaceId);
        update.Parameters.AddWithValue("u", _admin.Id);
        await update.ExecuteNonQueryAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static HttpClient ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private static string Switch(Guid workspaceId) => $"/api/v1/workspaces/{workspaceId}/automations/switch";

    private static async Task<(bool Paused, long Version)> ReadAsync(HttpClient client, Guid workspaceId)
    {
        var body = await client.GetFromJsonAsync<JsonElement>(Switch(workspaceId));
        return (body.GetProperty("paused").GetBoolean(), body.GetProperty("version").GetInt64());
    }

    private async Task<List<string>> AuditActionsAsync(Guid workspaceId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && a.ResourceKind == "automation.switch")
            .OrderBy(a => a.OccurredAt)
            .Select(a => a.Action)
            .ToListAsync();
    }

    [Fact]
    public async Task TheOwner_PausesAndResumes_WithTheVersionItRead_AndEachChangeWritesOneAuditRow()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(_a.User, factory);

        (await ReadAsync(owner, _a.WorkspaceId)).Should().Be((false, 0L));

        var paused = await owner.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/pause", new { expectedVersion = 0 });
        paused.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(owner, _a.WorkspaceId)).Should().Be((true, 1L));

        // The same pause with the current version is a no-op; a stale version is refused.
        (await owner.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/pause", new { expectedVersion = 1 })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await owner.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/resume", new { expectedVersion = 0 })).StatusCode
            .Should().Be(HttpStatusCode.PreconditionFailed);
        (await ReadAsync(owner, _a.WorkspaceId)).Should().Be((true, 1L));

        (await owner.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/resume", new { expectedVersion = 1 })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(owner, _a.WorkspaceId)).Should().Be((false, 2L));

        (await AuditActionsAsync(_a.WorkspaceId)).Should().Equal("AutomationWorkspacePaused", "AutomationWorkspaceResumed");
    }

    [Fact]
    public async Task AnAdmin_CanPause_ButAMemberIsRefused_OnTheReadAndOnBothWrites()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var admin = ClientFor(_admin, factory);
        using var member = ClientFor(_member, factory);

        (await member.GetAsync(Switch(_a.WorkspaceId))).StatusCode.Should().BeOneOf(Refusals);
        (await member.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/pause", new { expectedVersion = 0 })).StatusCode.Should().BeOneOf(Refusals);
        (await member.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/resume", new { expectedVersion = 0 })).StatusCode.Should().BeOneOf(Refusals);
        (await AuditActionsAsync(_a.WorkspaceId)).Should().BeEmpty("a refused call changes nothing");

        (await admin.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/pause", new { expectedVersion = 0 })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(admin, _a.WorkspaceId)).Paused.Should().BeTrue();
    }

    [Fact]
    public async Task OneWorkspacesPause_IsInvisibleToAnother_AndItsOwnerCannotPauseTheOther()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var ownerA = ClientFor(_a.User, factory);
        using var ownerB = ClientFor(_b.User, factory);
        (await ownerA.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/pause", new { expectedVersion = 0 })).StatusCode.Should().Be(HttpStatusCode.OK);

        (await ReadAsync(ownerB, _b.WorkspaceId)).Should().Be((false, 0L), "B was never paused");
        (await ownerB.GetAsync(Switch(_a.WorkspaceId))).StatusCode.Should().BeOneOf(Refusals);
        (await ownerB.PostAsJsonAsync($"{Switch(_a.WorkspaceId)}/resume", new { expectedVersion = 1 })).StatusCode.Should().BeOneOf(Refusals);

        (await ReadAsync(ownerA, _a.WorkspaceId)).Should().Be((true, 1L), "the refused call from B did not resume A");
        (await AuditActionsAsync(_b.WorkspaceId)).Should().BeEmpty();
    }
}
