using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notrelix.API;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Identity.Mfa;
using Notrelix.Domain.Identity.Security;
using Notrelix.Domain.Identity.Sessions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// A workspace Owner resets a member's second factor over HTTP on the application login, which cannot read or change
/// another person's identity rows: the one door is ops.reset_member_mfa, which decides for itself. A refusal leaves the
/// factor, codes and sessions as they were and the step-up proof unspent.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class MemberMfaResetAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _api = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _mia = null!;

    public MemberMfaResetAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _api = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-mfareset@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-mfareset@example.com", "Bbb", "hash");
        _mia = await EnrolledAsync("Mia", WorkspaceRole.Member);
    }

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task TheOwner_ResetsAMembersFactor_Once_WithOneAuditRowAndOneMailToTheMember()
    {
        var session = await SessionAsync(_a.User.Id);
        var proof = await ProofAsync(_a.User.Id, session, _a.WorkspaceId, _mia.Id);

        var response = await ResetAsync(_a.User, session, _a.WorkspaceId, _mia.Id, proof);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        (await ResetAsync(_a.User, session, _a.WorkspaceId, _mia.Id, proof)).IsSuccessStatusCode.Should().BeFalse("the proof is single use");

        (await StateAsync(_mia.Id)).Should().Be((0L, 0L, 0L, false));
        (await ScalarAsync($"""
            SELECT string_agg(event_type || '|' || user_id || '|' || (metadata_json ->> 'actorUserId') || '|' || outcome || '|' || coalesce(workspace_id::text, '-'), ';')
              FROM audit.security_events WHERE event_type LIKE 'Identity.%'
            """)).Should().Be($"Identity.MfaReset|{_mia.Id}|{_a.User.Id}|Succeeded|-");
        (await ScalarAsync($"SELECT count(*) FROM identity.user_security_activity WHERE user_id = '{_mia.Id}' AND event_type = 'MfaReset'")).Should().Be(1L);

        var mails = $"SELECT count(*) FROM notifications.email_outbox WHERE recipient_user_id = '{_mia.Id}' AND template_name = 'identity.security-notice'";
        for (var deadline = DateTimeOffset.UtcNow.AddSeconds(45); DateTimeOffset.UtcNow < deadline && (long)(await ScalarAsync(mails))! == 0;)
            await Task.Delay(500);
        (await ScalarAsync(mails)).Should().Be(1L);
    }

    [Fact]
    public async Task AnAdminAMemberAndAnotherWorkspacesOwner_AreRefused_WithTheProofUnspent()
    {
        var admin = await EnrolledAsync("Ana", WorkspaceRole.Admin);
        var member = await EnrolledAsync("Leo", WorkspaceRole.Member);

        foreach (var caller in new[] { admin, member, _b.User })
            await RefusedAsync(caller, _mia.Id);
    }

    [Theory]
    [InlineData("Guest")]
    [InlineData("Suspended")]
    [InlineData("Removed")]
    public async Task AGuestASuspendedOrARemovedMember_IsNotReset(string what)
    {
        await ExecuteAsync(what == "Guest"
            ? $"UPDATE workspace.workspace_members SET role = 'Guest' WHERE user_id = '{_mia.Id}'"
            : $"UPDATE workspace.workspace_members SET status = '{what}' WHERE user_id = '{_mia.Id}'");

        await RefusedAsync(_a.User, _mia.Id);
        (await CallFunctionAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId, _mia.Id)).Should().BeFalse("the database decides it too");
        (await StateAsync(_mia.Id)).Should().Be((1L, 1L, 1L, true));
    }

    [Fact]
    public async Task TheCallerThemself_IsNotReset()
    {
        await EnrolAsync(_a.User.Id);

        await RefusedAsync(_a.User, _a.User.Id);
        (await CallFunctionAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId, _a.User.Id)).Should().BeFalse();
        (await StateAsync(_a.User.Id)).Factors.Should().Be(1);
    }

    [Fact]
    public async Task AMemberWhoOwnsAWorkspaceTheCallerCannotSee_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var hidden = Workspace.Create(_a.AccountId, _mia.Id, "Hidden", $"ws-{Guid.NewGuid():N}"[..16], now);
        await SeedAsync(c =>
        {
            c.Workspaces.Add(hidden);
            c.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, hidden.Id, _mia.Id, WorkspaceRole.Owner, _mia.Id, now));
        });

        await RefusedAsync(_a.User, _mia.Id);
        (await CallFunctionAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId, _mia.Id)).Should().BeFalse();
        (await StateAsync(_mia.Id)).Should().Be((1L, 1L, 1L, true));
    }

    [Theory]
    [InlineData(AccountRole.Owner, AccountRole.Admin, false)]
    [InlineData(AccountRole.Owner, AccountRole.Owner, false)]
    [InlineData(AccountRole.Admin, AccountRole.Admin, false)]
    [InlineData(AccountRole.SecurityAdmin, AccountRole.Admin, false)]
    [InlineData(AccountRole.Admin, AccountRole.Owner, true)]
    [InlineData(AccountRole.Member, AccountRole.Admin, true)]
    public async Task OwningAWorkspace_DoesNotReachUpwardsInTheAccount(AccountRole member, AccountRole caller, bool allowed)
    {
        var now = DateTimeOffset.UtcNow;
        await SeedAsync(c =>
        {
            c.AccountMembers.Add(AccountMember.Create(_a.AccountId, _mia.Id, member, _a.User.Id, now));
            c.AccountMembers.Add(AccountMember.Create(_a.AccountId, _a.User.Id, caller, _a.User.Id, now));
        });

        if (!allowed) await RefusedAsync(_a.User, _mia.Id);
        (await CallFunctionAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId, _mia.Id)).Should().Be(allowed);
        (await StateAsync(_mia.Id)).Factors.Should().Be(allowed ? 0 : 1);
    }

    [Fact]
    public async Task APersonActiveInAnotherAccount_IsRefused_AndTheSameProofWorksOnceTheyLeaveIt()
    {
        await SeedAsync(c => c.WorkspaceMembers.Add(WorkspaceMember.Create(
            _b.AccountId, _b.WorkspaceId, _mia.Id, WorkspaceRole.Member, _b.User.Id, DateTimeOffset.UtcNow)));
        var session = await SessionAsync(_a.User.Id);
        var proof = await ProofAsync(_a.User.Id, session, _a.WorkspaceId, _mia.Id);

        (await ResetAsync(_a.User, session, _a.WorkspaceId, _mia.Id, proof)).IsSuccessStatusCode.Should().BeFalse();
        (await CallFunctionAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId, _mia.Id)).Should().BeFalse();
        (await StateAsync(_mia.Id)).Should().Be((1L, 1L, 1L, true));

        await ExecuteAsync($"DELETE FROM workspace.workspace_members WHERE workspace_id = '{_b.WorkspaceId}' AND user_id = '{_mia.Id}'");
        var again = await ResetAsync(_a.User, session, _a.WorkspaceId, _mia.Id, proof);
        again.IsSuccessStatusCode.Should().BeTrue(await again.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AProofForAnotherMember_IsRefused_AndASiblingWorkspaceMemberCanBeReset()
    {
        var now = DateTimeOffset.UtcNow;
        var sibling = Workspace.Create(_a.AccountId, _a.User.Id, "Sibling", $"ws-{Guid.NewGuid():N}"[..16], now);
        await SeedAsync(c =>
        {
            c.Workspaces.Add(sibling);
            c.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, sibling.Id, _mia.Id, WorkspaceRole.Member, _a.User.Id, now));
        });
        var session = await SessionAsync(_a.User.Id);

        var other = await ProofAsync(_a.User.Id, session, _a.WorkspaceId, Guid.NewGuid());
        (await ResetAsync(_a.User, session, _a.WorkspaceId, _mia.Id, other)).IsSuccessStatusCode.Should().BeFalse();
        (await StateAsync(_mia.Id)).Factors.Should().Be(1);

        var response = await ResetAsync(_a.User, session, _a.WorkspaceId, _mia.Id, await ProofAsync(_a.User.Id, session, _a.WorkspaceId, _mia.Id));
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ADirectCallByTheApplicationLogin_OutsideTheCallersOwnWorkspace_ChangesNothing()
    {
        // Another tenant's Owner names this workspace from their own scope, then claims this workspace's scope.
        (await CallFunctionAsync(_b.User.Id, _b.AccountId, _b.WorkspaceId, _mia.Id, target: _a.WorkspaceId)).Should().BeFalse();
        (await CallFunctionAsync(_b.User.Id, _a.AccountId, _a.WorkspaceId, _mia.Id)).Should().BeFalse();
        // The Owner of this workspace naming another one, and a person who is no member of theirs.
        (await CallFunctionAsync(_a.User.Id, _a.AccountId, _a.WorkspaceId, _mia.Id, target: _b.WorkspaceId)).Should().BeFalse();
        (await CallFunctionAsync(_b.User.Id, _b.AccountId, _b.WorkspaceId, _mia.Id)).Should().BeFalse();
        (await StateAsync(_mia.Id)).Should().Be((1L, 1L, 1L, true));

        foreach (var login in new[] { "notrelix_auth", "notrelix_worker", "notrelix_support_readonly", "notrelix_operator" })
            (await ScalarAsync($"SELECT has_function_privilege('{login}', 'ops.reset_member_mfa(uuid, uuid, timestamptz, text, text)', 'EXECUTE')"))
                .Should().Be(false, login);
    }

    // ───────────────────────── helpers ─────────────────────────

    private async Task RefusedAsync(User caller, Guid target)
    {
        var session = await SessionAsync(caller.Id);
        var proof = await ProofAsync(caller.Id, session, _a.WorkspaceId, target);
        var before = await StateAsync(target);

        var response = await ResetAsync(caller, session, _a.WorkspaceId, target, proof);

        ((int)response.StatusCode).Should().BeInRange(400, 499, await response.Content.ReadAsStringAsync());
        (await StateAsync(target)).Should().Be(before);
        using var scope = _api.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IStepUpProofStore>().ConsumeAsync(proof))
            .Should().NotBeNull("a refusal spends no proof");
    }

    private async Task<HttpResponseMessage> ResetAsync(User caller, Guid session, Guid workspaceId, Guid member, string proof)
    {
        using var client = _api.CreateClient();
        using (var scope = _api.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(caller, session));
        return await client.PostKeyedAsync($"/api/v1/workspaces/{workspaceId}/members/{member}/reset-mfa", new { stepUpToken = proof });
    }

    /// <summary>The function as the application login calls it, in the request scope named here.</summary>
    private async Task<bool> CallFunctionAsync(Guid caller, Guid accountId, Guid workspaceId, Guid member, Guid? target = null)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, caller);
        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);
        var changed = await db.Database
            .SqlQuery<bool>($"SELECT ops.reset_member_mfa({target ?? workspaceId}, {member}, now(), NULL::text, NULL::text) AS \"Value\"")
            .SingleAsync();
        await tx.CommitAsync();
        return changed;
    }

    private async Task<string> ProofAsync(Guid caller, Guid session, Guid workspaceId, Guid member)
    {
        var proof = $"stepup-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;
        using var scope = _api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IStepUpProofStore>().StoreAsync(proof,
            new StepUpProofPayload(caller, session, StepUpPurpose.ResetMemberMfa, now, now.AddMinutes(5), StepUpTarget.MemberMfaReset(workspaceId, member)),
            TimeSpan.FromMinutes(5));
        return proof;
    }

    private async Task<User> EnrolledAsync(string name, WorkspaceRole role)
    {
        var user = await AppRoleMembers.AddAsync(_fixture, _a, name, role, WorkspaceMemberStatus.Active, "hash");
        await EnrolAsync(user.Id);
        return user;
    }

    /// <summary>One active authenticator, one recovery batch, the MFA setting on and one live session.</summary>
    private async Task EnrolAsync(Guid userId)
    {
        var now = DateTimeOffset.UtcNow;
        var method = UserMfaMethod.Create(userId, MfaMethodType.AuthenticatorApp, now, SecretRef.Create("s"));
        method.Verify(now);
        var settings = UserSecuritySettings.Create(userId, now);
        settings.EnableMfa(MfaMethodType.AuthenticatorApp, now);
        await SeedAsync(c =>
        {
            c.UserMfaMethods.Add(method);
            c.UserSecuritySettings.Add(settings);
            c.MfaRecoveryBatches.Add(MfaRecoveryBatch.Create(userId, ["h1", "h2"], now, userId));
            c.Sessions.Add(UserSession.Create(userId, RefreshTokenHash.Create($"rt-{Guid.NewGuid():N}"), now.AddDays(30), now));
        });
    }

    private async Task<Guid> SessionAsync(Guid userId)
    {
        var now = DateTimeOffset.UtcNow;
        var session = UserSession.Create(userId, RefreshTokenHash.Create($"rt-{Guid.NewGuid():N}"), now.AddDays(30), now);
        await SeedAsync(c => c.Sessions.Add(session));
        return session.Id;
    }

    private async Task SeedAsync(Action<Notrelix.Infrastructure.Data.ApplicationDbContext> add)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        add(ctx);
        await ctx.SaveChangesAsync();
    }

    /// <summary>Active factors, usable recovery batches, whether the enrolment session still lives, and the setting.</summary>
    private async Task<(long Factors, long Batches, long Sessions, bool Enabled)> StateAsync(Guid userId) => (
        (long)(await ScalarAsync($"SELECT count(*) FROM identity.user_mfa_methods WHERE user_id = '{userId}' AND status = 'Active'"))!,
        (long)(await ScalarAsync($"SELECT count(*) FROM identity.mfa_recovery_batches WHERE user_id = '{userId}' AND invalidated_at IS NULL"))!,
        (long)(await ScalarAsync($"""
            SELECT count(*) FROM (SELECT status FROM identity.user_sessions WHERE user_id = '{userId}' ORDER BY created_at, id LIMIT 1) first
             WHERE first.status = 'Active'
            """))!,
        (bool)(await ScalarAsync($"SELECT EXISTS (SELECT 1 FROM identity.user_security_settings WHERE user_id = '{userId}' AND is_mfa_enabled)"))!);

    private async Task ExecuteAsync(string sql)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(sql, owner);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(sql, owner);
        return await command.ExecuteScalarAsync();
    }
}
