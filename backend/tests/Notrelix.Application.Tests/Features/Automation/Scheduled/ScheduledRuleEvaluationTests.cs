using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Application.Features.Automation;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>UC-AUT-B05: one scheduled occurrence starts one execution, through the same evaluator as every other trigger.</summary>
public class ScheduledRuleEvaluationTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 11, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static N8nAutomationRuleEvaluator Evaluator(TestAutomationDbContext context) =>
        new(context, new IntegrationEventCollector(), new Clock(T0.AddMinutes(1)), Options.Create(new AutomationGuardOptions()));

    private static AutomationRule ScheduledRule(TestAutomationDbContext context, bool enable = true)
    {
        var rule = AutomationRule.Create(
            AccountId, WorkspaceId, "Morning digest",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ScheduleTrigger", """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}"""),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"digest"}""")),
            UserId, T0);
        if (enable) rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static async Task<List<AutomationExecution>> ExecutionsAsync(TestAutomationDbContext context, Guid ruleId)
    {
        await context.SaveChangesAsync();
        return await context.AutomationExecutions.Where(e => e.RuleId == ruleId && e.Status != AutomationExecutionStatus.Skipped).ToListAsync();
    }

    [Fact]
    public async Task OneOccurrence_StartsOneExecution_OnItsOwnTriggerId_AndASecondCallAddsNothing()
    {
        await using var context = NewContext();
        var rule = ScheduledRule(context);
        await context.SaveChangesAsync();
        var occurrence = Guid.CreateVersion7();
        var evaluator = Evaluator(context);

        await evaluator.ExecuteScheduledAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);

        var executions = await ExecutionsAsync(context, rule.Id);
        executions.Should().HaveCount(1, "a second start of the same occurrence finds its trigger and stops");
        executions[0].TriggerId.Should().Be(occurrence);
        executions[0].RuleVersion.Should().Be(rule.ConfigurationVersion, "the execution finishes on the version it started with");
        executions[0].WorkspaceId.Should().Be(WorkspaceId);
    }

    [Fact]
    public async Task ANextOccurrence_StartsAnotherExecution()
    {
        await using var context = NewContext();
        var rule = ScheduledRule(context);
        await context.SaveChangesAsync();
        var evaluator = Evaluator(context);

        await evaluator.ExecuteScheduledAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0.AddDays(1), CancellationToken.None);

        (await ExecutionsAsync(context, rule.Id)).Should().HaveCount(2);
    }

    [Fact]
    public async Task ADisabledScheduledRule_IsNotEvaluated()
    {
        await using var context = NewContext();
        var rule = ScheduledRule(context, enable: false);
        await context.SaveChangesAsync();

        await Evaluator(context).ExecuteScheduledAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);

        (await ExecutionsAsync(context, rule.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task AScheduledRule_NeverRunsInAnotherWorkspace()
    {
        await using var context = NewContext();
        var rule = ScheduledRule(context);
        await context.SaveChangesAsync();
        var otherWorkspace = Guid.CreateVersion7();

        await Evaluator(context).ExecuteScheduledAsync(rule.Id, AccountId, otherWorkspace, Guid.CreateVersion7(), T0, CancellationToken.None);

        (await ExecutionsAsync(context, rule.Id)).Should().BeEmpty("the rule belongs to another workspace's scope");
    }

    [Fact]
    public async Task OnlyTheScheduledRule_IsEvaluated_NotOtherScheduledRulesOfTheWorkspace()
    {
        await using var context = NewContext();
        var first = ScheduledRule(context);
        await context.SaveChangesAsync();
        var second = ScheduledRule(context);
        await context.SaveChangesAsync();

        await Evaluator(context).ExecuteScheduledAsync(first.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);

        (await ExecutionsAsync(context, first.Id)).Should().HaveCount(1);
        (await ExecutionsAsync(context, second.Id)).Should().BeEmpty();
    }
}
