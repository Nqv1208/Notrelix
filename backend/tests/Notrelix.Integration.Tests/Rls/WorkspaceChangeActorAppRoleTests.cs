using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notrelix.API;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Identity.Tokens;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// A non-admin actor who may legitimately run a change writes its audit row on the application role, as that actor: a space
/// manager (a workspace Member with a Space Admin entry), a leaver whose API tokens end with their access, and an Owner's
/// invitation role change and workspace create. A plain Member who may not run a change is refused and writes no row, and a
/// plain Member reads none of the workspace's governance rows. Proven over HTTP on the application role with row-level
/// security enforced.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class WorkspaceChangeActorAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private User _mia = null!;
    private User _leo = null!;

    public WorkspaceChangeActorAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "change-actor-owner@example.com", "Gov", "hash");
        _mia = await AppRoleMembers.AddAsync(_fixture, _a, "Mia", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _leo = await AppRoleMembers.AddAsync(_fixture, _a, "Leo", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SpaceManager_ChangesSpaceMembership_AndTheRowsNameTheManagerAsActor()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        using var mia = await ClientFor(_mia, factory);
        var spaces = $"/api/v1/workspaces/{_a.WorkspaceId}/spaces";

        await Ensure(await owner.PostKeyedAsync($"{spaces}/", new { name = "Operations", visibility = "Workspace" }), "the Owner creates a space");
        var space = await SpaceIdAsync("Operations");
        var spaceUrl = $"{spaces}/{space}";

        await Ensure(await owner.PostKeyedAsync($"{spaceUrl}/members", new { subjectType = "User", subjectId = _mia.Id, role = "Admin", expectedVersion = await SpaceVersionAsync(space) }), "the Owner grants the Member a Space Admin entry");

        await Ensure(await mia.PostKeyedAsync($"{spaceUrl}/members", new { subjectType = "User", subjectId = _leo.Id, role = "Member", expectedVersion = await SpaceVersionAsync(space) }), "a Space Admin adds a member");
        await Ensure(await mia.PatchAsJsonAsync($"{spaceUrl}/members/User/{_leo.Id}", new { role = "Viewer", expectedVersion = await SpaceVersionAsync(space) }), "a Space Admin changes a member's role");
        await Ensure(await mia.DeleteAsync($"{spaceUrl}/members/User/{_leo.Id}?expectedVersion={await SpaceVersionAsync(space)}"), "a Space Admin removes a member");

        var rows = await WorkspaceRowsAsync();
        rows.Where(r => r.Action == "SpaceMemberAdded" && r.SubjectId == _leo.Id).Should().ContainSingle()
            .Which.ActorUserId.Should().Be(_mia.Id, "the Space Admin is the actor of the add");
        rows.Where(r => r.Action == "SpaceMemberRoleChanged" && r.SubjectId == _leo.Id).Should().ContainSingle()
            .Which.ActorUserId.Should().Be(_mia.Id);
        rows.Where(r => r.Action == "SpaceMemberRemoved" && r.SubjectId == _leo.Id).Should().ContainSingle()
            .Which.ActorUserId.Should().Be(_mia.Id);
    }

    [Fact]
    public async Task PlainMember_IsRefusedTeamAndInvitationChanges_AndWritesNoRow()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        using var mia = await ClientFor(_mia, factory);
        var workspace = $"/api/v1/workspaces/{_a.WorkspaceId}";

        await Ensure(await owner.PostKeyedAsync($"{workspace}/teams/", new { name = "Support", description = (string?)null }), "the Owner creates a team");
        var team = await TeamIdAsync("Support");

        (await mia.PostKeyedAsync($"{workspace}/teams/{team}/members/", new { userId = _leo.Id, role = "Member", expectedVersion = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "team composition is Owner or Admin");
        (await mia.PatchAsJsonAsync($"{workspace}/invitations/{await InvitationIdAsync()}/role", new { newRole = "Admin", expectedVersion = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "inviting is Owner or Admin");

        var rows = await WorkspaceRowsAsync();
        rows.Should().NotContain(r => r.Action == "TeamMemberAdded" || r.Action == "WorkspaceInvitationRoleChanged");
    }

    [Fact]
    public async Task Member_CannotRevokeAToken_AndWritesNoRow()
    {
        var tokenId = await SeedTokenAsync(_leo.Id, "leo-cli");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var leo = await ClientFor(_leo, factory);

        (await leo.DeleteAsync($"/api/v1/workspaces/{_a.WorkspaceId}/api-tokens/{tokenId}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "API tokens are an Owner right");

        (await WorkspaceRowsAsync()).Should().NotContain(r => r.Action == "RevokeApiToken");
    }

    [Fact]
    public async Task Leaver_WritesTheirRow_AndTheRevocationOfTheirToken_AsTheLeaver()
    {
        var tokenId = await SeedTokenAsync(_leo.Id, "leo-laptop");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var leo = await ClientFor(_leo, factory);

        await Ensure(await leo.DeleteAsync($"/api/v1/account/workspaces/{_a.WorkspaceId}"), "the leaver leaves the workspace");

        var rows = await WorkspaceRowsAsync();
        rows.Should().ContainSingle(r => r.Action == "WorkspaceMemberLeft").Which.ActorUserId.Should().Be(_leo.Id);
        var revoked = rows.Should().ContainSingle(r => r.Action == "RevokeApiToken").Subject;
        revoked.ActorUserId.Should().Be(_leo.Id, "the leaver's own access ends, so the leaver is the actor of the revocation");
        revoked.BeforeJson!.RootElement.GetProperty("tokenId").GetGuid().Should().Be(tokenId);
        revoked.AfterJson!.RootElement.GetProperty("status").GetString().Should().Be("Revoked");
    }

    [Fact]
    public async Task Owner_ChangesAnInvitationRole_AndCreatesAWorkspace_OnTheApplicationRole()
    {
        await SeedAccountOwnerAsync();
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        var workspace = $"/api/v1/workspaces/{_a.WorkspaceId}";

        var invitation = await InvitationIdAsync();
        await Ensure(await owner.PatchAsJsonAsync($"{workspace}/invitations/{invitation}/role", new { newRole = "Guest", expectedVersion = await InvitationVersionAsync(invitation) }), "the Owner changes an invitation role");

        var created = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/accounts/{_a.AccountId}/workspaces/")
        {
            Content = JsonContent.Create(new { name = "Finance", description = (string?)null, isPersonal = false })
        };
        created.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        await Ensure(await owner.SendAsync(created), "an account Owner creates a workspace");

        var rows = await WorkspaceRowsAsync();
        rows.Should().ContainSingle(r => r.Action == "WorkspaceInvitationRoleChanged")
            .Which.ActorUserId.Should().Be(_a.User.Id);
        var creations = await OwnerReadAsync(ctx => ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.Action == "WorkspaceCreated" && a.ActorUserId == _a.User.Id)
            .ToListAsync());
        creations.Should().ContainSingle("the new workspace writes one create row, in its own workspace")
            .Which.WorkspaceId.Should().NotBe(_a.WorkspaceId);
    }

    [Fact]
    public async Task Owner_TransfersOwnership_AndEachRowNamesTheOwnerAsActor()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        var session = Guid.NewGuid();
        using var owner = await ClientWithSession(_a.User, session, factory);
        var proof = $"stepup-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IStepUpProofStore>().StoreAsync(
                proof,
                new StepUpProofPayload(_a.User.Id, session, StepUpPurpose.TransferWorkspaceOwnership, now, now.AddMinutes(5), StepUpTarget.OwnershipTransfer(_a.WorkspaceId, _mia.Id)),
                TimeSpan.FromMinutes(5));
        }

        await Ensure(await owner.PostKeyedAsync($"/api/v1/workspaces/{_a.WorkspaceId}/transfer-ownership", new { newOwnerId = _mia.Id, expectedVersion = await WorkspaceVersionAsync(), stepUpToken = proof }), "the Owner transfers ownership");

        var rows = (await WorkspaceRowsAsync()).Where(r => r.Action == "WorkspaceOwnershipTransferred").ToList();
        rows.Should().HaveCount(2, "one row for the incoming Owner and one for the outgoing Owner");
        rows.Should().OnlyContain(r => r.ActorUserId == _a.User.Id);
        rows.Select(r => r.SubjectId).Should().BeEquivalentTo(new[] { _mia.Id, _a.User.Id });
    }

    [Fact]
    public async Task Owner_InvitesAPerson_AndCancelsTheInvitation_EachRowNamesTheInvitationNotTheAddress()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        var workspace = $"/api/v1/workspaces/{_a.WorkspaceId}";
        const string email = "invited-person@example.com";

        await Ensure(await owner.PostKeyedAsync($"{workspace}/members/", new { email, role = "Member" }), "the Owner invites a person");
        var invitation = await InvitationIdForAsync(email);
        await Ensure(await owner.DeleteAsync($"{workspace}/invitations/{invitation}"), "the Owner cancels the invitation");
        await Ensure(await owner.DeleteAsync($"{workspace}/invitations/{invitation}"), "cancelling an ended invitation is a no-op");

        var rows = await WorkspaceRowsAsync();
        var created = rows.Should().ContainSingle(r => r.Action == "WorkspaceInvitationCreated" && r.SubjectId == invitation).Subject;
        created.ActorUserId.Should().Be(_a.User.Id);
        created.AfterJson!.RootElement.GetProperty("role").GetString().Should().Be("Member");

        var cancelled = rows.Should().ContainSingle(r => r.Action == "WorkspaceInvitationCancelled" && r.SubjectId == invitation).Subject;
        cancelled.ActorUserId.Should().Be(_a.User.Id, "the Owner is the actor of the cancel");
        cancelled.BeforeJson!.RootElement.GetProperty("status").GetString().Should().Be("Pending");
        cancelled.AfterJson!.RootElement.GetProperty("status").GetString().Should().Be("Revoked");

        rows.Where(r => r.Action.StartsWith("WorkspaceInvitation"))
            .Select(r => (r.BeforeJson?.RootElement.GetRawText() ?? "") + (r.AfterJson?.RootElement.GetRawText() ?? ""))
            .Should().NotContain(json => json.Contains(email), "an audit row never carries an invitee's address");

        (await ReadActionsAsync(_a.AccountId, _a.WorkspaceId, _mia.Id)).Should().NotContain(a => a.StartsWith("WorkspaceInvitation"),
            "a plain Member reads no invitation row");
        (await ReadActionsAsync(_a.AccountId, _a.WorkspaceId, _a.User.Id)).Should().Contain(new[] { "WorkspaceInvitationCreated", "WorkspaceInvitationCancelled" });
    }

    [Fact]
    public async Task PlainMember_CannotInvite_AndWritesNoInvitationRow()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var mia = await ClientFor(_mia, factory);

        (await mia.PostKeyedAsync($"/api/v1/workspaces/{_a.WorkspaceId}/members/", new { email = "refused-person@example.com", role = "Member" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "inviting is Owner or Admin");

        (await WorkspaceRowsAsync()).Should().NotContain(r => r.Action == "WorkspaceInvitationCreated");
    }

    [Fact]
    public async Task PlainMember_ReadsNoGovernanceRows_AndTheOwnerReadsThem()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        await Ensure(await owner.PostKeyedAsync($"/api/v1/workspaces/{_a.WorkspaceId}/members/{_leo.Id}/suspend", new { expectedVersion = await MemberVersionAsync(_leo.Id) }), "the Owner suspends a member");

        (await ReadActionsAsync(_a.AccountId, _a.WorkspaceId, _mia.Id)).Should().BeEmpty("a Member reads no workspace audit row");
        (await ReadActionsAsync(_a.AccountId, _a.WorkspaceId, _a.User.Id)).Should().Contain("WorkspaceMemberSuspended");
    }

    private static async Task Ensure(HttpResponseMessage response, string because)
    {
        if (response.IsSuccessStatusCode) return;
        throw new InvalidOperationException($"{because}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private async Task<HttpClient> ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private static async Task<HttpClient> ClientWithSession(User who, Guid session, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who, session);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private Task<long> WorkspaceVersionAsync() => OwnerReadAsync(ctx =>
        ctx.Workspaces.AsNoTracking().Where(w => w.Id == _a.WorkspaceId).Select(w => w.Version).SingleAsync());

    private async Task<T> OwnerReadAsync<T>(Func<ApplicationDbContext, Task<T>> query)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await query(ctx);
    }

    private Task<Guid> SpaceIdAsync(string name) => OwnerReadAsync(ctx =>
        ctx.Spaces.AsNoTracking().Where(s => s.WorkspaceId == _a.WorkspaceId && s.Name == name).Select(s => s.Id).SingleAsync());

    private Task<long> SpaceVersionAsync(Guid space) => OwnerReadAsync(ctx =>
        ctx.Spaces.AsNoTracking().Where(s => s.Id == space).Select(s => s.Version).SingleAsync());

    private Task<Guid> TeamIdAsync(string name) => OwnerReadAsync(ctx =>
        ctx.Teams.AsNoTracking().Where(t => t.WorkspaceId == _a.WorkspaceId && t.Name == name).Select(t => t.Id).SingleAsync());

    private Task<Guid> InvitationIdAsync() => OwnerReadAsync(ctx =>
        ctx.WorkspaceInvitations.AsNoTracking().Where(i => i.WorkspaceId == _a.WorkspaceId).Select(i => i.Id).SingleAsync());

    private Task<Guid> InvitationIdForAsync(string email) => OwnerReadAsync(ctx =>
        ctx.WorkspaceInvitations.AsNoTracking().Where(i => i.WorkspaceId == _a.WorkspaceId && i.Email == email).Select(i => i.Id).SingleAsync());

    private Task<long> InvitationVersionAsync(Guid invitation) => OwnerReadAsync(ctx =>
        ctx.WorkspaceInvitations.AsNoTracking().Where(i => i.Id == invitation).Select(i => i.Version).SingleAsync());

    private Task<long> MemberVersionAsync(Guid userId) => OwnerReadAsync(ctx =>
        ctx.WorkspaceMembers.AsNoTracking().Where(m => m.WorkspaceId == _a.WorkspaceId && m.UserId == userId).Select(m => m.Version).SingleAsync());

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

    private async Task SeedAccountOwnerAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AccountMembers.Add(AccountMember.Create(_a.AccountId, _a.User.Id, AccountRole.Owner, _a.User.Id, DateTimeOffset.UtcNow));
        // The tenant already holds one workspace, the whole Free allowance: put the account on Pro so it may create another.
        var now = DateTimeOffset.UtcNow;
        ctx.Subscriptions.Add(Notrelix.Infrastructure.Billing.PlanCatalogSeed.CreateProSubscription(_a.AccountId, now.AddDays(-1), now.AddDays(30)));
        await ctx.SaveChangesAsync();
    }

    private async Task<List<AuditLog>> WorkspaceRowsAsync()
    {
        return await OwnerReadAsync(ctx => ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.RecordedAt)
            .ToListAsync());
    }

    private async Task<List<string>> ReadActionsAsync(Guid accountId, Guid workspaceId, Guid userId)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, userId);
        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);
        return await db.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && a.ResourceKind != null && a.ResourceKind.StartsWith("workspaces."))
            .Select(a => a.Action)
            .ToListAsync();
    }
}

internal static class KeyedPost
{
    public static Task<HttpResponseMessage> PostKeyedAsync(this HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return client.SendAsync(request);
    }
}
