using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Notrelix.API;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Identity.Users;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Account administration on the application login through the production host (UC-ACC-H03, H04, H06, H07, H08, H12, D03,
/// D04, E02, E03): the invitation token lookup widens no policy and answers every refusal alike, two parallel accepts
/// make one member, an Admin cannot touch an Owner, two parallel demotions leave an Owner, domain auto-join happens only
/// for a verified, confirmed email of a switched-on domain (and never fails a sign-in), a closed Account refuses every
/// write but the Owner's reopen, and another Account is answered like an unknown one.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AccountAdministrationAppRoleTests : IAsyncLifetime
{
    private static readonly string Password = $"Pw-{Guid.NewGuid():N}-9";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program>? _factory;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _admin = null!;
    private User _member = null!;
    private User _invitee = null!;
    private User _stranger = null!;

    public AccountAdministrationAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        string hash;
        using (var f = AppRoleHost.CreateFactory(_fixture, _fixture.OwnerConnectionString))
        using (var scope = f.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(Password);

        _a = await AppRoleTenants.SeedAsync(_fixture, "a-acctadmin@example.com", "Aaa", hash);
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-acctadmin@example.com", "Bbb", hash);
        _admin = await AppRoleUsers.AddAsync(_fixture, "admin-acctadmin@example.com", "Adm", hash);
        _member = await AppRoleUsers.AddAsync(_fixture, "member-acctadmin@example.com", "Mem", hash);
        _invitee = await AppRoleUsers.AddAsync(_fixture, "invitee-acctadmin@example.com", "Inv", hash);
        _stranger = await AppRoleUsers.AddAsync(_fixture, "stranger-acctadmin@example.com", "Str", hash);
        await AddMemberAsync(_a.AccountId, _a.User, AccountRole.Owner);
        await AddMemberAsync(_b.AccountId, _b.User, AccountRole.Owner);
        await AddMemberAsync(_a.AccountId, _admin, AccountRole.Admin);
        await AddMemberAsync(_a.AccountId, _member, AccountRole.Member);
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task AddMemberAsync(Guid accountId, User user, AccountRole role)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AccountMembers.Add(AccountMember.Create(accountId, user.Id, role, user.Id, Now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: accountId, workspaceId: null, userId: user.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: [role.ToString()], permissionCodes: [],
            isAccountAdmin: role is AccountRole.Owner or AccountRole.Admin, isWorkspaceAdmin: false, grantedAt: Now));
        await ctx.SaveChangesAsync();
    }

    private async Task<T> OwnerScalarAsync<T>(string sql, params (string, object)[] p)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
        return (T)Convert.ChangeType(await cmd.ExecuteScalarAsync() ?? default(T)!, typeof(T));
    }

    private Task OwnerExecAsync(string sql, params (string, object)[] p) => OwnerScalarAsync<int>(sql + "; SELECT 0", p);

    private string Bearer(User who)
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
    }

    private async Task<HttpResponseMessage> SendAsync(User who, Guid? accountId, HttpMethod method, string url, object? body = null, string? bearer = null)
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", bearer ?? Bearer(who));
        if (accountId is { } id) request.Headers.Add("X-Account-Id", id.ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        var response = await client.SendAsync(request);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    private Task<HttpResponseMessage> InAsync(User who, HttpMethod method, string url, object? body = null) =>
        SendAsync(who, _a.AccountId, method, url, body);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();

    private async Task<(string Token, Guid Id)> InviteAsync(User by, string email, string role = "Member")
    {
        var response = await InAsync(by, HttpMethod.Post, "/api/v1/accounts/invitations", new { email, role });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var json = await JsonAsync(response);
        return (json.GetProperty("token").GetString()!, json.GetProperty("invitation").GetProperty("id").GetGuid());
    }

    private Task<HttpResponseMessage> AcceptAsync(User who, string token) =>
        SendAsync(who, null, HttpMethod.Post, "/api/v1/accounts/invitations/accept", new { token });

    private async Task<JsonElement> MembersAsync(User who, Guid? account = null)
    {
        var r = await SendAsync(who, account ?? _a.AccountId, HttpMethod.Get, "/api/v1/accounts/members");
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await JsonAsync(r)).GetProperty("items");
    }

    // ---- H03 / H04 / H06 ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task AcceptingAnInvitation_MakesAnActiveMember_WithTheInvitedRole_AndNeverAWorkspaceMember_AndTwiceIsANoOp()
    {
        var (token, _) = await InviteAsync(_admin, "invitee-acctadmin@example.com", "SecurityAdmin");

        var first = await AcceptAsync(_invitee, token);
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        (await JsonAsync(first)).GetProperty("accountId").GetGuid().Should().Be(_a.AccountId);
        var again = await AcceptAsync(_invitee, token);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await JsonAsync(again)).GetProperty("alreadyMember").GetBoolean().Should().BeTrue();

        var people = await MembersAsync(_a.User);
        people.EnumerateArray().Count(m => m.GetProperty("userId").GetGuid() == _invitee.Id && m.GetProperty("role").GetString() == "SecurityAdmin").Should().Be(1);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM workspace.workspace_members WHERE user_id = @u", ("u", _invitee.Id))).Should().Be(0);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'InvitationAccepted'", ("a", _a.AccountId))).Should().Be(1);
    }

    [Fact]
    public async Task AnotherEmail_RevokedExpiredUnknownAndUsed_AreRefusedWithTheSameAnswer_AndNoMemberIsCreated()
    {
        var (forOther, _) = await InviteAsync(_a.User, "invitee-acctadmin@example.com");
        var (revoked, revokedId) = await InviteAsync(_a.User, "revoked@example.com");
        var (expired, expiredId) = await InviteAsync(_a.User, "expired@example.com");
        var usedUser = await PersonAsync("used-acctadmin@example.com");
        var (used, _) = await InviteAsync(_a.User, "used-acctadmin@example.com", "Admin");
        (await InAsync(_a.User, HttpMethod.Post, $"/api/v1/accounts/invitations/{revokedId}/revoke", new { expectedVersion = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        await OwnerExecAsync("UPDATE account.account_invitations SET expires_at = now() - interval '1 hour' WHERE id = @i", ("i", expiredId));

        var answers = new List<(HttpStatusCode, string)>();
        foreach (var (who, tok) in new[] { (_stranger, forOther), (_stranger, revoked), (_stranger, expired), (_stranger, "unknown-token-value"), (_stranger, used) })
        {
            var r = await AcceptAsync(who, tok);
            answers.Add((r.StatusCode, (await JsonAsync(r)).GetProperty("errorCode").GetString()!));
        }
        answers.Distinct().Should().ContainSingle("every refusal is the same word");
        answers[0].Item1.Should().Be(HttpStatusCode.NotFound);
        (await AcceptAsync(usedUser, used)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AcceptAsync(_stranger, used)).StatusCode.Should().Be(HttpStatusCode.NotFound, "a used token is the generic answer for everyone else");
        (await AcceptAsync(_invitee, forOther)).StatusCode.Should().Be(HttpStatusCode.OK, "the right person still accepts after every refusal");
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE user_id = @u", ("u", _stranger.Id))).Should().Be(0);
    }

    [Fact]
    public async Task TheTokenLookup_WidensNoPolicy_TheAppRoleStillSeesNoInvitationRow_AndAForeignCallerClaimsNothing()
    {
        var (token, id) = await InviteAsync(_a.User, "invitee-acctadmin@example.com");
        var parsed = new Notrelix.Infrastructure.Security.Tokens.OneTimeTokenService()
            .ParseAndHash(token, Notrelix.Application.Common.Requests.TokenPurpose.AccountInvitation);

        await using var app = new NpgsqlConnection(_fixture.AppConnectionString);
        await app.OpenAsync();
        await using (var select = new NpgsqlCommand("SELECT count(*) FROM account.account_invitations", app))
            ((long)(await select.ExecuteScalarAsync())!).Should().Be(0, "no policy admits an invitation without an Account scope");
        await using (var claim = new NpgsqlCommand("SELECT o_outcome FROM ops.accept_account_invitation(@h, @u, now())", app))
        {
            claim.Parameters.AddWithValue("h", parsed.TokenHash);
            claim.Parameters.AddWithValue("u", _invitee.Id);
            (await claim.ExecuteScalarAsync()).Should().Be("invalid", "no signed-in person is bound to the connection, so even the right address claims nothing");
        }

        (await OwnerScalarAsync<string>("SELECT status FROM account.account_invitations WHERE id = @i", ("i", id))).Should().Be("Pending");
    }

    [Fact]
    public async Task TwoParallelAccepts_MakeOneMember_AndOneAuditLine()
    {
        var (token, _) = await InviteAsync(_a.User, "invitee-acctadmin@example.com");

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => AcceptAsync(_invitee, token)));

        results.Select(r => r.StatusCode).Should().OnlyContain(s => s == HttpStatusCode.OK);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE account_id = @a AND user_id = @u", ("a", _a.AccountId), ("u", _invitee.Id))).Should().Be(1);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_admin_changes WHERE kind = 'InvitationAccepted' AND account_id = @a", ("a", _a.AccountId))).Should().Be(1);
    }

    [Fact]
    public async Task OnlyAnOwnerInvitesAnOwner_AnAdminIsForbidden_AndAMemberCannotInviteAtAll()
    {
        (await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/invitations", new { email = "x@example.com", role = "Owner" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await InAsync(_member, HttpMethod.Post, "/api/v1/accounts/invitations", new { email = "x@example.com", role = "Member" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await InAsync(_member, HttpMethod.Get, "/api/v1/accounts/members")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_invitations WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(0);
    }

    [Fact]
    public async Task TheExpirySweep_ExpiresOnlyTheNamedAccountsInvitations_AndRefusesAnEmptyAccountId()
    {
        var (_, mineId) = await InviteAsync(_a.User, "mine@example.com");
        var other = await SendAsync(_b.User, _b.AccountId, HttpMethod.Post, "/api/v1/accounts/invitations", new { email = "theirs@example.com", role = "Member" });
        var theirsId = (await JsonAsync(other)).GetProperty("invitation").GetProperty("id").GetGuid();
        await OwnerExecAsync("UPDATE account.account_invitations SET expires_at = now() - interval '1 hour'");

        using var scope = Factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<Notrelix.Application.Features.Accounts.Admin.IAccountAdminStore>();
        await FluentActions.Awaiting(() => store.ExpireInvitationsAsync(Guid.Empty, DateTimeOffset.UtcNow, default)).Should().ThrowAsync<ArgumentException>();
        (await OwnerScalarAsync<string>("SELECT status FROM account.account_invitations WHERE id = @i", ("i", mineId))).Should().Be("Pending");

        await using var worker = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        await worker.ServiceProvider.GetRequiredService<Notrelix.Infrastructure.BackgroundJobs.AccountInvitationExpirySweeper>().RunOnceAsync(default);

        (await OwnerScalarAsync<string>("SELECT status FROM account.account_invitations WHERE id = @i", ("i", mineId))).Should().Be("Expired");
        (await OwnerScalarAsync<string>("SELECT status FROM account.account_invitations WHERE id = @i", ("i", theirsId))).Should().Be("Expired");
    }

    // ---- H07 / H08 ---------------------------------------------------------------------------------------------------

    private async Task<(Guid Id, long Version)> RowAsync(User who)
    {
        var row = (await MembersAsync(_a.User)).EnumerateArray().Single(m => m.GetProperty("userId").GetGuid() == who.Id);
        return (row.GetProperty("id").GetGuid(), row.GetProperty("version").GetInt64());
    }

    [Fact]
    public async Task AnAdmin_CannotTouchAnOwnerOrGrantAdmin_ButChangesAnOrdinaryRole_AndAnOwnerGrantsAdmin()
    {
        var owner = await RowAsync(_a.User);
        (await InAsync(_admin, HttpMethod.Put, $"/api/v1/accounts/members/{owner.Id}/role", new { role = "Member", expectedVersion = owner.Version })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await InAsync(_admin, HttpMethod.Put, $"/api/v1/accounts/members/{owner.Id}/status", new { action = "Remove", expectedVersion = owner.Version })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var member = await RowAsync(_member);
        var promoted = await InAsync(_admin, HttpMethod.Put, $"/api/v1/accounts/members/{member.Id}/role", new { role = "Admin", expectedVersion = member.Version });
        promoted.StatusCode.Should().Be(HttpStatusCode.Forbidden, await promoted.Content.ReadAsStringAsync());
        (await JsonAsync(promoted)).GetProperty("errorCode").GetString().Should().Be("accounts.admin-only-by-owner");
        (await OwnerScalarAsync<bool>("SELECT is_account_admin FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL", ("a", _a.AccountId), ("u", _member.Id))).Should().BeFalse();
        (await OwnerScalarAsync<string>("SELECT role FROM account.account_members WHERE id = @m", ("m", member.Id))).Should().Be("Member");

        var ordinary = await InAsync(_admin, HttpMethod.Put, $"/api/v1/accounts/members/{member.Id}/role", new { role = "SecurityAdmin", expectedVersion = member.Version });
        ordinary.StatusCode.Should().Be(HttpStatusCode.NoContent, await ordinary.Content.ReadAsStringAsync());
        (await OwnerScalarAsync<string>("SELECT role FROM account.account_members WHERE id = @m", ("m", member.Id))).Should().Be("SecurityAdmin");
        (await OwnerScalarAsync<string>("SELECT role_codes[1] FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL", ("a", _a.AccountId), ("u", _member.Id))).Should().Be("SecurityAdmin");
        (await OwnerScalarAsync<bool>("SELECT is_account_admin FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL", ("a", _a.AccountId), ("u", _member.Id))).Should().BeFalse();

        var current = await RowAsync(_member);
        var granted = await InAsync(_a.User, HttpMethod.Put, $"/api/v1/accounts/members/{current.Id}/role", new { role = "Admin", expectedVersion = current.Version });
        granted.StatusCode.Should().Be(HttpStatusCode.NoContent, await granted.Content.ReadAsStringAsync());
        (await OwnerScalarAsync<bool>("SELECT is_account_admin FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL", ("a", _a.AccountId), ("u", _member.Id))).Should().BeTrue();
        (await InAsync(_member, HttpMethod.Get, "/api/v1/accounts/members")).StatusCode.Should().Be(HttpStatusCode.OK, "the new Admin reads the people at once");
    }

    [Fact]
    public async Task TheLastOwner_CannotBeDemoted_AndTwoParallelDemotionsOfTwoOwnersLeaveOne()
    {
        var self = await RowAsync(_a.User);
        (await InAsync(_a.User, HttpMethod.Put, $"/api/v1/accounts/members/{self.Id}/role", new { role = "Admin", expectedVersion = self.Version })).StatusCode.Should().Be(HttpStatusCode.BadRequest, "the last Owner rule is a business-rule refusal");

        var second = await RowAsync(_admin);
        (await InAsync(_a.User, HttpMethod.Put, $"/api/v1/accounts/members/{second.Id}/role", new { role = "Owner", expectedVersion = second.Version })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        self = await RowAsync(_a.User);
        second = await RowAsync(_admin);

        var demotions = await Task.WhenAll(
            SendAsync(_a.User, _a.AccountId, HttpMethod.Put, $"/api/v1/accounts/members/{second.Id}/role", new { role = "Admin", expectedVersion = second.Version }),
            SendAsync(_admin, _a.AccountId, HttpMethod.Put, $"/api/v1/accounts/members/{self.Id}/role", new { role = "Admin", expectedVersion = self.Version }));

        demotions.Count(r => r.StatusCode == HttpStatusCode.NoContent).Should().Be(1, string.Join(" | ", await Task.WhenAll(demotions.Select(r => r.Content.ReadAsStringAsync()))));
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE account_id = @a AND role = 'Owner' AND status = 'Active' AND deleted_at IS NULL", ("a", _a.AccountId))).Should().Be(1);
    }

    [Fact]
    public async Task ARemovedMember_LosesAccountAccessAtOnce_AndIsNotListed_ASuspendedOneToo()
    {
        var member = await RowAsync(_member);
        (await InAsync(_member, HttpMethod.Get, "/api/v1/accounts/current")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await InAsync(_admin, HttpMethod.Put, $"/api/v1/accounts/members/{member.Id}/status", new { action = "Suspend", expectedVersion = member.Version })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await InAsync(_member, HttpMethod.Get, "/api/v1/accounts/current")).StatusCode.Should().NotBe(HttpStatusCode.OK, "a suspended member loses the Account at the next check");

        member = await RowAsync(_member);
        (await InAsync(_admin, HttpMethod.Put, $"/api/v1/accounts/members/{member.Id}/status", new { action = "Remove", expectedVersion = member.Version })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await InAsync(_member, HttpMethod.Get, "/api/v1/accounts/current")).StatusCode.Should().NotBe(HttpStatusCode.OK);
        (await MembersAsync(_a.User)).EnumerateArray().Select(m => m.GetProperty("userId").GetGuid()).Should().NotContain(_member.Id);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL AND revoked_at IS NULL", ("a", _a.AccountId), ("u", _member.Id))).Should().Be(0);
    }

    // ---- H12 ---------------------------------------------------------------------------------------------------------

    private async Task SeedDomainAsync(Guid accountId, string domain, bool verified, bool autoJoin) =>
        await OwnerExecAsync("""
            INSERT INTO account.account_domains (id, account_id, domain, verification_status, verified_at, auto_join_enabled, created_at, version)
            VALUES (gen_random_uuid(), @a, @d, @s, now(), @j, now(), 1)
            """, ("a", accountId), ("d", domain), ("s", verified ? "Verified" : "Pending"), ("j", autoJoin));

    private async Task<HttpResponseMessage> LoginAsync(string email)
    {
        using var client = Factory.CreateClient();
        return await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password });
    }

    private async Task<User> PersonAsync(string email, bool confirmed = true)
    {
        string hash;
        using (var scope = Factory.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(Password);
        return await AppRoleUsers.AddAsync(_fixture, email, "Joiner", hash, confirmed);
    }

    private Task<long> MembershipsAsync(Guid user) =>
        OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE user_id = @u AND account_id = @a", ("u", user), ("a", _a.AccountId));

    [Fact]
    public async Task SigningIn_WithAVerifiedEmailOfASwitchedOnDomain_JoinsAsMemberOnly_AndOtherCasesJoinNothingButStillSignIn()
    {
        await SeedDomainAsync(_a.AccountId, "corp.test", verified: true, autoJoin: true);
        await SeedDomainAsync(_a.AccountId, "off.test", verified: true, autoJoin: false);
        await SeedDomainAsync(_a.AccountId, "pending.test", verified: false, autoJoin: true);
        var joiner = await PersonAsync("p@corp.test");
        var unconfirmed = await PersonAsync("u@corp.test", confirmed: false);
        var elsewhere = await PersonAsync("e@other.test");
        var off = await PersonAsync("o@off.test");
        var pending = await PersonAsync("q@pending.test");

        (await LoginAsync("p@corp.test")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await MembershipsAsync(joiner.Id)).Should().Be(1);
        (await OwnerScalarAsync<string>("SELECT role FROM account.account_members WHERE user_id = @u AND account_id = @a", ("u", joiner.Id), ("a", _a.AccountId))).Should().Be("Member");
        (await OwnerScalarAsync<long>("SELECT count(*) FROM workspace.workspace_members WHERE user_id = @u", ("u", joiner.Id))).Should().Be(0, "auto-join never adds a Workspace member");

        foreach (var (email, person) in new[] { ("u@corp.test", unconfirmed), ("e@other.test", elsewhere), ("o@off.test", off), ("q@pending.test", pending) })
        {
            var response = await LoginAsync(email);
            response.StatusCode.Should().NotBe(HttpStatusCode.InternalServerError, email);
            (await MembershipsAsync(person.Id)).Should().Be(0, email);
        }
    }

    private sealed class CapturedLogs : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Category, string Message)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturedLogs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Entries.Enqueue((logLevel, category, formatter(state, exception)));
        }
    }

    private WebApplicationFactory<Program> WithLogs(CapturedLogs logs, Action<IServiceCollection>? services = null) =>
        Factory.WithWebHostBuilder(b =>
        {
            b.ConfigureLogging(l => l.AddProvider(logs).SetMinimumLevel(LogLevel.Warning));
            if (services is not null) b.ConfigureTestServices(services);
        });

    [Fact]
    public async Task AnErrorInsideTheHook_NeverFailsTheSignIn()
    {
        await SeedDomainAsync(_a.AccountId, "corp.test", verified: true, autoJoin: true);
        var joiner = await PersonAsync("p@corp.test");
        var logs = new CapturedLogs();
        using var logged = WithLogs(logs);
        await OwnerExecAsync("REVOKE EXECUTE ON FUNCTION ops.join_account_by_verified_domain(uuid, timestamptz) FROM notrelix_app");
        try
        {
            using var client = logged.CreateClient();
            var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "p@corp.test", password = Password });
            response.StatusCode.Should().Be(HttpStatusCode.OK, "the hook logs and continues");
            (await MembershipsAsync(joiner.Id)).Should().Be(0);
            logs.Entries.Should().Contain(e => e.Level == LogLevel.Error && e.Message.Contains("Domain auto-join failed"), "the failure is not silent");
        }
        finally
        {
            await OwnerExecAsync("GRANT EXECUTE ON FUNCTION ops.join_account_by_verified_domain(uuid, timestamptz) TO notrelix_app");
        }
    }

    private sealed class ThrowingAutoJoin : Notrelix.Application.Features.Accounts.Public.Domains.IAccountDomainAutoJoin
    {
        public Task TryJoinAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("secret-detail p@corp.test");
    }

    [Fact]
    public async Task AHookThatThrows_IsLoggedAsAWarningWithTheUserIdAndTheExceptionTypeOnly_AndTheSignInGoesOn()
    {
        var joiner = await PersonAsync("p@corp.test");
        var logs = new CapturedLogs();
        using var logged = WithLogs(logs, s => s.AddScoped<Notrelix.Application.Features.Accounts.Public.Domains.IAccountDomainAutoJoin, ThrowingAutoJoin>());

        using var client = logged.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "p@corp.test", password = Password });

        response.StatusCode.Should().Be(HttpStatusCode.OK, "a hook that throws never fails the sign-in");
        var warning = logs.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning && e.Category.EndsWith("AuthSessionIssuer")).Subject;
        warning.Message.Should().Contain(joiner.Id.ToString()).And.Contain(nameof(InvalidOperationException));
        warning.Message.Should().NotContain("p@corp.test").And.NotContain("secret-detail");
    }

    [Fact]
    public async Task AutoJoin_NeverReAddsAPersonAnAdministratorRemoved()
    {
        await SeedDomainAsync(_a.AccountId, "corp.test", verified: true, autoJoin: true);
        var joiner = await PersonAsync("p@corp.test");
        (await LoginAsync("p@corp.test")).StatusCode.Should().Be(HttpStatusCode.OK);
        var row = await RowAsync(joiner);
        (await InAsync(_a.User, HttpMethod.Put, $"/api/v1/accounts/members/{row.Id}/status", new { action = "Remove", expectedVersion = row.Version })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await LoginAsync("p@corp.test")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE user_id = @u AND account_id = @a AND deleted_at IS NULL", ("u", joiner.Id), ("a", _a.AccountId))).Should().Be(0);
    }

    // ---- D03 / D04 / E02 ---------------------------------------------------------------------------------------------

    private async Task<string> OwnerBearerWithSessionAsync()
    {
        var login = await LoginAsync("a-acctadmin@example.com");
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var cookie = login.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("accessToken=", StringComparison.OrdinalIgnoreCase));
        return cookie["accessToken=".Length..].Split(';')[0];
    }

    private async Task<string> ProofAsync(string bearer)
    {
        var r = await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, "/api/v1/auth/security/step-up/complete-password",
            new { purpose = "ManageAccountLifecycle", password = Password }, bearer);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await JsonAsync(r)).GetProperty("proofToken").GetString()!;
    }

    [Fact]
    public async Task Closing_NeedsTheOwnerTheNameAndAStepUp_ThenEveryWriteIsRefused_UntilTheOwnerReopens()
    {
        var bearer = await OwnerBearerWithSessionAsync();
        var impact = await JsonAsync(await SendAsync(_a.User, _a.AccountId, HttpMethod.Get, "/api/v1/accounts/lifecycle", bearer: bearer));
        var version = impact.GetProperty("version").GetInt64();
        var name = impact.GetProperty("name").GetString()!;

        (await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/lifecycle/close", new { confirmName = name, expectedVersion = version, stepUpToken = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await InAsync(_admin, HttpMethod.Get, "/api/v1/accounts/lifecycle")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var noProof = await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, "/api/v1/accounts/lifecycle/close", new { confirmName = name, expectedVersion = version, stepUpToken = "" }, bearer);
        noProof.StatusCode.Should().NotBe(HttpStatusCode.NoContent);
        (await OwnerScalarAsync<string>("SELECT status FROM account.accounts WHERE id = @a", ("a", _a.AccountId))).Should().Be("Active");

        var closed = await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, "/api/v1/accounts/lifecycle/close",
            new { confirmName = name, expectedVersion = version, stepUpToken = await ProofAsync(bearer) }, bearer);
        closed.StatusCode.Should().Be(HttpStatusCode.NoContent, await closed.Content.ReadAsStringAsync());

        foreach (var who in new[] { _a.User, _admin })
        {
            var refused = await SendAsync(who, _a.AccountId, HttpMethod.Post, "/api/v1/accounts/invitations", new { email = "z@example.com", role = "Member" }, who == _a.User ? bearer : null);
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await JsonAsync(refused)).GetProperty("errorCode").GetString().Should().Be("account.suspended");
        }
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Get, "/api/v1/accounts/members", bearer: bearer)).StatusCode.Should().Be(HttpStatusCode.OK, "reads stay open");

        var current = (await JsonAsync(await SendAsync(_a.User, _a.AccountId, HttpMethod.Get, "/api/v1/accounts/lifecycle", bearer: bearer))).GetProperty("version").GetInt64();
        (await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/lifecycle/reopen", new { expectedVersion = current, stepUpToken = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var reopened = await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, "/api/v1/accounts/lifecycle/reopen",
            new { expectedVersion = current, stepUpToken = await ProofAsync(bearer), reason = "closed by mistake" }, bearer);
        reopened.StatusCode.Should().Be(HttpStatusCode.NoContent, await reopened.Content.ReadAsStringAsync());
        (await OwnerScalarAsync<string>("SELECT status FROM account.accounts WHERE id = @a", ("a", _a.AccountId))).Should().Be("Active");
        (await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/invitations", new { email = "back@example.com", role = "Member" })).StatusCode.Should().Be(HttpStatusCode.OK, "members write again after the reopen");
        (await OwnerScalarAsync<string>("SELECT summary FROM account.account_admin_changes WHERE account_id = @a AND kind = 'AccountReopened'", ("a", _a.AccountId))).Should().Contain("closed by mistake");
    }

    private string TransferUrl(Guid memberId) => $"/api/v1/accounts/members/{memberId}/transfer-ownership";

    [Fact]
    public async Task TransferringOwnership_NeedsTheOwnerAProofAndAnActiveTarget_AndLeavesAnOwnerAtEveryStep()
    {
        var bearer = await OwnerBearerWithSessionAsync();
        var target = await RowAsync(_member);
        var self = await RowAsync(_a.User);

        (await InAsync(_admin, HttpMethod.Post, TransferUrl(target.Id), new { keepOwnerRole = false, expectedVersion = target.Version, stepUpToken = "x" })).StatusCode
            .Should().Be(HttpStatusCode.Forbidden, "an Admin cannot hand the Account over");
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, TransferUrl(target.Id), new { keepOwnerRole = false, expectedVersion = target.Version, stepUpToken = "" }, bearer)).StatusCode
            .Should().NotBe(HttpStatusCode.NoContent, "no proof, no transfer");
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, TransferUrl(self.Id), new { keepOwnerRole = false, expectedVersion = self.Version, stepUpToken = await ProofAsync(bearer) }, bearer)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest, "an Owner cannot hand the Account to themselves");
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, TransferUrl(target.Id), new { keepOwnerRole = false, expectedVersion = target.Version + 7, stepUpToken = await ProofAsync(bearer) }, bearer)).StatusCode
            .Should().Be(HttpStatusCode.PreconditionFailed, "a stale version changes nothing");
        (await OwnerScalarAsync<string>("SELECT role FROM account.account_members WHERE id = @m", ("m", target.Id))).Should().Be("Member");
        (await OwnerScalarAsync<string>("SELECT role FROM account.account_members WHERE id = @m", ("m", self.Id))).Should().Be("Owner");

        var done = await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, TransferUrl(target.Id),
            new { keepOwnerRole = false, expectedVersion = target.Version, stepUpToken = await ProofAsync(bearer) }, bearer);
        done.StatusCode.Should().Be(HttpStatusCode.NoContent, await done.Content.ReadAsStringAsync());

        (await OwnerScalarAsync<string>("SELECT role FROM account.account_members WHERE id = @m", ("m", target.Id))).Should().Be("Owner");
        (await OwnerScalarAsync<string>("SELECT role FROM account.account_members WHERE id = @m", ("m", self.Id))).Should().Be("Admin");
        (await OwnerScalarAsync<string>("SELECT role_codes[1] FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL", ("a", _a.AccountId), ("u", _member.Id))).Should().Be("Owner");
        (await OwnerScalarAsync<string>("SELECT role_codes[1] FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL", ("a", _a.AccountId), ("u", _a.User.Id))).Should().Be("Admin");
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE account_id = @a AND role = 'Owner' AND status = 'Active' AND deleted_at IS NULL", ("a", _a.AccountId))).Should().Be(1);
        (await OwnerScalarAsync<string>("SELECT summary FROM account.account_admin_changes WHERE account_id = @a AND kind = 'OwnershipTransferred'", ("a", _a.AccountId))).Should().Contain(_member.Id.ToString());

        var former = await RowAsync(_member);
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, TransferUrl(former.Id), new { keepOwnerRole = false, expectedVersion = former.Version, stepUpToken = "x" }, bearer)).StatusCode
            .Should().Be(HttpStatusCode.Forbidden, "the previous Owner is an Admin now and cannot hand the Account over again");
    }

    [Fact]
    public async Task TransferringOwnership_KeepingTheRole_MakesTwoOwners_AndASuspendedTargetIsRefused()
    {
        var bearer = await OwnerBearerWithSessionAsync();
        var member = await RowAsync(_member);
        var suspended = await InAsync(_a.User, HttpMethod.Put, $"/api/v1/accounts/members/{member.Id}/status", new { action = "Suspend", expectedVersion = member.Version });
        suspended.StatusCode.Should().Be(HttpStatusCode.NoContent, await suspended.Content.ReadAsStringAsync());
        member = await RowAsync(_member);
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, TransferUrl(member.Id), new { keepOwnerRole = true, expectedVersion = member.Version, stepUpToken = await ProofAsync(bearer) }, bearer)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest, "only an active member can become the Owner");

        var admin = await RowAsync(_admin);
        var kept = await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, TransferUrl(admin.Id), new { keepOwnerRole = true, expectedVersion = admin.Version, stepUpToken = await ProofAsync(bearer) }, bearer);
        kept.StatusCode.Should().Be(HttpStatusCode.NoContent, await kept.Content.ReadAsStringAsync());
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_members WHERE account_id = @a AND role = 'Owner' AND status = 'Active' AND deleted_at IS NULL", ("a", _a.AccountId))).Should().Be(2);
        (await OwnerScalarAsync<string>("SELECT role_codes[1] FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND workspace_id IS NULL", ("a", _a.AccountId), ("u", _a.User.Id))).Should().Be("Owner");
    }

    [Fact]
    public async Task ReopeningAfterTheWindow_IsRefused_AndTheAccountStaysClosed()
    {
        var bearer = await OwnerBearerWithSessionAsync();
        await OwnerExecAsync("UPDATE account.accounts SET status = 'Closed', closed_at = now() - interval '45 days', updated_at = now() - interval '45 days' WHERE id = @a", ("a", _a.AccountId));
        var version = await OwnerScalarAsync<long>("SELECT version FROM account.accounts WHERE id = @a", ("a", _a.AccountId));

        var response = await SendAsync(_a.User, _a.AccountId, HttpMethod.Post, "/api/v1/accounts/lifecycle/reopen",
            new { expectedVersion = version, stepUpToken = await ProofAsync(bearer) }, bearer);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await OwnerScalarAsync<string>("SELECT status FROM account.accounts WHERE id = @a", ("a", _a.AccountId))).Should().Be("Closed");
    }

    [Fact]
    public async Task AnotherAccount_IsAnsweredLikeAnUnknownOne_ForEveryNewAdministrationCall()
    {
        var unknown = Guid.NewGuid();
        var calls = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Get, "/api/v1/accounts/members", null),
            (HttpMethod.Get, "/api/v1/accounts/invitations", null),
            (HttpMethod.Post, "/api/v1/accounts/invitations", new { email = "a@b.co", role = "Member" }),
            (HttpMethod.Put, $"/api/v1/accounts/members/{Guid.NewGuid()}/role", new { role = "Admin", expectedVersion = 1 }),
            (HttpMethod.Get, "/api/v1/accounts/lifecycle", null),
            (HttpMethod.Get, "/api/v1/accounts/region", null),
            (HttpMethod.Put, "/api/v1/accounts/region", new { regionCode = "eu", expectedVersion = 1 }),
            (HttpMethod.Get, "/api/v1/accounts/routes", null),
            (HttpMethod.Post, "/api/v1/accounts/routes", new { slug = "sales", isDefault = false }),
        };
        foreach (var (method, url, body) in calls)
        {
            var foreign = await SendAsync(_stranger, _a.AccountId, method, url, body);
            var random = await SendAsync(_stranger, unknown, method, url, body);
            foreign.StatusCode.Should().Be(random.StatusCode, $"{method} {url}");
            foreign.StatusCode.Should().NotBe(HttpStatusCode.OK, $"{method} {url}");
        }
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.account_invitations WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(0);
    }

    // ---- H17 / H18 ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Region_AnAdminSetsASupportedOne_AnUnsupportedOneChangesNothing_AndAMemberIsRefused()
    {
        var read = await JsonAsync(await InAsync(_admin, HttpMethod.Get, "/api/v1/accounts/region"));
        var version = read.GetProperty("version").GetInt64();
        (await InAsync(_member, HttpMethod.Put, "/api/v1/accounts/region", new { regionCode = "eu", expectedVersion = version })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await InAsync(_admin, HttpMethod.Put, "/api/v1/accounts/region", new { regionCode = "mars", expectedVersion = version })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await InAsync(_admin, HttpMethod.Put, "/api/v1/accounts/region", new { regionCode = "eu", expectedVersion = version + 7 })).StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await OwnerScalarAsync<string?>("SELECT COALESCE(default_region_code, '') FROM account.accounts WHERE id = @a", ("a", _a.AccountId))).Should().BeEmpty();
        (await InAsync(_admin, HttpMethod.Put, "/api/v1/accounts/region", new { regionCode = "eu", expectedVersion = version })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await OwnerScalarAsync<string>("SELECT default_region_code FROM account.accounts WHERE id = @a", ("a", _a.AccountId))).Should().Be("eu");
    }

    [Fact]
    public async Task Routes_ALinkedWorkspaceMustBelongToTheAccount_OneDefault_SlugUnique()
    {
        var foreign = await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/routes", new { slug = "x-route", workspaceId = _b.WorkspaceId, isDefault = false });
        foreign.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var oneResponse = await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/routes", new { slug = "one", workspaceId = _a.WorkspaceId, isDefault = true });
        oneResponse.StatusCode.Should().Be(HttpStatusCode.OK, await oneResponse.Content.ReadAsStringAsync());
        var one = await JsonAsync(oneResponse);
        var twoResponse = await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/routes", new { slug = "two", isDefault = false });
        twoResponse.StatusCode.Should().Be(HttpStatusCode.OK, await twoResponse.Content.ReadAsStringAsync());
        var two = await JsonAsync(twoResponse);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.workspace_routes WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(2);
        (await InAsync(_admin, HttpMethod.Post, "/api/v1/accounts/routes", new { slug = "ONE", isDefault = false })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await InAsync(_admin, HttpMethod.Post, $"/api/v1/accounts/routes/{two.GetProperty("id").GetGuid()}/change", new { change = "Link", workspaceId = _b.WorkspaceId, expectedVersion = two.GetProperty("version").GetInt64() })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await InAsync(_admin, HttpMethod.Post, $"/api/v1/accounts/routes/{two.GetProperty("id").GetGuid()}/change", new { change = "MakeDefault", expectedVersion = two.GetProperty("version").GetInt64() })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await OwnerScalarAsync<long>("SELECT count(*) FROM account.workspace_routes WHERE account_id = @a AND is_default AND deleted_at IS NULL", ("a", _a.AccountId))).Should().Be(1);
        (await OwnerScalarAsync<string>("SELECT route_slug FROM account.workspace_routes WHERE account_id = @a AND is_default", ("a", _a.AccountId))).Should().Be("two");
        one.GetProperty("slug").GetString().Should().Be("one");
    }
}
