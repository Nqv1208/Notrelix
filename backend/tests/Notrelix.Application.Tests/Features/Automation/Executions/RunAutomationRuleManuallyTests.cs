using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Commands.RunAutomationRuleManually;
using Notrelix.Application.Features.Automation.Rules.Queries.GetManualAutomations;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.Rules;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-B06: pressing Run on an item starts one execution of a manual rule, attributed to the person who pressed it
/// while the rule's runner stays the runner; a rule that is not manual, not active, of another workspace, or whose
/// board does not hold the item starts nothing.
/// </summary>
public sealed class RunAutomationRuleManuallyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid BoardId = Guid.CreateVersion7();
    private static readonly Guid RunnerId = Guid.CreateVersion7();
    private static readonly Guid PresserId = Guid.CreateVersion7();
    private static readonly Guid ItemId = Guid.CreateVersion7();
    private static readonly Guid TargetOption = Guid.CreateVersion7();

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static async Task<AutomationRule> StageRuleAsync(
        TestAutomationDbContext context, string trigger = "Manual", bool enabled = true, Guid? workspaceId = null)
    {
        var configuration = AutomationRuleAssembler.Assemble(
            trigger, "{}", BoardId, [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{TargetOption}}"}""")], null);
        var rule = AutomationRule.Create(AccountId, workspaceId ?? WorkspaceId, "Hand over", configuration, RunnerId, T0, BoardId);
        if (enabled) rule.Enable(RunnerId, T0);
        context.AutomationRules.Add(rule);
        await context.SaveChangesAsync();
        return rule;
    }

    private static Mock<ICurrentRequestContext> Request()
    {
        var request = new Mock<ICurrentRequestContext>();
        request.SetupGet(r => r.UserId).Returns(PresserId);
        request.Setup(r => r.RequireWorkspaceId()).Returns(WorkspaceId);
        request.Setup(r => r.RequireAccountId()).Returns(AccountId);
        return request;
    }

    private static (RunAutomationRuleManuallyCommandHandler Handler, IntegrationEventCollector Events) Handler(
        TestAutomationDbContext context, Mock<IWorkActionPort>? port = null)
    {
        port ??= new Mock<IWorkActionPort>();
        var events = new IntegrationEventCollector();
        var evaluator = new N8nAutomationRuleEvaluator(context, events, new Clock(T0.AddHours(1)), null, null, port.Object);
        return (new RunAutomationRuleManuallyCommandHandler(context, Request().Object, evaluator, port.Object), events);
    }

    [Fact]
    public void AManualRuleNeedsABoard()
    {
        var act = () => AutomationRuleAssembler.Assemble(
            "Manual", null, null, [new RuleActionInput("MoveItem", $$"""{"groupId":"{{Guid.NewGuid()}}"}""")], null);

        act.Should().Throw<DomainBusinessRuleException>();
    }

    [Fact]
    public async Task PressingRun_CreatesOneQueuedExecution_AttributedToThePresser_WithTheRunnerUnchanged()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context);
        var (handler, events) = Handler(context);

        var result = await handler.Handle(new RunAutomationRuleManuallyCommand(rule.Id, ItemId), CancellationToken.None);
        await context.SaveChangesAsync();

        result.Data!.Status.Should().Be("Queued");
        var execution = await context.AutomationExecutions.SingleAsync(e => e.RuleId == rule.Id);
        execution.Id.Should().Be(result.Data.ExecutionId);
        execution.TriggerActorUserId.Should().Be(PresserId);
        execution.TriggerItemId.Should().Be(ItemId);
        (await context.AutomationRules.AsNoTracking().SingleAsync(r => r.Id == rule.Id)).ExecutorUserId.Should().Be(RunnerId);
        events.CapturePending().Events.Should().ContainSingle();
    }

    [Fact]
    public async Task ARuleThatIsNotManual_StartsNothing()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, trigger: "ItemCreated");
        var (handler, events) = Handler(context);

        var act = () => handler.Handle(new RunAutomationRuleManuallyCommand(rule.Id, ItemId), CancellationToken.None);

        (await act.Should().ThrowAsync<DomainBusinessRuleException>()).Which.RuleCode.Should().Be(AutomationRuleCodes.Automation_Manual_NotManual);
        (await context.AutomationExecutions.CountAsync()).Should().Be(0);
        events.CapturePending().Events.Should().BeEmpty();
    }

    [Fact]
    public async Task ARuleThatIsOff_StartsNothing()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, enabled: false);
        var (handler, _) = Handler(context);

        var act = () => handler.Handle(new RunAutomationRuleManuallyCommand(rule.Id, ItemId), CancellationToken.None);

        (await act.Should().ThrowAsync<DomainBusinessRuleException>()).Which.RuleCode.Should().Be(AutomationRuleCodes.Automation_Manual_RuleNotActive);
        (await context.AutomationExecutions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ARuleOfAnotherWorkspace_IsNotFound()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context, workspaceId: Guid.CreateVersion7());
        var (handler, _) = Handler(context);

        var act = () => handler.Handle(new RunAutomationRuleManuallyCommand(rule.Id, ItemId), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        (await context.AutomationExecutions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AnItemThatIsNotOnTheRulesBoard_IsRefused_AndStartsNothing()
    {
        using var context = NewContext();
        var rule = await StageRuleAsync(context);
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureItemOnBoardAsync(ItemId, BoardId, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("BoardItem", ItemId));
        var (handler, _) = Handler(context, port);

        var act = () => handler.Handle(new RunAutomationRuleManuallyCommand(rule.Id, ItemId), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        (await context.AutomationExecutions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task TheRunList_NamesOnlyTheActiveManualRulesOfTheBoard()
    {
        using var context = NewContext();
        var manual = await StageRuleAsync(context);
        await StageRuleAsync(context, enabled: false);
        await StageRuleAsync(context, trigger: "ItemCreated");
        await StageRuleAsync(context, workspaceId: Guid.CreateVersion7());
        var handler = new GetManualAutomationsQueryHandler(context, Request().Object, new Mock<IWorkActionPort>().Object);

        var result = await handler.Handle(new GetManualAutomationsQuery(BoardId, ItemId), CancellationToken.None);

        result.Data.Should().ContainSingle().Which.Id.Should().Be(manual.Id);
    }
}
