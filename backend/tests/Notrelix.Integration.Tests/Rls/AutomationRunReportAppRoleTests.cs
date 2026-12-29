using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The automation run outcome report on the application role over real PostgreSQL: two failed and eight successful runs read as a 20
/// percent failure rate with the failed ones grouped by class, a skipped, a queued and an older-than-the-window run are not counted, a
/// rule can narrow the report, a Member is refused, and another workspace's runs never show (nor can its Owner read this workspace).
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationRunReportAppRoleTests : IAsyncLifetime
{
    private static readonly HttpStatusCode[] Refusals = [HttpStatusCode.Forbidden, HttpStatusCode.NotFound];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;

    public AutomationRunReportAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "autorun-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "autorun-b@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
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

    private static string Report(Guid workspaceId, string query = "") => $"/api/v1/workspaces/{workspaceId}/automation-report{query}";

    private async Task<Guid> SeedAsync(AppRoleTenant tenant, int succeeded, int failed, DateTimeOffset startedAt)
    {
        var rule = AutomationRule.Create(
            tenant.AccountId, tenant.WorkspaceId, "Rule", AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemMovedToGroup", $$"""{"groupId":"{{Guid.NewGuid()}}"}"""),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"group-moved"}""")),
            tenant.User.Id, startedAt);
        rule.Enable(tenant.User.Id, startedAt);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AutomationRules.Add(rule);
        for (var i = 0; i < succeeded + failed; i++)
        {
            var run = AutomationExecution.Create(tenant.AccountId, tenant.WorkspaceId, rule.Id, Guid.NewGuid(), startedAt);
            run.Start(startedAt);
            if (i < succeeded) run.Succeed(startedAt.AddSeconds(1));
            else run.Fail(i % 2 == 0 ? AutomationFailureClass.TargetGone : AutomationFailureClass.PermissionRevoked, "failed", startedAt.AddSeconds(1));
            ctx.AutomationExecutions.Add(run);
        }

        // Not runs: a queued one, and a skipped one (conditions not met).
        ctx.AutomationExecutions.Add(AutomationExecution.Create(tenant.AccountId, tenant.WorkspaceId, rule.Id, Guid.NewGuid(), startedAt));
        ctx.AutomationExecutions.Add(AutomationExecution.CreateSkipped(
            tenant.AccountId, tenant.WorkspaceId, rule.Id, Guid.NewGuid(), startedAt, null, null, startedAt));
        await ctx.SaveChangesAsync();
        return rule.Id;
    }

    [Fact]
    public async Task TwoFailedAndEightSuccessfulRunsReadAsTwentyPercent_AndOnlyRunsInsideTheWindowCount()
    {
        var rule = await SeedAsync(_a, succeeded: 8, failed: 2, DateTimeOffset.UtcNow.AddHours(-1));
        await SeedAsync(_a, succeeded: 5, failed: 5, DateTimeOffset.UtcNow.AddDays(-7 * 30));
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(_a.User, factory);

        var body = await owner.GetFromJsonAsync<JsonElement>(Report(_a.WorkspaceId));

        body.GetProperty("runs").GetInt32().Should().Be(10);
        body.GetProperty("succeeded").GetInt32().Should().Be(8);
        body.GetProperty("failed").GetInt32().Should().Be(2);
        body.GetProperty("failureRatePercent").GetInt32().Should().Be(20);
        body.GetProperty("failuresByCategory").EnumerateArray().Select(c => c.GetProperty("runs").GetInt32()).Sum().Should().Be(2);

        var narrowed = await owner.GetFromJsonAsync<JsonElement>(Report(_a.WorkspaceId, $"?ruleId={rule}&weeks=4"));
        narrowed.GetProperty("runs").GetInt32().Should().Be(10);
        var other = await owner.GetFromJsonAsync<JsonElement>(Report(_a.WorkspaceId, $"?ruleId={Guid.NewGuid()}"));
        other.GetProperty("runs").GetInt32().Should().Be(0);
        other.GetProperty("failureRatePercent").ValueKind.Should().Be(JsonValueKind.Null);
        (await owner.GetAsync(Report(_a.WorkspaceId, "?weeks=27"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AMemberIsRefused_AndAnotherWorkspacesRunsNeverShow()
    {
        await SeedAsync(_b, succeeded: 4, failed: 1, DateTimeOffset.UtcNow.AddHours(-1));
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var member = ClientFor(_member, factory);
        using var ownerA = ClientFor(_a.User, factory);
        using var ownerB = ClientFor(_b.User, factory);

        (await member.GetAsync(Report(_a.WorkspaceId))).StatusCode.Should().BeOneOf(Refusals);
        var empty = await ownerA.GetFromJsonAsync<JsonElement>(Report(_a.WorkspaceId));
        empty.GetProperty("runs").GetInt32().Should().Be(0, "B's runs are not A's");
        (await ownerA.GetAsync(Report(_b.WorkspaceId))).StatusCode.Should().BeOneOf(Refusals);
        (await ownerB.GetFromJsonAsync<JsonElement>(Report(_b.WorkspaceId))).GetProperty("runs").GetInt32().Should().Be(5);
    }
}
