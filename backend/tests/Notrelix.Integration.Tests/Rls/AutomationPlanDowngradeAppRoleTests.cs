using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-AUT-M03 over HTTP on the application role: an account with more rules turned on than its new plan allows keeps all of
/// them running and editable. Only turning on another one is refused, until enough of them are turned off.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationPlanDowngradeAppRoleTests : IAsyncLifetime
{
    private const int FreeLimit = 5;
    private const int TurnedOn = FreeLimit + 2;

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private HttpClient _owner = null!;

    public AutomationPlanDowngradeAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "downgrade@example.com", "Down", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        _owner = _host.CreateClient();
        using var scope = _host.Services.CreateScope();
        _owner.DefaultRequestHeaders.Authorization =
            new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_a.User));
    }

    public Task DisposeAsync()
    {
        _owner.Dispose();
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task RulesOverTheNewLimit_KeepRunningAndStayEditable_AndOnlyTurningOnAnotherIsRefused()
    {
        await AsOwnerAsync(db => db.Subscriptions.Add(
            PlanCatalogSeed.CreateProSubscription(_a.AccountId, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30))));
        var rules = new List<Guid>();
        for (var i = 0; i < TurnedOn; i++)
        {
            rules.Add(await CreateAsync($"Rule {i}"));
            (await SwitchAsync(rules[i], on: true)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        await AsOwnerAsync(async db => (await db.Subscriptions.SingleAsync(s => s.AccountId == _a.AccountId))
            .ChangePlan(PlanCatalogSeed.FreeId, SubscriptionTier.Free, _a.User.Id, DateTimeOffset.UtcNow));

        // What the notice on the page is made of.
        var capability = (await _owner.GetFromJsonAsync<JsonElement>($"/api/v1/workspaces/{_a.WorkspaceId}/billing/capabilities"))
            .EnumerateArray().Single(c => c.GetProperty("code").GetString() == "AUTOMATION_RULE");
        (capability.GetProperty("used").GetInt32(), capability.GetProperty("limit").GetInt32()).Should().Be((TurnedOn, FreeLimit));

        // They run, and one of them can be edited without being turned off.
        (await RunsStartedByOneItemAsync()).Should().Be(TurnedOn);
        (await SendAsync(HttpMethod.Put, $"{Rules}/{rules[0]}", new
        {
            name = "Renamed",
            triggerEvent = "ItemCreated",
            actions = new[] { new { type = "Webhook", configuration = """{"webhookPath":"changed"}""" } },
            expectedVersion = await VersionAsync(rules[0]),
        })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StatusesAsync()).Values.Should().OnlyContain(s => s == AutomationRuleStatus.Active);

        // A new rule can be saved; turning it on is refused with the plan's reason and changes nothing.
        var another = await CreateAsync("One more");
        var refused = await SwitchAsync(another, on: true);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        refused.IsSuccessStatusCode.Should().BeFalse();
        problem.GetProperty("planReason").GetString().Should().Be("limit_reached", problem.GetRawText());
        (await StatusesAsync())[another].Should().Be(AutomationRuleStatus.Draft);

        // One below the limit there is room for one again.
        foreach (var rule in rules.Take(TurnedOn - FreeLimit + 1))
            (await SwitchAsync(rule, on: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SwitchAsync(another, on: true)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>
    /// UC-BIL-I01 and I02 on the application login: two requests for the last slot, a repeat of the winning request, and a delete
    /// sent twice. One slot is taken and given back once; a restored rule takes none until it is turned on.
    /// </summary>
    [Fact]
    public async Task TheLastSlot_IsTakenByOneOfTwoRequests_AndADeletedRuleGivesItBackOnce()
    {
        var rules = new List<Guid>();
        for (var i = 0; i <= FreeLimit; i++) rules.Add(await CreateAsync($"Rule {i}"));
        foreach (var rule in rules.Take(FreeLimit - 1))
            (await SwitchAsync(rule, on: true)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Guid[] racing = [rules[FreeLimit - 1], rules[FreeLimit]];
        string[] keys = [Guid.NewGuid().ToString(), Guid.NewGuid().ToString()];
        var bodies = new[]
        {
            new { isEnabled = true, expectedVersion = await VersionAsync(racing[0]) },
            new { isEnabled = true, expectedVersion = await VersionAsync(racing[1]) },
        };
        Task<HttpResponseMessage> EnableAsync(int i) => SendAsync(HttpMethod.Patch, $"{Rules}/{racing[i]}/enabled", bodies[i], keys[i]);

        var answers = await Task.WhenAll(EnableAsync(0), EnableAsync(1));

        answers.Count(a => a.IsSuccessStatusCode).Should().Be(1, "one slot is left: {0} and {1}", answers[0].StatusCode, answers[1].StatusCode);
        var winner = answers[0].IsSuccessStatusCode ? 0 : 1;
        (await UsedRulesAsync()).Should().Be(FreeLimit);
        (await EnableAsync(winner)).IsSuccessStatusCode.Should().BeTrue("a repeat of the same request answers as before");
        (await UsedRulesAsync()).Should().Be(FreeLimit, "and takes no second slot");

        var url = $"{Rules}/{racing[winner]}";
        (await SendAsync(HttpMethod.Delete, url, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await SendAsync(HttpMethod.Delete, url, null);
        (await UsedRulesAsync()).Should().Be(FreeLimit - 1, "the slot comes back once");

        (await SendAsync(HttpMethod.Post, $"{url}/restore", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await UsedRulesAsync()).Should().Be(FreeLimit - 1, "a restored rule is off and holds no slot");
        (await SwitchAsync(racing[winner], on: true)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await UsedRulesAsync()).Should().Be(FreeLimit);
    }

    private async Task<int> UsedRulesAsync() =>
        (await _owner.GetFromJsonAsync<JsonElement>($"/api/v1/workspaces/{_a.WorkspaceId}/billing/capabilities"))
            .EnumerateArray().Single(c => c.GetProperty("code").GetString() == "AUTOMATION_RULE").GetProperty("used").GetInt32();

    private string Rules => $"/api/v1/workspaces/{_a.WorkspaceId}/automations";

    private async Task<Guid> CreateAsync(string name)
    {
        var created = await SendAsync(HttpMethod.Post, Rules,
            new { name, triggerEvent = "ItemCreated", actionType = "Webhook", configuration = """{"webhookPath":"hook"}""" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return await created.Content.ReadFromJsonAsync<Guid>();
    }

    private async Task<HttpResponseMessage> SwitchAsync(Guid rule, bool on) =>
        await SendAsync(HttpMethod.Patch, $"{Rules}/{rule}/enabled", new { isEnabled = on, expectedVersion = await VersionAsync(rule) });

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body, string? key = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await _owner.SendAsync(request);
    }

    private async Task<int> RunsStartedByOneItemAsync()
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.SetupGet(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);
        var source = Guid.CreateVersion7();
        await AsOwnerAsync(db => new N8nAutomationRuleEvaluator(db, new IntegrationEventCollector(), clock.Object).ExecuteAsync(
            new AutomationTriggerContext(_a.AccountId, _a.WorkspaceId, "ItemCreated", source, _a.User.Id, Guid.NewGuid(), null, DateTimeOffset.UtcNow),
            CancellationToken.None));
        await using var read = OwnerContext();
        return await read.AutomationExecutions.CountAsync(e => e.WorkspaceId == _a.WorkspaceId);
    }

    /// <summary>The version of the rule's definition, the one an edit and a switch are checked against.</summary>
    private async Task<long> VersionAsync(Guid rule)
    {
        await using var db = OwnerContext();
        return await db.AutomationRules.Where(r => r.Id == rule).Select(r => r.ConfigurationVersion).SingleAsync();
    }

    private async Task<Dictionary<Guid, AutomationRuleStatus>> StatusesAsync()
    {
        await using var db = OwnerContext();
        return await db.AutomationRules.Where(r => r.WorkspaceId == _a.WorkspaceId).ToDictionaryAsync(r => r.Id, r => r.Status);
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
