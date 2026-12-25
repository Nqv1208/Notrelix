using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Notrelix.API;
using Notrelix.API.Endpoints.Health;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Operators;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Operators;

/// <summary>
/// The operator sees whether the rules of all tenants run in time, why runs fail and why rules were stopped, and the
/// worker's health check raises the alert on the same queue. Both read under their own enforced login. The answer holds
/// codes, counts and ages, and never a tenant, a rule or a sentence that was stored for one.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OperatorAutomationHealthIntegrationTests : IAsyncLifetime
{
    private const string OperatorEmail = "automation-ops@notrelix.test";
    private const string OperatorPassword = "Operator-Pass-12345";
    private const string Path = "/operator/v1/automation/health";
    private const string Secret = "tenant content";

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _api = null!;
    private WebApplicationFactory<Program> _worker = null!;
    private AppRoleTenant _tenant = null!;
    private HttpClient _operator = null!;

    public OperatorAutomationHealthIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _api = Host("api");
        _worker = Host("worker");

        string hash;
        using (var scope = _api.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(OperatorPassword);
        await using (var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext()))
        {
            owner.OperatorAccounts.Add(OperatorAccount.Create(OperatorEmail, "Ops", hash, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        _tenant = await AppRoleTenants.SeedAsync(_fixture, "automation-tenant@example.com", "Autotenant", "hash");

        using var signIn = _api.CreateClient();
        var response = await signIn.PostAsJsonAsync("/operator/v1/auth/sign-in", new { email = OperatorEmail, password = OperatorPassword });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        _operator = _api.CreateClient();
        _operator.DefaultRequestHeaders.Authorization =
            new("Bearer", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!);
    }

    public Task DisposeAsync()
    {
        _operator.Dispose();
        _api.Dispose();
        _worker.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Host(string role) => AppRoleHost.CreateFactory(
        _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = role });

    [Fact]
    public async Task AGrowingQueue_RaisesTheAlert_AndClearsWhenTheRunsHaveFinished()
    {
        var idle = await HealthAsync();
        State(idle).Should().Be("Current");
        (await AlertAsync()).Status.Should().Be(HealthStatus.Healthy);

        var rule = await RuleAsync();
        var young = await RunAsync(rule, TimeSpan.FromSeconds(20));
        State(await HealthAsync()).Should().Be("Current", "a run takes a moment");
        (await AlertAsync()).Status.Should().Be(HealthStatus.Healthy);

        var late = await RunAsync(rule, TimeSpan.FromMinutes(10));
        var lagging = await HealthAsync();
        State(lagging).Should().Be("Lagging");
        lagging.GetProperty("queued").GetInt32().Should().Be(2);
        lagging.GetProperty("queuedSeconds").GetInt64().Should().BeInRange(600, 700);
        (await AlertAsync()).Status.Should().Be(HealthStatus.Degraded);

        var stuck = await RunAsync(rule, TimeSpan.FromHours(2), (run, at) => run.Start(at));
        var stalled = await HealthAsync();
        State(stalled).Should().Be("Stalled");
        stalled.GetProperty("running").GetInt32().Should().Be(1);
        stalled.GetProperty("runningSeconds").GetInt64().Should().BeInRange(7200, 7300);
        var alert = await AlertAsync();
        alert.Status.Should().Be(HealthStatus.Unhealthy);
        alert.Description.Should().Contain("2 queued, the oldest for 10.").And.Contain("1 running, the oldest for 120.");
        alert.Tags.Should().NotContain(RuntimeHealthTags.Ready, "a backlog does not stop the worker from working");

        await OwnerAsync($"UPDATE automation.automation_executions SET status = 'Succeeded', finished_at = now() WHERE id IN ('{young}', '{late}', '{stuck}')");
        var after = await HealthAsync();
        State(after).Should().Be("Current");
        after.GetProperty("succeeded").GetInt32().Should().Be(3);
        (await AlertAsync()).Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Failures_AreCountedByClass_ForTheLastDayOnly()
    {
        var rule = await RuleAsync();
        await RunAsync(rule, TimeSpan.FromHours(1), (run, at) => { run.Start(at); run.Succeed(at); });
        await RunAsync(rule, TimeSpan.FromHours(1), Fail(AutomationFailureClass.TargetGone));
        await RunAsync(rule, TimeSpan.FromHours(2), Fail(AutomationFailureClass.TargetGone));
        await RunAsync(rule, TimeSpan.FromHours(3), Fail(AutomationFailureClass.OutcomeUnknown));
        await RunAsync(rule, TimeSpan.FromHours(30), Fail(AutomationFailureClass.TargetRejected));

        var health = await HealthAsync();

        health.GetProperty("succeeded").GetInt32().Should().Be(1);
        health.GetProperty("failed").GetInt32().Should().Be(3);
        Counts(health, "failures").Should().Equal(("target_gone", 2), ("outcome_unknown", 1));
    }

    [Fact]
    public async Task StoppedRules_AreCountedByCode_AndTheStoredSentenceStaysBehind()
    {
        await RuleAsync(); // running
        await RuleAsync("Disabled", null); // a person switched it off
        await RuleAsync("Disabled", "The rule's board was archived.");
        await RuleAsync("Disabled", "Disabled after 5 consecutive failed executions.");
        await RuleAsync("Disabled", "Disabled after 10 consecutive failed executions.");
        await RuleAsync("Disabled", $"A validation message with {Secret}");

        Counts(await HealthAsync(), "stoppedRules").Should().Equal(("repeated_failures", 2), ("board_archived", 1), ("other", 1));
    }

    [Fact]
    public async Task OnlyAnOperatorReadsIt_AndNoLoginGainsTheTablesBehindIt()
    {
        using var tenant = _api.CreateClient();
        using (var scope = _api.Services.CreateScope())
            tenant.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_tenant.User));
        (await tenant.GetAsync(Path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        const string function = "operators.automation_health(timestamptz, text[], text[])";
        foreach (var login in new[] { "notrelix_app", "notrelix_auth", "notrelix_worker", "notrelix_support_readonly" })
            (await ScalarAsync($"SELECT has_function_privilege('{login}', '{function}', 'EXECUTE') OR has_schema_privilege('{login}', 'operators', 'USAGE')"))
                .Should().Be(false, login);
        (await ScalarAsync($"SELECT has_function_privilege('notrelix_operator', '{function}', 'EXECUTE')")).Should().Be(true);
        (await ScalarAsync("""
            SELECT has_table_privilege('notrelix_operator', 'automation.automation_executions', 'SELECT')
                OR has_table_privilege('notrelix_operator', 'automation.automation_rules', 'SELECT')
            """)).Should().Be(false);

        await using var app = new NpgsqlConnection(_fixture.AppConnectionString);
        await app.OpenAsync();
        await using var call = new NpgsqlCommand("SELECT * FROM operators.automation_health(now(), '{}', '{}')", app);
        (await FluentActions.Awaiting(() => call.ExecuteNonQueryAsync()).Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    private static Action<AutomationExecution, DateTimeOffset> Fail(AutomationFailureClass failure) => (run, at) =>
    {
        run.Start(at);
        run.Fail(failure, Secret, at);
    };

    private async Task<Guid> RuleAsync(string status = "Active", string? reason = null)
    {
        var configuration = AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ItemCreated", "{}"),
            AutomationActionDefinition.Create("NotifyMember", $$"""{"userId":"{{_tenant.User.Id}}"}"""));
        var rule = AutomationRule.Create(
            _tenant.AccountId, _tenant.WorkspaceId, Secret, configuration, _tenant.User.Id, DateTimeOffset.UtcNow, _tenant.BoardId);
        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        owner.AutomationRules.Add(rule);
        await owner.SaveChangesAsync();
        await OwnerAsync("UPDATE automation.automation_rules SET status = @status, disabled_reason = @reason WHERE id = @id",
            ("status", status), ("reason", (object?)reason ?? DBNull.Value), ("id", rule.Id));
        return rule.Id;
    }

    private async Task<Guid> RunAsync(Guid rule, TimeSpan age, Action<AutomationExecution, DateTimeOffset>? state = null)
    {
        var at = DateTimeOffset.UtcNow - age;
        var run = AutomationExecution.Create(_tenant.AccountId, _tenant.WorkspaceId, rule, Guid.NewGuid(), at);
        run.SetPayload($$"""{"title":"{{Secret}}"}""");
        state?.Invoke(run, at);
        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        owner.AutomationExecutions.Add(run);
        await owner.SaveChangesAsync();
        return run.Id;
    }

    private async Task<HealthReportEntry> AlertAsync() =>
        (await _worker.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(c => c.Name == "automation")).Entries["automation"];

    private async Task<JsonElement> HealthAsync()
    {
        var response = await _operator.GetAsync(Path);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        body.Should().NotContain(_tenant.WorkspaceId.ToString()).And.NotContain(_tenant.AccountId.ToString())
            .And.NotContain(_tenant.User.Id.ToString()).And.NotContain(Secret).And.NotContain("consecutive");
        return JsonDocument.Parse(body).RootElement;
    }

    private static string State(JsonElement health) => health.GetProperty("state").GetString()!;

    private static IEnumerable<(string, int)> Counts(JsonElement health, string list) => health.GetProperty(list).EnumerateArray()
        .Select(c => (c.GetProperty("code").GetString()!, c.GetProperty("count").GetInt32()));

    private Task OwnerAsync(string sql, params (string Name, object Value)[] values) => ScalarAsync(sql, values);

    private async Task<object?> ScalarAsync(string sql, params (string Name, object Value)[] values)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        foreach (var (name, value) in values)
            command.Parameters.AddWithValue(name, value);
        return await command.ExecuteScalarAsync();
    }
}
