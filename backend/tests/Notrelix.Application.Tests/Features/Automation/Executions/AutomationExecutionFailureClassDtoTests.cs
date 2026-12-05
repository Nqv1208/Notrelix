using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Automation.Executions.Queries.GetAutomationExecutions;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-I02, I04: the run history carries the stable failure class of a failed run and of a run waiting for
/// another attempt, so the page can word it; a run that went on to succeed carries none, and the stored text of a
/// retried attempt stays a fixed category, never provider text.
/// </summary>
public sealed class AutomationExecutionFailureClassDtoTests
{
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Executor = Guid.CreateVersion7();
    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 8, 0, 0, TimeSpan.Zero);

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule NewRule(TestAutomationDbContext context)
    {
        var rule = AutomationRule.Create(
            Account, Workspace, "rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated", "{}"),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"some-hook"}""")),
            Executor, T0);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static AutomationExecution Running(TestAutomationDbContext context, AutomationRule rule, int minute)
    {
        var execution = AutomationExecution.Create(Account, Workspace, rule.Id, Guid.CreateVersion7(), T0.AddMinutes(minute));
        execution.Start(T0.AddMinutes(minute));
        context.AutomationExecutions.Add(execution);
        return execution;
    }

    [Fact]
    public async Task EachTerminalClass_ReachesTheDto_AsItsStableCode()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var expected = new Dictionary<AutomationFailureClass, string>
        {
            [AutomationFailureClass.TargetGone] = "target_gone",
            [AutomationFailureClass.PermissionRevoked] = "permission_revoked",
            [AutomationFailureClass.InvalidConfiguration] = "invalid_configuration",
            [AutomationFailureClass.RuleInactive] = "rule_inactive",
            [AutomationFailureClass.TargetRejected] = "target_rejected",
            [AutomationFailureClass.OutcomeUnknown] = "outcome_unknown",
        };
        var minute = 0;
        foreach (var failureClass in expected.Keys)
            Running(context, rule, ++minute).Fail(failureClass, "A fixed category.", T0.AddMinutes(minute));
        await context.SaveChangesAsync();

        var result = await new GetAutomationExecutionsQueryHandler(context)
            .Handle(new GetAutomationExecutionsQuery(rule.Id), default);

        result.Data!.Select(run => run.FailureClass).Should().BeEquivalentTo(expected.Values);
    }

    [Fact]
    public async Task ARunWaitingForAnotherAttempt_IsTransient_AndARunThatThenSucceededCarriesNoClass()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var waiting = Running(context, rule, 1);
        waiting.RecordRetryableDispatchFailure(AutomationFailureClass.Transient, "n8n webhook call failed: connection could not be established.", T0.AddMinutes(2));
        var recovered = Running(context, rule, 3);
        recovered.RecordRetryableDispatchFailure(AutomationFailureClass.Transient, "retryable dispatch failure", T0.AddMinutes(4));
        recovered.Start(T0.AddMinutes(5));
        recovered.Succeed(T0.AddMinutes(6));
        var clean = Running(context, rule, 7);
        clean.Succeed(T0.AddMinutes(8));
        await context.SaveChangesAsync();

        var runs = (await new GetAutomationExecutionsQueryHandler(context)
            .Handle(new GetAutomationExecutionsQuery(rule.Id), default)).Data!.ToDictionary(run => run.Id);

        runs[waiting.Id].FailureClass.Should().Be("transient");
        runs[waiting.Id].AttemptCount.Should().Be(1);
        runs[recovered.Id].FailureClass.Should().BeNull("a run that went on to succeed keeps no stale class");
        runs[clean.Id].FailureClass.Should().BeNull();
    }
}
