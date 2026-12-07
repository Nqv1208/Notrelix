using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Features.Automation;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>
/// AUT-020 fire-time check: a runner whose role lost the permission a rule's actions need does not get an execution,
/// and the rule is switched off with the reason. A runner who still holds it fires as before.
/// </summary>
public class RunnerPermissionTests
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
        new(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule WebhookRule(TestAutomationDbContext context, string trigger, string? triggerConfiguration)
    {
        var rule = AutomationRule.Create(
            AccountId, WorkspaceId, "Digest",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create(trigger, triggerConfiguration),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"digest"}""")),
            UserId, T0);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        return rule;
    }

    /// <summary>The runner's membership in the workspace: active, with the given built-in role.</summary>
    private static AutomationRuleStanding Standing(string role)
    {
        var members = new Mock<IWorkspaceMemberFacts>();
        members.Setup(m => m.FindAsync(WorkspaceId, UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkspaceMemberFact(UserId, role, true));
        return new AutomationRuleStanding(new AutomationExecutorAuthority(new Mock<IWorkActionPort>().Object), members.Object);
    }

    private static N8nAutomationRuleEvaluator Evaluator(TestAutomationDbContext context, IIntegrationEventCollector events, string role) =>
        new(context, events, new Clock(T0.AddMinutes(1)), Options.Create(new AutomationGuardOptions()), null, null, null, null, Standing(role));

    private static AutomationTriggerContext ItemCreated() =>
        new(AccountId, WorkspaceId, "ItemCreated", Guid.CreateVersion7(), UserId, Guid.CreateVersion7(), null, T0.AddMinutes(30));

    [Fact]
    public async Task AnEventRuleWhoseRunnerIsStillAnAdmin_FiresOnce()
    {
        await using var context = NewContext();
        var rule = WebhookRule(context, "ItemCreated", "{}");
        await context.SaveChangesAsync();
        var events = new IntegrationEventCollector();

        await Evaluator(context, events, "Admin").ExecuteAsync(ItemCreated(), CancellationToken.None);
        await context.SaveChangesAsync();

        var runs = await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync();
        runs.Should().ContainSingle().Which.Status.Should().NotBe(AutomationExecutionStatus.Skipped);
        events.CapturePending().Events.OfType<Notrelix.Application.Events.Automation.N8nDispatchRequestedV1>().Should().ContainSingle();
    }

    [Fact]
    public async Task AnEventRuleWhoseRunnerWasDemotedToMember_DoesNotFire_AndIsSwitchedOff()
    {
        await using var context = NewContext();
        var rule = WebhookRule(context, "ItemCreated", "{}");
        await context.SaveChangesAsync();
        var events = new IntegrationEventCollector();

        await Evaluator(context, events, "Member").ExecuteAsync(ItemCreated(), CancellationToken.None);
        await context.SaveChangesAsync();

        (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync()).Should().BeEmpty();
        events.CapturePending().Events.Should().BeEmpty("nothing is dispatched to the external system");
        var stored = await context.AutomationRules.AsNoTracking().SingleAsync(r => r.Id == rule.Id);
        stored.Status.Should().Be(AutomationRuleStatus.Disabled);
        stored.DisabledReason.Should().Be(AutomationRuleStanding.RunnerNoLongerPermittedReason);
    }

    [Fact]
    public async Task AScheduledRuleWhoseRunnerWasDemotedToMember_IsNotFired_AndIsStoppedWithTheReason()
    {
        await using var context = NewContext();
        var rule = WebhookRule(context, "ScheduleTrigger", """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""");
        await context.SaveChangesAsync();
        var events = new IntegrationEventCollector();

        // The sweep asks the same shared check before it fires (and disables the rule when it fails).
        var stop = await Standing("Member").FindStopReasonAsync(rule, CancellationToken.None);
        stop.Should().Be(AutomationRuleStanding.RunnerNoLongerPermittedReason);
        await Evaluator(context, events, "Member").ExecuteScheduledAsync(
            rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);
        await context.SaveChangesAsync();

        (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync()).Should().BeEmpty();
        events.CapturePending().Events.Should().BeEmpty();
    }

    [Fact]
    public async Task AScheduledRuleWhoseRunnerStillHoldsTheActions_IsNotStopped()
    {
        await using var context = NewContext();
        var rule = WebhookRule(context, "ScheduleTrigger", """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""");
        await context.SaveChangesAsync();

        (await Standing("Owner").FindStopReasonAsync(rule, CancellationToken.None)).Should().BeNull();
    }
}
