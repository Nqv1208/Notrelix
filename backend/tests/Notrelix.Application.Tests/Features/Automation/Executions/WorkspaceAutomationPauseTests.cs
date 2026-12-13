using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Automation.Switch.Commands.SetWorkspaceAutomationPaused;
using Notrelix.Application.Features.Automation.Switch.Queries.GetWorkspaceAutomationSwitch;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.Switch;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-N06: while the workspace's switch is paused no rule starts an execution. The fact is kept as a Skipped execution with
/// the reason <c>automation.workspace-paused</c> (once per fact), nothing is dispatched, the rule keeps its own state, another
/// workspace is not affected, and a resume lets the next fact run the rule.
/// </summary>
public sealed class WorkspaceAutomationPauseTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid OtherWorkspaceId = Guid.CreateVersion7();
    private static readonly Guid BoardId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid TargetOption = Guid.CreateVersion7();

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static async Task<AutomationRule> StageRuleAsync(TestAutomationDbContext context, Guid workspaceId)
    {
        var configuration = AutomationRuleAssembler.Assemble(
            "ItemCreated", "{}", BoardId, [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{TargetOption}}"}""")], null);
        var rule = AutomationRule.Create(AccountId, workspaceId, "rule", configuration, UserId, T0, BoardId);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        await context.SaveChangesAsync();
        return rule;
    }

    private static AutomationTriggerContext Trigger(Guid workspaceId) =>
        new(AccountId, workspaceId, "ItemCreated", Guid.CreateVersion7(), UserId, Guid.CreateVersion7(), null,
            T0.AddMinutes(30), BoardId, Guid.CreateVersion7());

    private static N8nAutomationRuleEvaluator Evaluator(TestAutomationDbContext context, IIntegrationEventCollector events) =>
        new(context, events, new Clock(T0.AddHours(1)));

    private static async Task PauseAsync(TestAutomationDbContext context, Guid workspaceId)
    {
        context.WorkspaceAutomationSwitches.Add(WorkspaceAutomationSwitch.Pause(AccountId, workspaceId, UserId, T0));
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task APausedWorkspace_StartsNothing_KeepsTheFactAsSkipped_AndLeavesTheRuleAlone()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, WorkspaceId);
        await PauseAsync(context, WorkspaceId);
        var events = new IntegrationEventCollector();

        await Evaluator(context, events).ExecuteAsync(Trigger(WorkspaceId), CancellationToken.None);
        await context.SaveChangesAsync();

        var execution = (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync()).Should().ContainSingle().Subject;
        execution.Status.Should().Be(AutomationExecutionStatus.Skipped);
        execution.Error.Should().Be(AutomationSkipReasons.WorkspacePaused);
        execution.FailureClass.Should().BeNull("a pause is not a failure of the rule");
        events.CapturePending().Events.Should().BeEmpty();
        (await context.AutomationRules.AsNoTracking().SingleAsync(r => r.Id == rule.Id)).IsEnabled
            .Should().BeTrue("rules keep their own state");
    }

    [Fact]
    public async Task ARedeliveryOfTheSameFact_RecordsThePausedSkipOnlyOnce()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, WorkspaceId);
        await PauseAsync(context, WorkspaceId);
        var trigger = Trigger(WorkspaceId);

        for (var i = 0; i < 2; i++)
        {
            await Evaluator(context, new IntegrationEventCollector()).ExecuteAsync(trigger, CancellationToken.None);
            await context.SaveChangesAsync();
        }

        (await context.AutomationExecutions.CountAsync(e => e.RuleId == rule.Id)).Should().Be(1);
    }

    [Fact]
    public async Task AnotherWorkspace_StillRuns_WhileThisOneIsPaused()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, OtherWorkspaceId);
        await PauseAsync(context, WorkspaceId);

        await Evaluator(context, new IntegrationEventCollector()).ExecuteAsync(Trigger(OtherWorkspaceId), CancellationToken.None);
        await context.SaveChangesAsync();

        (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync())
            .Should().ContainSingle().Which.Status.Should().Be(AutomationExecutionStatus.Queued);
    }

    [Fact]
    public async Task OneEvaluatorForTwoWorkspaces_AnswersEachWorkspaceOnItsOwn_InEitherOrder()
    {
        using var context = NewContext();
        var ruleA = await StageRuleAsync(context, WorkspaceId);
        var ruleB = await StageRuleAsync(context, OtherWorkspaceId);
        await PauseAsync(context, OtherWorkspaceId);
        var evaluator = Evaluator(context, new IntegrationEventCollector());

        // A is not paused and is read first; B is paused and must still not run.
        await evaluator.ExecuteAsync(Trigger(WorkspaceId), CancellationToken.None);
        await evaluator.ExecuteAsync(Trigger(OtherWorkspaceId), CancellationToken.None);
        await context.SaveChangesAsync();

        (await context.AutomationExecutions.SingleAsync(e => e.RuleId == ruleA.Id)).Status.Should().Be(AutomationExecutionStatus.Queued);
        (await context.AutomationExecutions.SingleAsync(e => e.RuleId == ruleB.Id)).Error.Should().Be(AutomationSkipReasons.WorkspacePaused);

        // And the other way round: a paused workspace read first must not block the next one.
        var second = Evaluator(context, new IntegrationEventCollector());
        await second.ExecuteAsync(Trigger(OtherWorkspaceId), CancellationToken.None);
        await second.ExecuteAsync(Trigger(WorkspaceId), CancellationToken.None);
        await context.SaveChangesAsync();

        (await context.AutomationExecutions.CountAsync(e => e.RuleId == ruleA.Id && e.Status == AutomationExecutionStatus.Queued)).Should().Be(2);
        (await context.AutomationExecutions.CountAsync(e => e.RuleId == ruleB.Id && e.Error == AutomationSkipReasons.WorkspacePaused)).Should().Be(2);
    }

    [Fact]
    public async Task AfterAResume_TheNextFactRunsTheRule()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, WorkspaceId);
        await PauseAsync(context, WorkspaceId);
        (await context.WorkspaceAutomationSwitches.SingleAsync()).Resume(UserId, T0.AddMinutes(10));
        await context.SaveChangesAsync();

        await Evaluator(context, new IntegrationEventCollector()).ExecuteAsync(Trigger(WorkspaceId), CancellationToken.None);
        await context.SaveChangesAsync();

        (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync())
            .Should().ContainSingle().Which.Status.Should().Be(AutomationExecutionStatus.Queued);
    }

    [Fact]
    public async Task APausedBoardOccurrence_ReadsNoItems_AndKeepsOneSkippedRecordForTheOccurrence()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, WorkspaceId);
        await PauseAsync(context, WorkspaceId);
        var items = new Mock<Notrelix.Application.Features.Automation.Ports.WorkManagement.IWorkActionPort>();
        var evaluator = new N8nAutomationRuleEvaluator(context, new IntegrationEventCollector(), new Clock(T0.AddHours(1)), workActions: items.Object);
        var occurrenceId = Guid.CreateVersion7();

        for (var i = 0; i < 2; i++)
        {
            await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, occurrenceId, T0.AddMinutes(30), CancellationToken.None);
            await context.SaveChangesAsync();
        }

        items.VerifyNoOtherCalls();
        (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync())
            .Should().ContainSingle().Which.Error.Should().Be(AutomationSkipReasons.WorkspacePaused);
    }

    private static SetWorkspaceAutomationPausedCommandHandler Handler(TestAutomationDbContext context, Mock<IAuditService> audit) =>
        new(context, Requester(), new Clock(T0), audit.Object);

    private static FakeCurrentRequestContext Requester()
    {
        var requester = new FakeCurrentRequestContext().AsUser(UserId);
        requester.Tenant.SetAccount(AccountId, UserId);
        return requester;
    }

    [Fact]
    public async Task Pause_CreatesTheSwitch_PausingAgainWithTheCurrentVersionIsANoOp_AndOnlyTheFirstWritesAnAuditRow()
    {
        using var context = NewContext();
        var audit = new Mock<IAuditService>();

        var first = await Handler(context, audit).Handle(new SetWorkspaceAutomationPausedCommand(WorkspaceId, true, 0), default);
        await context.SaveChangesAsync();
        var again = await Handler(context, audit).Handle(new SetWorkspaceAutomationPausedCommand(WorkspaceId, true, first.Data!.Version), default);

        first.Data.Paused.Should().BeTrue();
        first.Data.Version.Should().Be(1);
        again.Data!.Should().BeEquivalentTo(first.Data);
        audit.Invocations.Should().ContainSingle("a no-op writes no row");
    }

    [Fact]
    public async Task AStaleVersion_IsRefused_AndChangesNothing()
    {
        using var context = NewContext();
        var audit = new Mock<IAuditService>();
        await Handler(context, audit).Handle(new SetWorkspaceAutomationPausedCommand(WorkspaceId, true, 0), default);
        await context.SaveChangesAsync();

        var resume = () => Handler(context, audit).Handle(new SetWorkspaceAutomationPausedCommand(WorkspaceId, false, 0), default);

        await resume.Should().ThrowAsync<PreconditionFailedException>();
        (await context.WorkspaceAutomationSwitches.AsNoTracking().SingleAsync()).IsPaused.Should().BeTrue();
    }

    [Fact]
    public async Task ResumingAWorkspaceThatWasNeverPaused_IsANoOp_WithNoRowCreated()
    {
        using var context = NewContext();
        var audit = new Mock<IAuditService>();

        var result = await Handler(context, audit).Handle(new SetWorkspaceAutomationPausedCommand(WorkspaceId, false, 0), default);
        await context.SaveChangesAsync();

        result.Data!.Paused.Should().BeFalse();
        result.Data.Version.Should().Be(0);
        (await context.WorkspaceAutomationSwitches.CountAsync()).Should().Be(0);
        audit.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task TheRead_ShowsThisWorkspacesSwitchOnly()
    {
        using var context = NewContext();
        await PauseAsync(context, OtherWorkspaceId);
        var handler = new GetWorkspaceAutomationSwitchQueryHandler(context);

        var mine = await handler.Handle(new GetWorkspaceAutomationSwitchQuery(WorkspaceId), default);

        mine.Data!.Paused.Should().BeFalse();
        mine.Data.Version.Should().Be(0);
    }

    [Fact]
    public void Validator_RefusesANegativeVersion()
    {
        new SetWorkspaceAutomationPausedCommandValidator()
            .Validate(new SetWorkspaceAutomationPausedCommand(WorkspaceId, true, -1)).IsValid.Should().BeFalse();
    }
}
