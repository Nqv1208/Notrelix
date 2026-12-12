using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The placement rebuild route over the production graph on the application role: the workspace owner runs it and the
/// run is audited with who ran it; a plain member and a Guest are refused and leave no audit row; an outsider of another
/// account is answered like a made-up workspace.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AnalyticsPlacementRebuildAppRoleTests : IAsyncLifetime
{
    private const string Action = "analytics.placements.rebuilt";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private User _guest = null!;
    private WebApplicationFactory<Program>? _factory;

    public AnalyticsPlacementRebuildAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-placement-rebuild@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-placement-rebuild@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "RebuildMember", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _guest = await AppRoleMembers.AddAsync(_fixture, _a, "RebuildGuest", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(HttpStatusCode Status, JsonNode? Json)> RebuildAsync(User who, Guid workspaceId)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await client.PostAsync($"/api/v1/workspaces/{workspaceId}/work-placements/rebuild", null);
        var body = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, response.IsSuccessStatusCode ? JsonNode.Parse(body) : null);
    }

    private async Task<List<Guid?>> AuditActorsAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId && a.Action == Action)
            .Select(a => a.ActorUserId)
            .ToListAsync();
    }

    [Fact]
    public async Task TheOwnerRebuilds_AndTheRunIsAuditedWithWhoRanIt_AndASecondRunIsTheSame()
    {
        var first = await RebuildAsync(_a.User, _a.WorkspaceId);
        first.Status.Should().Be(HttpStatusCode.OK);
        var rows = first.Json!["rows"]!.GetValue<int>();

        var second = await RebuildAsync(_a.User, _a.WorkspaceId);
        second.Status.Should().Be(HttpStatusCode.OK);
        second.Json!["rows"]!.GetValue<int>().Should().Be(rows, "a rebuild is idempotent");

        (await AuditActorsAsync()).Should().Equal(new Guid?[] { _a.User.Id, _a.User.Id });
    }

    [Fact]
    public async Task AMemberAndAGuestAreRefused_AndLeaveNoAuditRow()
    {
        (await RebuildAsync(_member, _a.WorkspaceId)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await RebuildAsync(_guest, _a.WorkspaceId)).Status.Should().Be(HttpStatusCode.Forbidden);

        (await AuditActorsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task APersonOfAnotherAccount_IsAnsweredLikeAMadeUpWorkspace()
    {
        var made = await RebuildAsync(_b.User, Guid.NewGuid());
        var foreign = await RebuildAsync(_b.User, _a.WorkspaceId);

        made.Status.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        foreign.Status.Should().Be(made.Status);
        (await AuditActorsAsync()).Should().BeEmpty();
    }
}
