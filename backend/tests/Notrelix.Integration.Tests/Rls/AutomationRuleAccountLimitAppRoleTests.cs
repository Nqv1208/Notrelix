using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Billing;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-BIL-I01 and I02 over HTTP on the application login: the plan's automation-rule limit holds for the account as a whole,
/// whichever of its workspaces a rule is switched on in.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationRuleAccountLimitAppRoleTests : IAsyncLifetime
{
    private const int FreeLimit = 5;

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private HttpClient _owner = null!;
    private Guid _first;
    private Guid _second;

    public AutomationRuleAccountLimitAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "account-rules@example.com", "Acc", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        _first = _a.WorkspaceId;
        _second = await AddWorkspaceAsync(_a.User);
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        _owner = ClientFor(_a.User);
    }

    public Task DisposeAsync()
    {
        _owner.Dispose();
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task TwoWorkspaces_ShareTheAccountsLimit_AndARuleSwitchedOffInOneFreesASlotForTheOther()
    {
        var inFirst = await SwitchedOnAsync(_first, 3);
        var inSecond = await SwitchedOnAsync(_second, 2);

        var extra = await CreateAsync(_owner, _first, "Extra");
        await ShouldBeRefusedAsync(await SwitchAsync(_owner, _first, extra, on: true));
        await ShouldBeRefusedAsync(await SwitchAsync(_owner, _second, await CreateAsync(_owner, _second, "Extra 2"), on: true));
        (await UsedRulesAsync(_first)).Should().Be(FreeLimit);
        (await UsedRulesAsync(_second)).Should().Be(FreeLimit, "the page shows the account's number in every workspace");

        // Another account is not affected.
        var other = await AppRoleTenants.SeedAsync(_fixture, "other-rules@example.com", "Oth", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, other);
        using var otherClient = ClientFor(other.User);
        var theirs = await CreateAsync(otherClient, other.WorkspaceId, "Theirs");
        (await SwitchAsync(otherClient, other.WorkspaceId, theirs, on: true)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await SwitchAsync(_owner, _second, inSecond[0], on: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var key = Guid.NewGuid().ToString();
        var body = new { isEnabled = true, expectedVersion = await VersionAsync(extra) };
        (await SendAsync(_owner, HttpMethod.Patch, $"{Rules(_first)}/{extra}/enabled", body, key)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(_owner, HttpMethod.Patch, $"{Rules(_first)}/{extra}/enabled", body, key)).IsSuccessStatusCode.Should().BeTrue();
        (await UsedRulesAsync(_first)).Should().Be(FreeLimit, "a repeat takes no second slot");

        (await SendAsync(_owner, HttpMethod.Delete, $"{Rules(_first)}/{inFirst[0]}", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await UsedRulesAsync(_second)).Should().Be(FreeLimit - 1);
    }

    [Fact]
    public async Task TwoWorkspacesRacingForTheLastSlot_ExactlyOneWins()
    {
        await SwitchedOnAsync(_first, FreeLimit - 1);
        var racing = new[] { (_first, await CreateAsync(_owner, _first, "A")), (_second, await CreateAsync(_owner, _second, "B")) };
        var bodies = new[]
        {
            new { isEnabled = true, expectedVersion = await VersionAsync(racing[0].Item2) },
            new { isEnabled = true, expectedVersion = await VersionAsync(racing[1].Item2) },
        };

        // Holds the account's rule lock until both requests wait for it, so they really overlap.
        await using var holder = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString);
        await holder.OpenAsync();
        await using var hold = await holder.BeginTransactionAsync();
        await LockAccountRulesAsync(holder);

        var requests = racing.Select((r, i) =>
            SendAsync(_owner, HttpMethod.Patch, $"{Rules(r.Item1)}/{r.Item2}/enabled", bodies[i])).ToArray();
        await WaitForLockWaitersAsync(2);
        await hold.CommitAsync();
        var answers = await Task.WhenAll(requests);

        answers.Count(a => a.IsSuccessStatusCode).Should().Be(1, "{0} and {1}", answers[0].StatusCode, answers[1].StatusCode);
        await ShouldBeRefusedAsync(answers.Single(a => !a.IsSuccessStatusCode));
        (await UsedRulesAsync(_first)).Should().Be(FreeLimit);
    }

    [Fact]
    public async Task AnOwnerOfOneWorkspaceOnly_IsRefusedByTheOthersUse_AndLearnsNothingAboutThem()
    {
        var hidden = await SwitchedOnAsync(_first, FreeLimit);
        var user = await AppRoleUsers.AddAsync(_fixture, "second-only@example.com", "Second", "hash");
        await AddMembershipAsync(user, _second);
        using var client = ClientFor(user);
        var rule = await CreateAsync(client, _second, "Mine");

        var refused = await SwitchAsync(client, _second, rule, on: true);

        await ShouldBeRefusedAsync(refused);
        var text = await refused.Content.ReadAsStringAsync();
        text.Should().NotContain(_first.ToString()).And.NotContain(hidden[0].ToString()).And.NotContain("Acc WS");
    }

    [Fact]
    public async Task RulesOfADeletedWorkspace_TakeNoSlot_AndARestoreKeepsThemWithoutRoomForMore()
    {
        await SwitchedOnAsync(_second, FreeLimit);
        await ChangeWorkspaceAsync(_second, w => w.Delete(_a.User.Id, DateTimeOffset.UtcNow));

        (await UsedRulesAsync(_first)).Should().Be(0);
        await SwitchedOnAsync(_first, FreeLimit);

        // What the cancel notice would name agrees with the count.
        (await NamedRuleSlotsAsync()).Should().Be(FreeLimit);

        // Restored, the account is over its limit: everything stays on and only another one is refused.
        await ChangeWorkspaceAsync(_second, w => w.Restore(_a.User.Id, DateTimeOffset.UtcNow));
        (await UsedRulesAsync(_first)).Should().Be(FreeLimit * 2);
        await ShouldBeRefusedAsync(await SwitchAsync(_owner, _first, await CreateAsync(_owner, _first, "More"), on: true));
        await using var db = OwnerContext();
        (await db.AutomationRules.CountAsync(r => r.AccountId == _a.AccountId && r.Status == AutomationRuleStatus.Active))
            .Should().Be(FreeLimit * 2);
    }

    [Theory]
    // A grant for one workspace below the plan caps that workspace and adds no room to the account.
    [InlineData(2, 0, 2)]
    [InlineData(2, 4, 1)]
    // A grant above the plan lets that workspace go up to its own number.
    [InlineData(7, 4, 7)]
    public async Task AGrantForOneWorkspace_AppliesToThatWorkspace(int grant, int onElsewhere, int roomThere)
    {
        await AsOwnerAsync(db => db.Entitlements.Add(Entitlement.Create(
            _a.AccountId, FeatureCode.Create("AUTOMATION_RULE"), grant, EntitlementSource.Subscription, DateTimeOffset.UtcNow,
            EntitlementTargetScope.Workspace, _second)));
        await SwitchedOnAsync(_first, onElsewhere);

        await SwitchedOnAsync(_second, roomThere);

        await ShouldBeRefusedAsync(await SwitchAsync(_owner, _second, await CreateAsync(_owner, _second, "Over"), on: true));
    }

    private HttpClient ClientFor(User user)
    {
        var client = _host.CreateClient();
        using var scope = _host.Services.CreateScope();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(user));
        return client;
    }

    private async Task<Guid> AddWorkspaceAsync(User owner)
    {
        var workspace = Workspace.Create(_a.AccountId, owner.Id, "Second WS", $"ws2-{Guid.NewGuid():N}"[..16], DateTimeOffset.UtcNow);
        await AsOwnerAsync(db => db.Workspaces.Add(workspace));
        await AddMembershipAsync(owner, workspace.Id);
        return workspace.Id;
    }

    private Task AddMembershipAsync(User user, Guid workspaceId) => AsOwnerAsync(db =>
    {
        var now = DateTimeOffset.UtcNow;
        db.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, workspaceId, user.Id, WorkspaceRole.Owner, _a.User.Id, now));
        db.AccessGrants.Add(new AccessGrant(
            accountId: _a.AccountId, workspaceId: workspaceId, userId: user.Id, sourceContext: "Workspace",
            membershipStatus: "Active", roleCodes: ["Owner"], permissionCodes: [], isAccountAdmin: false,
            isWorkspaceAdmin: true, grantedAt: now));
    });

    private Task ChangeWorkspaceAsync(Guid workspaceId, Action<Workspace> change) => AsOwnerAsync(async db =>
        change(await db.Workspaces.IgnoreQueryFilters().SingleAsync(w => w.Id == workspaceId)));

    private static string Rules(Guid workspaceId) => $"/api/v1/workspaces/{workspaceId}/automations";

    private async Task<List<Guid>> SwitchedOnAsync(Guid workspaceId, int count)
    {
        var rules = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            rules.Add(await CreateAsync(_owner, workspaceId, $"Rule {Guid.NewGuid():N}"[..20]));
            var answer = await SwitchAsync(_owner, workspaceId, rules[i], on: true);
            answer.StatusCode.Should().Be(HttpStatusCode.NoContent, await answer.Content.ReadAsStringAsync());
        }

        return rules;
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid workspaceId, string name)
    {
        var created = await SendAsync(client, HttpMethod.Post, Rules(workspaceId),
            new { name, triggerEvent = "ItemCreated", actionType = "Webhook", configuration = """{"webhookPath":"hook"}""" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return await created.Content.ReadFromJsonAsync<Guid>();
    }

    private async Task<HttpResponseMessage> SwitchAsync(HttpClient client, Guid workspaceId, Guid rule, bool on) =>
        await SendAsync(client, HttpMethod.Patch, $"{Rules(workspaceId)}/{rule}/enabled",
            new { isEnabled = on, expectedVersion = await VersionAsync(rule) });

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, object? body, string? key = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage answer)
    {
        answer.IsSuccessStatusCode.Should().BeFalse();
        var problem = await answer.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("planReason").GetString().Should().Be("limit_reached", problem.GetRawText());
    }

    private async Task<int> UsedRulesAsync(Guid workspaceId) =>
        (await _owner.GetFromJsonAsync<JsonElement>($"/api/v1/workspaces/{workspaceId}/billing/capabilities"))
            .EnumerateArray().Single(c => c.GetProperty("code").GetString() == "AUTOMATION_RULE").GetProperty("used").GetInt32();

    private async Task LockAccountRulesAsync(Npgsql.NpgsqlConnection connection)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"billing.capacity-admission:{_a.AccountId:N}"));
        await using var take = new Npgsql.NpgsqlCommand("SELECT pg_advisory_xact_lock(@key)", connection);
        take.Parameters.AddWithValue("key", System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(hash));
        await take.ExecuteNonQueryAsync();
    }

    private async Task WaitForLockWaitersAsync(int count)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var waiting = new Npgsql.NpgsqlCommand(
            "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted", connection);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while ((long)(await waiting.ExecuteScalarAsync(deadline.Token))! < count)
            await Task.Delay(20, deadline.Token);
    }

    private async Task<long> NamedRuleSlotsAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT set_config('app.current_user_id', @user, true), set_config('app.current_account_id', @account, true), " +
            "set_config('app.current_workspace_id', @workspace, true)", connection);
        command.Parameters.AddWithValue("user", _a.User.Id.ToString());
        command.Parameters.AddWithValue("account", _a.AccountId.ToString());
        command.Parameters.AddWithValue("workspace", _first.ToString());
        await command.ExecuteNonQueryAsync();
        command.CommandText = "SELECT count(*) FROM ops.billing_rule_slot_order(@a, @w)";
        command.Parameters.AddWithValue("a", _a.AccountId);
        command.Parameters.AddWithValue("w", _first);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> VersionAsync(Guid rule)
    {
        await using var db = OwnerContext();
        return await db.AutomationRules.Where(r => r.Id == rule).Select(r => r.ConfigurationVersion).SingleAsync();
    }

    private ApplicationDbContext OwnerContext()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        return _fixture.CreateOwnerContext(system);
    }

    private Task AsOwnerAsync(Action<ApplicationDbContext> change) => AsOwnerAsync(db =>
    {
        change(db);
        return Task.CompletedTask;
    });

    private async Task AsOwnerAsync(Func<ApplicationDbContext, Task> change)
    {
        await using var db = OwnerContext();
        await change(db);
        await db.SaveChangesAsync();
    }
}
