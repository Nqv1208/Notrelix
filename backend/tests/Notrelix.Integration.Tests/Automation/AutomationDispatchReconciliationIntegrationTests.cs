using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Automation;

/// <summary>
/// UC-INT-F07: a run whose process ended during the provider call gets an outcome by itself, from the send's own record when
/// there is one, and nothing is sent. Runs on the worker login with row-level security enforced, across two workspaces.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationDispatchReconciliationIntegrationTests : IAsyncLifetime
{
    private const string Slack = "SlackMessage";
    private const string Webhook = "Webhook";
    private static readonly TimeSpan Old = TimeSpan.FromMinutes(20);

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _worker = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public AutomationDispatchReconciliationIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _worker = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "worker" });
        _a = await AppRoleTenants.SeedAsync(_fixture, "reconcile-a@example.com", "Reca", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "reconcile-b@example.com", "Recb", "hash");
    }

    public Task DisposeAsync()
    {
        _worker.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task InterruptedRuns_TakeTheOutcomeOnRecord_AndEndAsUnknownWithoutOne()
    {
        var posted = await RunAsync(_a, Slack, Old, log => log.RecordDelivered(200, DateTimeOffset.UtcNow));
        var refused = await RunAsync(
            _b, Slack, Old, log => log.RecordRetrying(429, OutboundDeliveryFailureClass.RateLimited, DateTimeOffset.UtcNow));
        var silent = await RunAsync(_a, Slack, Old, _ => { });
        var webhook = await RunAsync(_b, Webhook, Old);
        var inFlight = await RunAsync(_a, Webhook, TimeSpan.FromSeconds(10));
        var boardAction = await RunAsync(_a, "NotifyMember", Old);

        (await SweepAsync()).Should().Be(4);

        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        var runs = await owner.AutomationExecutions.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(e => e.Id);
        runs[posted].Status.Should().Be(AutomationExecutionStatus.Succeeded, "Slack had answered ok before the process ended");
        (runs[refused].Status, runs[refused].FailureClass).Should().Be(
            (AutomationExecutionStatus.Failed, AutomationFailureClass.TargetRejected), "a rate-limited message was not posted");
        (runs[silent].Status, runs[silent].FailureClass).Should().Be((AutomationExecutionStatus.Failed, AutomationFailureClass.OutcomeUnknown));
        (runs[webhook].Status, runs[webhook].FailureClass).Should().Be((AutomationExecutionStatus.Failed, AutomationFailureClass.OutcomeUnknown));
        runs[inFlight].Status.Should().Be(AutomationExecutionStatus.Running, "its call may still be answered");
        runs[boardAction].Status.Should().Be(AutomationExecutionStatus.Running, "it calls no provider");

        var log = await owner.OutboundDeliveryLog.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == silent);
        (log.Status, log.FailureClass).Should().Be((OutboundDeliveryStatus.Failed, OutboundDeliveryFailureClass.OutcomeUnknown));

        (await SweepAsync()).Should().Be(0);
    }

    [Fact]
    public async Task BoardActionsThatNeverEnded_DoNotHideTheProviderRunsBehindThem()
    {
        await RunAsync(_a, "NotifyMember", Old + TimeSpan.FromMinutes(5), count: AutomationDispatchReconciler.BatchSize);
        await RunAsync(_b, Webhook, Old);

        (await SweepAsync()).Should().Be(1);
    }

    private async Task<int> SweepAsync()
    {
        await using var scope = _worker.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AutomationDispatchReconciler>().RunOnceAsync(CancellationToken.None);
    }

    /// <summary>
    /// A run in progress since <paramref name="age"/>, or <paramref name="count"/> runs of one rule; a Slack send also has a
    /// delivery log row with one started attempt.
    /// </summary>
    private async Task<Guid> RunAsync(
        AppRoleTenant tenant, string action, TimeSpan age, Action<OutboundDeliveryLogEntry>? log = null, int count = 1)
    {
        var at = DateTimeOffset.UtcNow - age;
        var configuration = AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ItemCreated"),
            AutomationActionDefinition.Create(action, action == Webhook
                ? """{"webhookPath":"hook"}"""
                : $$"""{"connectionId":"{{Guid.CreateVersion7()}}","channel":"#ops","text":"Shipped","userId":"{{tenant.User.Id}}"}"""));
        var rule = AutomationRule.Create(tenant.AccountId, tenant.WorkspaceId, "rule", configuration, tenant.User.Id, at);
        var runs = Enumerable.Range(0, count).Select(_ => AutomationExecution.Create(
            tenant.AccountId, tenant.WorkspaceId, rule.Id, Guid.CreateVersion7(), at, null, 0, rule.ConfigurationVersion,
            AutomationRuleSnapshot.From(rule).Serialize())).ToList();
        runs.ForEach(r => r.Start(at));
        var run = runs[0];

        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        owner.AutomationRules.Add(rule);
        owner.AutomationExecutions.AddRange(runs);
        if (log is not null)
        {
            var connection = IntegrationConnection.Create(tenant.AccountId, tenant.WorkspaceId, IntegrationProvider.Slack, tenant.User.Id, at);
            var entry = OutboundDeliveryLogEntry.Create(
                run.Id, tenant.AccountId, tenant.WorkspaceId, connection.Id, "automation.slack_message", at);
            entry.StartAttempt(1, at);
            log(entry);
            owner.IntegrationConnections.Add(connection);
            owner.OutboundDeliveryLog.Add(entry);
        }
        await owner.SaveChangesAsync();
        return run.Id;
    }
}
