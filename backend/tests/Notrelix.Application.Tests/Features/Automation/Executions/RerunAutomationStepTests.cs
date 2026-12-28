using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Executions.Commands.RerunAutomationStep;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Automation.Ports;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-I03: a rerun is a new execution linked to the failed one, started from the step that stopped it on the same rule
/// version. The original is never changed, steps that succeeded are not run again, and every refusal creates nothing.
/// </summary>
public sealed class RerunAutomationStepTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Board = Guid.CreateVersion7();
    private static readonly Guid Runner = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();
    private static readonly Guid Item = Guid.CreateVersion7();
    private static readonly Guid Option = Guid.CreateVersion7();
    private static readonly Guid Person = Guid.CreateVersion7();

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule NewRule(TestAutomationDbContext context, bool enable = true)
    {
        var configuration = AutomationRuleAssembler.Assemble(
            "ItemCreated", "{}", Board,
            [
                new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{Option}}"}"""),
                new RuleActionInput("AssignPerson", $$"""{"userId":"{{Person}}"}"""),
            ], null);
        var rule = AutomationRule.Create(Account, Workspace, "rule", configuration, Runner, T0, Board);
        if (enable) rule.Enable(Runner, T0);
        context.AutomationRules.Add(rule);
        return rule;
    }

    /// <summary>A run where action 1 succeeded and action 2 failed.</summary>
    private static AutomationExecution FailedRun(TestAutomationDbContext context, AutomationRule rule, bool versioned = true)
    {
        var run = AutomationExecution.Create(
            Account, Workspace, rule.Id, Guid.CreateVersion7(), T0, null, 0, versioned ? rule.ConfigurationVersion : null,
            AutomationRuleSnapshot.From(rule).Serialize(), Item, Actor);
        run.Start(T0);
        run.RecordProgress(AutomationExecutionProgress.Write(
        [
            new AutomationExecutionStepDto(0, "ChangeStatus", AutomationExecutionProgress.Succeeded, null),
            new AutomationExecutionStepDto(1, "AssignPerson", AutomationExecutionProgress.Failed, "refused"),
        ]));
        run.Fail(AutomationFailureClass.PermissionRevoked, "Action 2 (AssignPerson): refused", T0);
        context.AutomationExecutions.Add(run);
        return run;
    }

    private static (RerunAutomationStepCommandHandler Handler, Mock<IIntegrationEventCollector> Events) Handler(
        TestAutomationDbContext context, Mock<IWorkActionPort>? port = null)
    {
        var events = new Mock<IIntegrationEventCollector>();
        return (new RerunAutomationStepCommandHandler(
            context, events.Object, new Clock(T0.AddHours(1)),
            new AutomationExecutorAuthority((port ?? new Mock<IWorkActionPort>()).Object)), events);
    }

    private static async Task ExpectRefusedAsync(
        TestAutomationDbContext context, RerunAutomationStepCommand command, string code, Mock<IWorkActionPort>? port = null)
    {
        var (handler, events) = Handler(context, port);
        var act = () => handler.Handle(command, default);
        (await act.Should().ThrowAsync<DomainBusinessRuleException>()).Which.RuleCode.Should().Be(code);
        context.ChangeTracker.Entries<AutomationExecution>().Count(e => e.State == EntityState.Added).Should().Be(0);
        events.Verify(e => e.Add(It.IsAny<IntegrationEvent>()), Times.Never);
    }

    [Fact]
    public async Task Reruns_OnlyTheFailedStep_AsANewLinkedExecution_AndLeavesTheOriginalUntouched()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var original = FailedRun(context, rule);
        await context.SaveChangesAsync();
        var versionBefore = original.Version;
        var (handler, events) = Handler(context);

        var result = await handler.Handle(new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board), default);
        await context.SaveChangesAsync();

        var rerun = await context.AutomationExecutions.AsNoTracking().SingleAsync(e => e.Id == result.Data);
        rerun.RerunOfExecutionId.Should().Be(original.Id);
        rerun.RerunStepIndex.Should().Be(1);
        rerun.Status.Should().Be(AutomationExecutionStatus.Queued);
        rerun.RuleVersion.Should().Be(original.RuleVersion);
        rerun.ConfigurationSnapshot.Should().Be(original.ConfigurationSnapshot);
        // Only the step before the failed one counts as done, so only the failed step (and what follows) runs.
        AutomationExecutionProgress.Read(rerun.LastResponse)!.Select(s => (s.Index, s.Status))
            .Should().Equal((0, AutomationExecutionProgress.Succeeded));
        events.Verify(e => e.Add(It.Is<IntegrationEvent>(m =>
            m is AutomationMoveItemRequestedV1 && ((AutomationMoveItemRequestedV1)m).ExecutionId == rerun.Id
            && ((AutomationMoveItemRequestedV1)m).ItemId == Item && ((AutomationMoveItemRequestedV1)m).ActorUserId == Actor)), Times.Once);

        var kept = await context.AutomationExecutions.AsNoTracking().SingleAsync(e => e.Id == original.Id);
        kept.Status.Should().Be(AutomationExecutionStatus.Failed);
        kept.Version.Should().Be(versionBefore);
        kept.RerunOfExecutionId.Should().BeNull();
    }

    [Fact]
    public async Task ASlackStep_IsRerunThroughItsProvider_NotAsABoardAction()
    {
        using var context = NewContext();
        var rule = AutomationRule.Create(
            Account, Workspace, "rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated"),
                AutomationActionDefinition.Create(
                    "SlackMessage", $$"""{"connectionId":"{{Guid.CreateVersion7()}}","channel":"#ops","text":"Shipped"}""")),
            Runner, T0);
        rule.Enable(Runner, T0);
        context.AutomationRules.Add(rule);
        var run = AutomationExecution.Create(
            Account, Workspace, rule.Id, Guid.CreateVersion7(), T0, null, 0, rule.ConfigurationVersion,
            AutomationRuleSnapshot.From(rule).Serialize(), Item, Actor);
        run.Start(T0);
        run.Fail(AutomationFailureClass.OutcomeUnknown, "Slack gave no answer", T0);
        context.AutomationExecutions.Add(run);
        await context.SaveChangesAsync();
        var events = new Mock<IIntegrationEventCollector>();
        var handler = new RerunAutomationStepCommandHandler(
            context, events.Object, new Clock(T0.AddHours(1)),
            new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>(), Mock.Of<IAutomationSlackConnectionCheck>()));

        await handler.Handle(new RerunAutomationStepCommand(rule.Id, run.Id, 0), default);

        events.Verify(e => e.Add(It.IsAny<N8nDispatchRequestedV1>()), Times.Once);
        events.Verify(e => e.Add(It.IsAny<AutomationMoveItemRequestedV1>()), Times.Never);
    }

    [Fact]
    public async Task ARunOfARuleEditedSinceThatRun_IsRefused()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var original = FailedRun(context, rule);
        rule.Revise("renamed", AutomationRuleAssembler.Assemble(
            "ItemCreated", "{}", Board, [new RuleActionInput("AssignPerson", $$"""{"userId":"{{Person}}"}""")], null), Runner, T0);
        await context.SaveChangesAsync();

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board),
            AutomationRuleCodes.Automation_Rerun_NotRerunnable);
    }

    [Fact]
    public async Task ARunWithoutARuleVersion_IsRefused()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var original = FailedRun(context, rule, versioned: false);
        await context.SaveChangesAsync();

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board),
            AutomationRuleCodes.Automation_Rerun_NotRerunnable);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task AStepThatIsNotTheFailedOne_IsRefused(int step)
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var original = FailedRun(context, rule);
        await context.SaveChangesAsync();

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, original.Id, step, Board),
            AutomationRuleCodes.Automation_Rerun_NotRerunnable);
    }

    [Fact]
    public async Task ARunThatDidNotFail_IsRefused()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var queued = AutomationExecution.Create(Account, Workspace, rule.Id, Guid.CreateVersion7(), T0, null, 0, 1,
            AutomationRuleSnapshot.From(rule).Serialize(), Item, Actor);
        context.AutomationExecutions.Add(queued);
        await context.SaveChangesAsync();

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, queued.Id, 0, Board),
            AutomationRuleCodes.Automation_Rerun_NotRerunnable);
    }

    [Fact]
    public async Task ARunKeptWithoutItsFact_IsRefused()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var legacy = AutomationExecution.Create(Account, Workspace, rule.Id, Guid.CreateVersion7(), T0, null, 0, 1,
            AutomationRuleSnapshot.From(rule).Serialize());
        legacy.Start(T0);
        legacy.Fail(AutomationFailureClass.TargetRejected, "x", T0);
        context.AutomationExecutions.Add(legacy);
        await context.SaveChangesAsync();

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, legacy.Id, 0, Board),
            AutomationRuleCodes.Automation_Rerun_NotRerunnable);
    }

    [Fact]
    public async Task ADisabledRule_IsRefused_UntilItIsTurnedOnAgain()
    {
        using var context = NewContext();
        var rule = NewRule(context, enable: false);
        var original = FailedRun(context, rule);
        await context.SaveChangesAsync();

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board),
            AutomationRuleCodes.Automation_Rerun_RuleNotActive);
    }

    [Fact]
    public async Task ARuleWhoseRunnerLostAccess_IsRefused()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var original = FailedRun(context, rule);
        await context.SaveChangesAsync();
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureStatusOptionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("no access"));

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board),
            AutomationRuleCodes.Automation_Rerun_RuleInvalid, port);
    }

    [Fact]
    public async Task AStepIsRerunAtMostThreeTimes_AndOnlyOneRerunRunsAtATime()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var original = FailedRun(context, rule);
        await context.SaveChangesAsync();
        var (handler, _) = Handler(context);
        var command = new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board);

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var rerun = (await handler.Handle(command, default)).Data;
            await context.SaveChangesAsync();
            // While it is Queued, a second rerun of the same step is refused.
            await ExpectRefusedAsync(context, command, AutomationRuleCodes.Automation_Rerun_InProgress);
            var stored = await context.AutomationExecutions.SingleAsync(e => e.Id == rerun);
            stored.Start(T0);
            stored.Fail(AutomationFailureClass.PermissionRevoked, "still refused", T0);
            await context.SaveChangesAsync();
        }

        await ExpectRefusedAsync(context, command, AutomationRuleCodes.Automation_Rerun_LimitReached);
    }

    [Fact]
    public async Task AStepAlreadyRerunSuccessfully_IsNotRerunAgain_AndARerunIsNotRerunItself()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var original = FailedRun(context, rule);
        await context.SaveChangesAsync();
        var (handler, _) = Handler(context);
        var rerunId = (await handler.Handle(new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board), default)).Data;
        await context.SaveChangesAsync();
        var rerun = await context.AutomationExecutions.SingleAsync(e => e.Id == rerunId);
        rerun.Start(T0);
        rerun.Succeed(T0);
        await context.SaveChangesAsync();

        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board),
            AutomationRuleCodes.Automation_Rerun_NotRerunnable);
        await ExpectRefusedAsync(context, new RerunAutomationStepCommand(rule.Id, rerunId, 1, Board),
            AutomationRuleCodes.Automation_Rerun_NotRerunnable);
    }

    [Fact]
    public async Task AnExecutionOfAnotherRule_OrAnotherBoard_IsNotFound()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var other = NewRule(context);
        var original = FailedRun(context, other);
        await context.SaveChangesAsync();
        var (handler, _) = Handler(context);

        var wrongRule = () => handler.Handle(new RerunAutomationStepCommand(rule.Id, original.Id, 1, Board), default);
        var wrongBoard = () => handler.Handle(new RerunAutomationStepCommand(other.Id, original.Id, 1, Guid.CreateVersion7()), default);

        await wrongRule.Should().ThrowAsync<NotFoundException>();
        await wrongBoard.Should().ThrowAsync<NotFoundException>();
    }
}
