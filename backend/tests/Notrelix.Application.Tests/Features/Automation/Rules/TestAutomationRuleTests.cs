using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Queries.TestAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.Rules;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Automation.Rules;

/// <summary>
/// UC-AUT-G06: a test run reports which steps a rule would run for a sample item and changes nothing: no execution, no
/// dispatch, no write, and the rule keeps its version, whether it is on or off.
/// </summary>
public sealed class TestAutomationRuleTests
{
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Board = Guid.CreateVersion7();
    private static readonly Guid Runner = Guid.CreateVersion7();
    private static readonly Guid Item = Guid.CreateVersion7();
    private static readonly Guid Wanted = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();
    private static readonly Guid Option = Guid.CreateVersion7();
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static async Task<AutomationRule> StageAsync(TestAutomationDbContext context, bool conditions = true, bool enabled = false)
    {
        var configuration = AutomationRuleAssembler.Assemble(
            "ItemCreated", "{}", Board,
            [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{Option}}"}"""), new RuleActionInput("AssignPerson", $$"""{"userId":"{{Runner}}"}""")],
            conditions ? $$"""{"all":[{"type":"status","optionId":"{{Wanted}}"}]}""" : null);
        var rule = AutomationRule.Create(Account, Workspace, "rule", configuration, Runner, T0, Board);
        if (enabled) rule.Enable(Runner, T0);
        context.AutomationRules.Add(rule);
        await context.SaveChangesAsync();
        return rule;
    }

    private static Mock<IWorkActionPort> PortWithStatus(Guid status)
    {
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.GetItemFactsAsync(Item, Board, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkActionItemFacts(Guid.NewGuid(), status, "Task", new Dictionary<Guid, string>()));
        return port;
    }

    private static TestAutomationRuleQueryHandler Handler(TestAutomationDbContext context, Mock<IWorkActionPort> port) =>
        new(context, new AutomationExecutorAuthority(port.Object), port.Object,
            Mock.Of<ICurrentRequestContext>(r => r.UserId == Runner), Mock.Of<IDateTimeProvider>(c => c.UtcNow == T0));

    [Fact]
    public async Task AnItemThatMeetsTheConditions_ListsEveryStepAsWouldRun_AndChangesNothing()
    {
        using var context = NewContext();
        var rule = await StageAsync(context);
        var port = PortWithStatus(Wanted);

        var result = (await Handler(context, port).Handle(new TestAutomationRuleQuery(rule.Id, Item, Board), default)).Data!;

        result.Outcome.Should().Be("would-run");
        result.Steps.Select(s => (s.Index, s.Type, s.Outcome)).Should().Equal(
            (0, "ChangeStatus", "would-run"), (1, "AssignPerson", "would-run"));
        (await context.AutomationExecutions.CountAsync()).Should().Be(0);
        context.ChangeTracker.Entries().Count(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).Should().Be(0);
        (await context.AutomationRules.AsNoTracking().SingleAsync(r => r.Id == rule.Id)).ConfigurationVersion.Should().Be(1, "a test run is not an edit");
        port.Verify(p => p.ChangeStatusAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
        port.Verify(p => p.AssignMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnItemThatDoesNotMeetTheConditions_ListsEveryStepAsNotRun()
    {
        using var context = NewContext();
        var rule = await StageAsync(context, enabled: true);

        var result = (await Handler(context, PortWithStatus(Other)).Handle(new TestAutomationRuleQuery(rule.Id, Item, Board), default)).Data!;

        result.Outcome.Should().Be("conditions-not-met");
        result.Steps.Should().OnlyContain(s => s.Outcome == "not-run").And.HaveCount(2);
        (await context.AutomationExecutions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AnItemThatCannotBeRead_IsReportedUnevaluable_NotRaised()
    {
        using var context = NewContext();
        var rule = await StageAsync(context);
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.GetItemFactsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("BoardItem", Item));

        var result = (await Handler(context, port).Handle(new TestAutomationRuleQuery(rule.Id, Item, Board), default)).Data!;

        result.Outcome.Should().Be("conditions-unevaluable");
    }

    [Fact]
    public async Task ARunnerWhoLostWhatTheRuleNeeds_IsReportedAsBlocked_WithTheCheckFindings()
    {
        using var context = NewContext();
        var rule = await StageAsync(context, conditions: false);
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureStatusOptionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("The runner may not edit this board."));

        var result = (await Handler(context, port).Handle(new TestAutomationRuleQuery(rule.Id, Item, Board), default)).Data!;

        result.Outcome.Should().Be("blocked");
        result.Problems.Should().ContainSingle().Which.Code.Should().Be("runner-lost-access");
        result.Steps.Should().OnlyContain(s => s.Outcome == "not-run");
    }

    [Fact]
    public async Task ABoardRuleNeedsTheSampleItem_AndTheItemMustBeOnItsBoard()
    {
        using var context = NewContext();
        var rule = await StageAsync(context);

        var noItem = () => Handler(context, PortWithStatus(Wanted)).Handle(new TestAutomationRuleQuery(rule.Id, null, Board), default);
        (await noItem.Should().ThrowAsync<DomainBusinessRuleException>()).Which.RuleCode.Should().Be(AutomationRuleCodes.Automation_Test_ItemRequired);

        var port = PortWithStatus(Wanted);
        port.Setup(p => p.EnsureItemOnBoardAsync(Item, Board, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("BoardItem", Item));
        var foreign = () => Handler(context, port).Handle(new TestAutomationRuleQuery(rule.Id, Item, Board), default);
        await foreign.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task ARuleOfAnotherBoard_IsNotFound()
    {
        using var context = NewContext();
        var rule = await StageAsync(context);

        var act = () => Handler(context, PortWithStatus(Wanted)).Handle(new TestAutomationRuleQuery(rule.Id, Item, Guid.CreateVersion7()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
