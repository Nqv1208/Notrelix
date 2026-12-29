using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The workspace's membership, role, settings and lifecycle changes write their audit rows on the application role, in the
/// same transaction as the change. An owner's change writes one row, a no-op writes none, and the rows read back for the
/// workspace in order. A leaver writes their own row while their grant still stands.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class WorkspaceGovernanceAuditAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private User _mia = null!;
    private User _leo = null!;

    public WorkspaceGovernanceAuditAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "gov-audit-owner@example.com", "Gov", "hash");
        _mia = await AppRoleMembers.AddAsync(_fixture, _a, "Mia", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _leo = await AppRoleMembers.AddAsync(_fixture, _a, "Leo", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<HttpClient> ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    [Fact]
    public async Task OwnerChanges_WriteOneRowEach_AndNoOpsWriteNone()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        var workspace = $"/api/v1/workspaces/{_a.WorkspaceId}";
        var member = $"{workspace}/members/{_mia.Id}";

        (await owner.PatchAsJsonAsync(member, new { role = "Admin", expectedVersion = await MemberVersionAsync(_mia.Id) }))
            .IsSuccessStatusCode.Should().BeTrue();
        (await owner.PatchAsJsonAsync(member, new { role = "Admin", expectedVersion = await MemberVersionAsync(_mia.Id) }))
            .IsSuccessStatusCode.Should().BeTrue("a same-role change is a no-op, not a refusal");

        (await owner.PostAsJsonAsync($"{member}/suspend", new { expectedVersion = await MemberVersionAsync(_mia.Id) })).IsSuccessStatusCode.Should().BeTrue();
        (await owner.PostAsJsonAsync($"{member}/suspend", new { expectedVersion = await MemberVersionAsync(_mia.Id) })).IsSuccessStatusCode.Should().BeTrue("a second suspend is a no-op");
        (await owner.PostAsJsonAsync($"{member}/activate", new { expectedVersion = await MemberVersionAsync(_mia.Id) })).IsSuccessStatusCode.Should().BeTrue();
        (await owner.DeleteAsync($"{member}?expectedVersion={await MemberVersionAsync(_mia.Id)}")).IsSuccessStatusCode.Should().BeTrue();

        var settingsVersion = await WorkspaceVersionAsync();
        var settings = new { allowPublicSharing = true, allowGuestInvites = true, defaultMemberRole = "Member", invitationExpiryDays = 7, expectedVersion = settingsVersion };
        (await owner.PutAsJsonAsync($"{workspace}/settings", settings)).IsSuccessStatusCode.Should().BeTrue();
        var afterSettings = await WorkspaceVersionAsync();
        (await owner.PutAsJsonAsync($"{workspace}/settings", new { allowPublicSharing = true, allowGuestInvites = true, defaultMemberRole = "Member", invitationExpiryDays = 7, expectedVersion = afterSettings }))
            .IsSuccessStatusCode.Should().BeTrue("an unchanged settings write is a no-op");

        (await owner.PatchAsJsonAsync($"{workspace}/slug", new { slug = $"renamed-{Guid.NewGuid():N}"[..20], expectedVersion = await WorkspaceVersionAsync() }))
            .IsSuccessStatusCode.Should().BeTrue();
        (await owner.PostAsJsonAsync($"{workspace}/archive", new { expectedVersion = await WorkspaceVersionAsync() }))
            .IsSuccessStatusCode.Should().BeTrue();
        (await owner.PostAsJsonAsync($"{workspace}/archive/unarchive", new { expectedVersion = await WorkspaceVersionAsync() }))
            .IsSuccessStatusCode.Should().BeTrue();

        var rows = await WorkspaceRowsAsync(_a.WorkspaceId);
        rows.Select(r => r.Action).Should().Equal(
            "WorkspaceMemberRoleChanged",
            "WorkspaceMemberSuspended",
            "WorkspaceMemberActivated",
            "WorkspaceMemberRemoved",
            "UpdateWorkspaceSettings",
            "WorkspaceSlugChanged",
            "WorkspaceArchived",
            "WorkspaceUnarchived");

        foreach (var row in rows)
            row.ActorUserId.Should().Be(_a.User.Id, "the owner made every change");

        var roleChange = rows[0];
        roleChange.SubjectType.Should().Be("User");
        roleChange.SubjectId.Should().Be(_mia.Id);
        roleChange.BeforeJson!.RootElement.GetProperty("role").GetString().Should().Be("Member");
        roleChange.AfterJson!.RootElement.GetProperty("role").GetString().Should().Be("Admin");

        var settingsRow = rows[4];
        settingsRow.Severity.Should().Be("Warning", "opening public sharing weakens the workspace's posture");
        settingsRow.BeforeJson!.RootElement.GetProperty("allowPublicSharing").GetBoolean().Should().BeFalse();
        settingsRow.AfterJson!.RootElement.GetProperty("allowPublicSharing").GetBoolean().Should().BeTrue();
        settingsRow.BeforeJson!.RootElement.GetProperty("allowGuestInvites").GetBoolean().Should().BeFalse();
        settingsRow.AfterJson!.RootElement.GetProperty("allowGuestInvites").GetBoolean().Should().BeTrue("the guest switch is audited with its before and after values");
    }

    [Fact]
    public async Task Leaver_WritesTheirOwnRow_WhileTheirGrantStillStands()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var leo = await ClientFor(_leo, factory);

        (await leo.DeleteAsync($"/api/v1/account/workspaces/{_a.WorkspaceId}")).IsSuccessStatusCode.Should().BeTrue();

        var rows = await WorkspaceRowsAsync(_a.WorkspaceId);
        var left = rows.Should().ContainSingle(r => r.Action == "WorkspaceMemberLeft").Subject;
        left.ActorUserId.Should().Be(_leo.Id);
        left.SubjectId.Should().Be(_leo.Id);
    }

    private async Task<long> MemberVersionAsync(Guid userId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.WorkspaceMembers.AsNoTracking()
            .Where(m => m.WorkspaceId == _a.WorkspaceId && m.UserId == userId)
            .Select(m => m.Version)
            .SingleAsync();
    }

    private async Task<long> WorkspaceVersionAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.Workspaces.AsNoTracking().Where(w => w.Id == _a.WorkspaceId).Select(w => w.Version).SingleAsync();
    }

    private async Task<List<AuditLog>> WorkspaceRowsAsync(Guid workspaceId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.RecordedAt)
            .ToListAsync();
    }
}
