using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Notrelix.API;
using Notrelix.Application.Features.Identity.OAuth.Abstractions;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Identity.OAuth;
using Notrelix.Domain.Identity.Sessions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Operators;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-IDN-K11 on the real logins: every identity security change writes exactly one operator audit row about the person,
/// in the transaction of the change; a refused or rolled-back change writes none; no row holds a secret; no tenant login
/// reads another person's rows; and only the platform operator reads them, each read audited. API tokens stay in the
/// workspace audit.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class IdentitySecurityAuditAppRoleTests : IAsyncLifetime
{
    private const string OperatorEmail = "idsec-ops@notrelix.test";
    private const string OperatorPassword = "Operator-Pass-12345";
    private const string Route = "/operator/v1/identity/security-events";
    private const string OwnerEmail = "idsec-owner@example.com";
    private const string ProviderSubject = "google-subject-4711";

    private static readonly string Password = $"Pw-{Guid.NewGuid():N}-9";
    private static readonly string NewPassword = $"Pw-{Guid.NewGuid():N}-7";
    private static readonly string ResetPasswordValue = $"Pw-{Guid.NewGuid():N}-5";

    private readonly AppRoleTestContainer _fixture;
    private readonly List<string> _secrets = [Password, NewPassword, ResetPasswordValue, ProviderSubject, OwnerEmail];
    private WebApplicationFactory<Program> _api = null!;
    private AppRoleTenant _a = null!;
    private User _mia = null!;

    public IdentitySecurityAuditAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _api = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IOAuthOptionsProvider>();
                services.AddScoped<IOAuthOptionsProvider, FakeOAuthOptions>();
                services.RemoveAll<IOAuthProviderClient>();
                services.AddScoped<IOAuthProviderClient, FakeGoogle>();
            }));

        string hash, operatorHash;
        using (var scope = _api.Services.CreateScope())
        {
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            hash = hasher.HashPassword(Password);
            operatorHash = hasher.HashPassword(OperatorPassword);
        }

        _a = await AppRoleTenants.SeedAsync(_fixture, OwnerEmail, "Idsec", hash);
        _mia = await AppRoleMembers.AddAsync(_fixture, _a, "Mia", WorkspaceRole.Member, WorkspaceMemberStatus.Active, hash);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.OperatorAccounts.Add(OperatorAccount.Create(OperatorEmail, "Ops", operatorHash, DateTimeOffset.UtcNow));
        owner.AccountMembers.Add(AccountMember.Create(_a.AccountId, _a.User.Id, AccountRole.Owner, _a.User.Id, DateTimeOffset.UtcNow));
        await owner.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    // ───────────────────────── writing ─────────────────────────

    [Fact]
    public async Task PasswordChange_WritesOneRow_AndARefusedOrRolledBackChangeWritesNone()
    {
        // A session per attempt: an attempt that fails late has already ended the old access token in Redis.
        var session = Guid.Empty;
        async Task<HttpResponseMessage> Change(string current)
        {
            session = await SeedSessionAsync(_a.User.Id);
            using var client = ClientFor(_a.User, session);
            return await client.PostAsJsonAsync("/api/v1/auth/change-password",
                new { currentPassword = current, newPassword = NewPassword, stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.ChangePassword) });
        }

        (await Change("not-the-password")).IsSuccessStatusCode.Should().BeFalse();
        (await RowsAsync()).Should().BeEmpty("a refused change claims nothing");

        // The change and its row are one transaction: with either write failing, neither stays.
        var before = await PasswordHashAsync();
        foreach (var table in new[] { "audit.security_events", "messaging.outbox_messages" })
        {
            await FailInsertsAsync(table, fail: true);
            try
            {
                (await Change(Password)).IsSuccessStatusCode.Should().BeFalse(table);
            }
            finally
            {
                await FailInsertsAsync(table, fail: false);
            }
            (await PasswordHashAsync()).Should().Be(before, table);
            (await RowsAsync()).Should().BeEmpty(table);
        }

        await Ensure(await Change(Password));

        var row = (await RowsAsync()).Should().ContainSingle().Subject;
        row.ShouldBe("PasswordChanged", _a.User.Id, _a.User.Id);
        row.SessionId.Should().Be(session);
        await ShouldHoldNoSecretAsync();
    }

    [Fact]
    public async Task PasswordReset_WritesOneRow_AndAWrongCodeWritesNone()
    {
        using var client = _api.CreateClient();
        (await client.PostAsJsonAsync("/api/v1/auth/reset-password", new { email = OwnerEmail, code = "000000", newPassword = ResetPasswordValue }))
            .IsSuccessStatusCode.Should().BeFalse();
        (await RowsAsync()).Should().BeEmpty();

        string code;
        using (var scope = _api.Services.CreateScope())
            code = await scope.ServiceProvider.GetRequiredService<IOtpService>().GenerateAsync("forgot-password", OwnerEmail);
        _secrets.Add($"\"{code}\"");
        await Ensure(await client.PostAsJsonAsync("/api/v1/auth/reset-password", new { email = OwnerEmail, code, newPassword = ResetPasswordValue }));

        (await RowsAsync()).Should().ContainSingle().Subject.ShouldBe("PasswordReset", _a.User.Id, _a.User.Id);
        await ShouldHoldNoSecretAsync();
    }

    [Fact]
    public async Task FirstPassword_WritesOneRow()
    {
        await ExecuteAsync("UPDATE identity.users SET has_password_credential = false WHERE id = @u", ("u", _a.User.Id));
        var session = await SeedSessionAsync(_a.User.Id);
        using var client = ClientFor(_a.User, session);

        await Ensure(await client.PostKeyedAsync("/api/v1/auth/set-password",
            new { newPassword = NewPassword, stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.ChangePassword) }));

        (await RowsAsync()).Should().ContainSingle().Subject.ShouldBe("PasswordChanged", _a.User.Id, _a.User.Id);
    }

    [Fact]
    public async Task MfaOn_NewRecoveryCodes_AndMfaOff_WriteOneRowEach_AndAWrongCodeOrProofWritesNone()
    {
        var session = await SeedSessionAsync(_a.User.Id);
        using var client = ClientFor(_a.User, session);

        var started = await JsonAsync(await client.PostAsJsonAsync("/api/v1/auth/mfa/enrollment/start",
            new { stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.EnrollMfa) }));
        var secret = started.GetProperty("secret").GetString()!;
        var method = started.GetProperty("mfaMethodId").GetGuid();
        _secrets.Add(secret);

        (await client.PostAsJsonAsync("/api/v1/auth/mfa/enrollment/verify",
            new { mfaMethodId = method, code = "000000", stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.EnrollMfa) }))
            .IsSuccessStatusCode.Should().BeFalse();
        (await RowsAsync()).Should().BeEmpty("starting an enrolment and a wrong code turn nothing on");

        var code = TotpCode(secret);
        var enrolled = await JsonAsync(await client.PostAsJsonAsync("/api/v1/auth/mfa/enrollment/verify",
            new { mfaMethodId = method, code, stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.EnrollMfa) }));
        _secrets.AddRange(enrolled.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!));
        (await RowsAsync()).Should().ContainSingle("no other session existed to end").Subject.ShouldBe("MfaEnabled", _a.User.Id, _a.User.Id);

        (await client.PostAsJsonAsync("/api/v1/auth/mfa/recovery-codes/regenerate", new { stepUpToken = "not-a-proof" }))
            .IsSuccessStatusCode.Should().BeFalse();
        var regenerated = await JsonAsync(await client.PostAsJsonAsync("/api/v1/auth/mfa/recovery-codes/regenerate",
            new { stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.RegenerateRecoveryCodes) }));
        _secrets.AddRange(regenerated.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!));

        (await client.PostAsJsonAsync("/api/v1/auth/mfa/disable", new { stepUpToken = "not-a-proof" })).IsSuccessStatusCode.Should().BeFalse();
        await Ensure(await client.PostAsJsonAsync("/api/v1/auth/mfa/disable",
            new { stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.DisableMfa) }));

        var rows = await RowsAsync();
        rows.Select(r => r.Kind).Should().Equal("MfaEnabled", "RecoveryCodesRegenerated", "MfaDisabled");
        rows.Should().OnlyContain(r => r.UserId == _a.User.Id && r.ActorUserId == _a.User.Id && r.Outcome == "Succeeded");
        await ShouldHoldNoSecretAsync();
    }

    [Fact]
    public async Task RequiredEnrollmentAtSignIn_WritesOneRow()
    {
        using var client = _api.CreateClient();
        using var requirement = new HttpRequestMessage(HttpMethod.Put, "/api/v1/accounts/security-policy/mfa") { Content = JsonContent.Create(new { required = true }) };
        requirement.Headers.Add("X-Account-Id", _a.AccountId.ToString("D"));
        using (var admin = ClientFor(_a.User, Guid.NewGuid()))
            await Ensure(await admin.SendAsync(requirement));

        var login = await JsonAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { email = OwnerEmail, password = Password }));
        var token = login.GetProperty("mfaEnrollmentToken").GetString()!;
        var started = await JsonAsync(await client.PostAsJsonAsync("/api/v1/auth/mfa/required-enrollment/start", new { enrollmentToken = token }));
        var secret = started.GetProperty("secret").GetString()!;
        await Ensure(await client.PostAsJsonAsync("/api/v1/auth/mfa/required-enrollment/complete",
            new { enrollmentToken = token, mfaMethodId = started.GetProperty("mfaMethodId").GetGuid(), code = TotpCode(secret) }));
        _secrets.AddRange([secret, token]);

        (await RowsAsync()).Should().ContainSingle().Subject.ShouldBe("MfaEnabled", _a.User.Id, _a.User.Id);
        await ShouldHoldNoSecretAsync();
    }

    [Fact]
    public async Task SessionRevokes_WriteOneRowEach_AndAnotherPersonsSessionWritesNone()
    {
        var current = await SeedSessionAsync(_a.User.Id);
        var phone = await SeedSessionAsync(_a.User.Id);
        await SeedSessionAsync(_a.User.Id);
        var mias = await SeedSessionAsync(_mia.Id);
        using var client = ClientFor(_a.User, current);

        (await client.PostAsync($"/api/v1/auth/sessions/{mias}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await RowsAsync()).Should().BeEmpty();

        await Ensure(await client.PostAsync($"/api/v1/auth/sessions/{phone}/revoke", null));
        (await RowsAsync()).Should().ContainSingle().Which.SessionId.Should().Be(phone);

        await Ensure(await client.PostAsJsonAsync("/api/v1/auth/sessions/revoke-others",
            new { stepUpToken = await ProofAsync(_a.User.Id, current, StepUpPurpose.RevokeOtherSessions) }));

        var rows = await RowsAsync();
        rows.Select(r => r.Kind).Should().Equal("SessionRevoked", "OtherSessionsRevoked");
        rows.Should().OnlyContain(r => r.UserId == _a.User.Id && r.ActorUserId == _a.User.Id);
    }

    [Fact]
    public async Task ProviderLinkAndUnlink_WriteOneRowEach_AndARefusedOneWritesNone()
    {
        var session = await SeedSessionAsync(_a.User.Id);
        using var client = ClientFor(_a.User, session, followRedirects: false);

        (await client.GetAsync("/api/v1/auth/oauth/google/link/start?stepUpToken=not-a-proof")).StatusCode.Should().NotBe(HttpStatusCode.Redirect);
        var start = await client.GetAsync(
            $"/api/v1/auth/oauth/google/link/start?stepUpToken={await ProofAsync(_a.User.Id, session, StepUpPurpose.LinkOAuth)}");
        start.StatusCode.Should().Be(HttpStatusCode.Redirect, await start.Content.ReadAsStringAsync());
        var state = System.Web.HttpUtility.ParseQueryString(start.Headers.Location!.Query)["state"]!;
        (await RowsAsync()).Should().BeEmpty("starting a link links nothing");

        var callback = $"/api/v1/auth/oauth/google/link/callback?code=provider-code&state={Uri.EscapeDataString(state)}";
        (await client.GetAsync(callback)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await client.GetAsync(callback)).StatusCode.Should().Be(HttpStatusCode.Redirect, "a spent state is refused");
        (await RowsAsync()).Should().ContainSingle().Subject.ShouldBe("ProviderLinked", _a.User.Id, _a.User.Id);

        (await client.PostAsJsonAsync("/api/v1/auth/oauth/google/unlink", new { stepUpToken = "not-a-proof" })).IsSuccessStatusCode.Should().BeFalse();
        await Ensure(await client.PostAsJsonAsync("/api/v1/auth/oauth/google/unlink",
            new { stepUpToken = await ProofAsync(_a.User.Id, session, StepUpPurpose.UnlinkOAuth) }));

        (await RowsAsync()).Select(r => r.Kind).Should().Equal("ProviderLinked", "ProviderUnlinked");
        await ShouldHoldNoSecretAsync();
    }

    [Fact]
    public async Task AReplayedRefreshToken_EndsTheSession_AndWritesOneRow()
    {
        var raw = "refresh-" + Guid.NewGuid().ToString("N");
        var session = await SeedSessionAsync(_a.User.Id, raw);
        _secrets.Add(raw);
        async Task<HttpResponseMessage> Refresh()
        {
            using var client = _api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
            request.Headers.Add("Cookie", $"refreshToken={raw}");
            return await client.SendAsync(request);
        }

        await Ensure(await Refresh());
        (await RowsAsync()).Should().BeEmpty("a rotation is no security change");
        await ExecuteAsync("UPDATE identity.user_sessions SET rotated_at = now() - interval '1 minute' WHERE id = @s", ("s", session));
        (await Refresh()).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await RowsAsync()).Should().ContainSingle().Subject.ShouldBe("SessionRevoked", _a.User.Id, _a.User.Id);
        await ShouldHoldNoSecretAsync();
    }

    [Fact]
    public async Task ApiTokenIssueAndRevoke_WriteOneWorkspaceRowEach_AndNoneAmongThePersonsRows()
    {
        var session = await SeedSessionAsync(_a.User.Id);
        using var owner = ClientFor(_a.User, session);
        using var mia = ClientFor(_mia, await SeedSessionAsync(_mia.Id));
        var url = $"/api/v1/workspaces/{_a.WorkspaceId}/api-tokens";
        object Body(string proof) => new { name = "ci", expiresAt = DateTimeOffset.UtcNow.AddDays(30), scopes = new[] { "work:read" }, stepUpToken = proof };

        (await owner.PostKeyedAsync(url, Body("not-a-proof"))).IsSuccessStatusCode.Should().BeFalse();
        (await mia.PostKeyedAsync(url, Body("not-a-proof"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await TokenRowsAsync()).Should().BeEmpty("neither refusal claims a token");

        var created = await JsonAsync(await owner.PostKeyedAsync(url, Body(await ProofAsync(_a.User.Id, session, StepUpPurpose.IssueApiToken))));
        var raw = created.GetProperty("rawSecret").GetString()!;
        var id = created.GetProperty("id").GetGuid();
        await Ensure(await owner.DeleteAsync($"{url}/{id}"));
        await Ensure(await owner.DeleteAsync($"{url}/{id}"));

        var rows = await TokenRowsAsync();
        rows.Select(r => r.Action).Should().Equal("CreateApiToken", "RevokeApiToken");
        rows.Should().OnlyContain(r => r.ActorUserId == _a.User.Id && r.Text.Contains(id.ToString()) && !r.Text.Contains(raw));
        (await RowsAsync()).Should().BeEmpty("a token is audited once, in the workspace");

        (await mia.GetAsync($"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var listed = await (await owner.GetAsync($"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?action=RevokeApiToken")).Content.ReadAsStringAsync();
        listed.Should().Contain("RevokeApiToken").And.NotContain(raw);
    }

    // ───────────────────────── who reads ─────────────────────────

    [Fact]
    public async Task NoTenantLoginReadsAnotherPersonsRows_OrWritesOneAboutThem()
    {
        await RevokeOneSessionAsync(_a.User);

        foreach (var (who, userId) in new[] { ("the person", _a.User.Id), ("an account and workspace Owner", _a.User.Id), ("a Member", _mia.Id) })
        {
            var tenant = new FakeCurrentTenantContext();
            tenant.SetWorkspace(_a.AccountId, _a.WorkspaceId, userId);
            await using var db = _fixture.CreateAppContext(tenant);
            var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
            await using var tx = await db.Database.BeginTransactionAsync();
            await rls.ApplyAsync(default);
            (await db.EnterpriseSecurityEvents.AsNoTracking().CountAsync()).Should().Be(0, who);
        }

        await using var app = new NpgsqlConnection(_fixture.AppConnectionString);
        await app.OpenAsync();
        await using var transaction = await app.BeginTransactionAsync();
        await using var forge = new NpgsqlCommand("""
            SELECT set_config('app.current_user_id', @mia, true);
            INSERT INTO audit.security_events (id, user_id, event_type, severity, outcome, metadata_json, occurred_at, recorded_at)
            VALUES (gen_random_uuid(), @owner, 'Identity.PasswordChanged', 'Info', 'Succeeded', '{}', now(), now());
            """, app, transaction);
        forge.Parameters.AddWithValue("mia", _mia.Id.ToString());
        forge.Parameters.AddWithValue("owner", _a.User.Id);
        (await FluentActions.Awaiting(() => forge.ExecuteNonQueryAsync()).Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task OnlyTheOperatorReads_ByPersonAndKindInPages_AndEveryReadIsAudited()
    {
        await RevokeOneSessionAsync(_a.User);
        await RevokeOneSessionAsync(_mia);
        await RevokeOneSessionAsync(_a.User);
        using var ops = await OperatorClientAsync();

        var response = await ops.GetAsync(Route);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var all = (await JsonAsync(response)).EnumerateArray().ToList();
        all.Select(r => r.GetProperty("userId").GetGuid()).Should().Equal(_a.User.Id, _mia.Id, _a.User.Id);
        all[0].EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            "id", "userId", "actorUserId", "kind", "result", "occurredAt", "ipAddress", "userAgent", "sessionId");
        all[0].GetProperty("kind").GetString().Should().Be("SessionRevoked");

        var mias = (await JsonAsync(await ops.GetAsync($"{Route}?userId={_mia.Id}&kind=SessionRevoked"))).EnumerateArray().ToList();
        mias.Should().ContainSingle().Which.GetProperty("actorUserId").GetGuid().Should().Be(_mia.Id);
        (await JsonAsync(await ops.GetAsync($"{Route}?kind=PasswordReset"))).GetArrayLength().Should().Be(0);

        var first = (await JsonAsync(await ops.GetAsync($"{Route}?take=2"))).EnumerateArray().ToList();
        var last = first[^1];
        var next = (await JsonAsync(await ops.GetAsync(
            $"{Route}?take=2&before={Uri.EscapeDataString(last.GetProperty("occurredAt").GetString()!)}&beforeId={last.GetProperty("id").GetGuid()}")))
            .EnumerateArray().ToList();
        first.Concat(next).Select(r => r.GetProperty("id").GetGuid()).Should().Equal(all.Select(r => r.GetProperty("id").GetGuid()));

        (await ops.GetAsync($"{Route}?kind=LoginFailed")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ScalarAsync("SELECT count(*) FROM operators.operator_audit WHERE action = 'identity.security-events.read'"))
            .Should().Be(5L, "one entry per read, none for the refused kind");

        using var workspaceOwner = ClientFor(_a.User, await SeedSessionAsync(_a.User.Id));
        (await workspaceOwner.GetAsync(Route)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        const string function = "operators.identity_security_events(uuid, text, timestamptz, uuid, integer)";
        foreach (var login in new[] { "notrelix_app", "notrelix_auth", "notrelix_worker", "notrelix_support_readonly" })
            (await ScalarAsync($"SELECT has_function_privilege('{login}', '{function}', 'EXECUTE')")).Should().Be(false, login);
        (await ScalarAsync("SELECT has_table_privilege('notrelix_operator', 'audit.security_events', 'SELECT')")).Should().Be(false);
    }

    // ───────────────────────── helpers ─────────────────────────

    private sealed record Row(string Kind, Guid UserId, Guid ActorUserId, string Outcome, Guid? SessionId, Guid? WorkspaceId)
    {
        public void ShouldBe(string kind, Guid user, Guid actor)
        {
            (Kind, UserId, ActorUserId, Outcome, WorkspaceId).Should().Be((kind, user, actor, "Succeeded", (Guid?)null));
        }
    }

    private async Task<List<Row>> RowsAsync()
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT substr(event_type, 10), user_id, (metadata_json ->> 'actorUserId')::uuid, outcome, session_id, workspace_id
              FROM audit.security_events WHERE event_type LIKE 'Identity.%' ORDER BY occurred_at, id
            """, owner);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<Row>();
        while (await reader.ReadAsync())
            rows.Add(new Row(reader.GetString(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.IsDBNull(5) ? null : reader.GetGuid(5)));
        return rows;
    }

    private async Task<List<(string Action, Guid ActorUserId, string Text)>> TokenRowsAsync()
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT a.action, a.actor_user_id, row_to_json(a)::text FROM audit.audit_logs a
             WHERE a.action IN ('CreateApiToken', 'RevokeApiToken') AND a.outcome = 'Succeeded' ORDER BY a.occurred_at, a.id
            """, owner);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<(string, Guid, string)>();
        while (await reader.ReadAsync())
            rows.Add((reader.GetString(0), reader.GetGuid(1), reader.GetString(2)));
        return rows;
    }

    private async Task ShouldHoldNoSecretAsync()
    {
        var everything = (string)(await ScalarAsync("SELECT COALESCE(string_agg(row_to_json(e)::text, ' '), '') FROM audit.security_events e"))!;
        everything.Should().NotBeEmpty();
        foreach (var secret in _secrets)
            everything.Should().NotContain(secret);
    }

    private async Task RevokeOneSessionAsync(User who)
    {
        var current = await SeedSessionAsync(who.Id);
        var other = await SeedSessionAsync(who.Id);
        using var client = ClientFor(who, current);
        await Ensure(await client.PostAsync($"/api/v1/auth/sessions/{other}/revoke", null));
    }

    private HttpClient ClientFor(User who, Guid session, bool followRedirects = true)
    {
        var client = _api.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = followRedirects });
        using var scope = _api.Services.CreateScope();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who, session));
        return client;
    }

    private async Task<HttpClient> OperatorClientAsync()
    {
        using var signIn = _api.CreateClient();
        var body = await JsonAsync(await signIn.PostAsJsonAsync("/operator/v1/auth/sign-in", new { email = OperatorEmail, password = OperatorPassword }));
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", body.GetProperty("accessToken").GetString()!);
        return client;
    }

    private async Task<string> ProofAsync(Guid userId, Guid session, StepUpPurpose purpose)
    {
        var proof = $"stepup-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;
        using var scope = _api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IStepUpProofStore>().StoreAsync(
            proof, new StepUpProofPayload(userId, session, purpose, now, now.AddMinutes(5)), TimeSpan.FromMinutes(5));
        _secrets.Add(proof);
        return proof;
    }

    private async Task<Guid> SeedSessionAsync(Guid userId, string? refreshToken = null)
    {
        var now = DateTimeOffset.UtcNow;
        var session = UserSession.Create(userId, RefreshTokenHash.Create(refreshToken ?? $"rt-{Guid.NewGuid():N}"), now.AddDays(30), now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Sessions.Add(session);
        await ctx.SaveChangesAsync();
        return session.Id;
    }

    private async Task<string> PasswordHashAsync() =>
        (string)(await ScalarAsync($"SELECT password_hash FROM identity.users WHERE id = '{_a.User.Id}'"))!;

    private Task FailInsertsAsync(string table, bool fail) => ExecuteAsync(fail
        ? $"""
           CREATE OR REPLACE FUNCTION public.test_fail_insert() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''test failure''; END';
           CREATE TRIGGER test_fail BEFORE INSERT ON {table} FOR EACH ROW EXECUTE FUNCTION public.test_fail_insert();
           """
        : $"DROP TRIGGER test_fail ON {table}; DROP FUNCTION public.test_fail_insert();");

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(sql, owner);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(sql, owner);
        return await command.ExecuteScalarAsync();
    }

    private static async Task Ensure(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        await Ensure(response);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static string TotpCode(string base32Secret)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = base32Secret.TrimEnd('=').ToUpperInvariant()
            .SelectMany(c => Convert.ToString(alphabet.IndexOf(c), 2).PadLeft(5, '0')).ToArray();
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(new string(bits, i * 8, 8), 2)).ToArray();
        var counter = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    private sealed class FakeOAuthOptions : IOAuthOptionsProvider
    {
        public bool IsProviderEnabled(OAuthProvider provider) => provider == OAuthProvider.Google;

        public string GetRedirectUri(OAuthProvider provider) => "http://localhost/api/v1/auth/oauth/google/callback";

        public string GetFrontendSuccessUrl() => "/auth/callback";

        public string GetFrontendFailureUrl() => "/login";

        public string[] GetAllowedReturnOrigins() => [];
    }

    private sealed class FakeGoogle : IOAuthProviderClient
    {
        public Task<OAuthAuthorizationUrlResult> BuildAuthorizationUrlAsync(
            OAuthProvider provider, OAuthAuthorizationRequest request, CancellationToken ct) =>
            Task.FromResult(new OAuthAuthorizationUrlResult(
                $"https://accounts.google.test/o/oauth2/auth?state={Uri.EscapeDataString(request.State)}"));

        public Task<ExternalOAuthProfile> RedeemCodeAsync(
            OAuthProvider provider, OAuthCodeRedemptionRequest request, CancellationToken ct) =>
            Task.FromResult(new ExternalOAuthProfile(
                provider, ProviderSubject, OwnerEmail, EmailVerified: true, "Owner", null, JsonValue.EmptyObject()));
    }
}
