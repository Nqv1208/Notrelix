using Notrelix.Application.Common.Auditing;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Automation.Executions.Queries.GetAutomationExecutions;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Commands.CreateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.DeleteAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.RestoreAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.UpdateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Queries.GetWorkspaceAutomations;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Billing.Public.Capacity;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Automation.Rules;

/// <summary>
/// UC-AUT-A01, A03, A04, A05, A07, D06: an edit names the version it read (a stale one is refused and changes nothing,
/// the same definition is not a new version), the rules of a workspace are bounded, the deleted rules are listed for the
/// restore window only, a second delete is NotFound, and a failed run shows the steps it never reached as not run.
/// </summary>
public sealed class AutomationRuleEditAndListTests
{
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Board = Guid.CreateVersion7();
    private static readonly Guid Creator = Guid.CreateVersion7();
    private static readonly Guid Editor = Guid.CreateVersion7();
    private static readonly Guid Option = Guid.CreateVersion7();
    private static readonly Guid Person = Guid.CreateVersion7();
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationConfiguration Config(params (string Type, string Json)[] actions) =>
        AutomationRuleAssembler.Assemble(
            "ItemCreated", "{}", Board,
            actions.Select(a => new RuleActionInput(a.Type, a.Json)).ToList(), null);

    private static readonly (string, string) SetStatus = ("ChangeStatus", $$"""{"optionId":"{{Option}}"}""");
    private static readonly (string, string) Assign = ("AssignPerson", $$"""{"userId":"{{Person}}"}""");

    private static AutomationRule NewRule(TestAutomationDbContext context, string name = "rule", Guid? workspace = null, Guid? board = null)
    {
        var rule = AutomationRule.Create(Account, workspace ?? Workspace, name, Config(SetStatus), Creator, T0, board ?? Board);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static ICurrentRequestContext Request(Guid user) =>
        Mock.Of<ICurrentRequestContext>(r => r.UserId == user && r.RequireAccountId() == Account);

    private static UpdateAutomationRuleCommandHandler UpdateHandler(TestAutomationDbContext context) =>
        new(context, Request(Editor), new Clock(T0.AddHours(1)),
            new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>()), Mock.Of<IWorkActionPort>(), new Mock<IAuditService>().Object);

    private static UpdateAutomationRuleCommand Edit(AutomationRule rule, long expectedVersion, string name = "renamed", Guid? board = null) =>
        new(rule.Id, name, "ItemCreated", "{}", [new RuleActionInput("ChangeStatus", SetStatus.Item2)],
            expectedVersion, null, board ?? Board);

    // ---- A04: expected version and no-op ----

    [Fact]
    public async Task Edit_WithTheVersionTheCallerRead_RaisesTheVersionAndBindsTheEditor()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();

        var result = await UpdateHandler(context).Handle(Edit(rule, 1), default);
        await context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();
        var saved = await context.AutomationRules.AsNoTracking().SingleAsync();
        saved.ConfigurationVersion.Should().Be(2);
        saved.Name.Should().Be("renamed");
        saved.ExecutorUserId.Should().Be(Editor);
    }

    [Fact]
    public async Task Edit_WithAStaleVersion_IsRefusedWithAPreconditionFailure_AndChangesNothing()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        rule.Revise("someone else", Config(SetStatus, Assign), Creator, T0.AddMinutes(1));
        await context.SaveChangesAsync();

        var act = () => UpdateHandler(context).Handle(Edit(rule, 1), default);

        var failure = (await act.Should().ThrowAsync<PreconditionFailedException>()).Which;
        failure.ErrorCode.Should().Be("automation.rule.version-conflict");
        failure.ExpectedVersion.Should().Be(1);
        failure.CurrentVersion.Should().Be(2);
        var saved = await context.AutomationRules.AsNoTracking().SingleAsync();
        saved.Name.Should().Be("someone else");
        saved.ConfigurationVersion.Should().Be(2);
    }

    [Fact]
    public async Task Edit_ClaimingAnotherBoard_IsNotFound_EvenWithAStaleVersion()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();

        var act = () => UpdateHandler(context).Handle(Edit(rule, 99, board: Guid.CreateVersion7()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Edit_WithTheSameDefinitionByTheSameRunner_IsNotANewVersion()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var rowVersion = rule.Version;
        var handler = new UpdateAutomationRuleCommandHandler(
            context, Request(Creator), new Clock(T0.AddHours(1)),
            new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>()), Mock.Of<IWorkActionPort>(), new Mock<IAuditService>().Object);

        var result = await handler.Handle(Edit(rule, 1, name: "rule"), default);
        await context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();
        var saved = await context.AutomationRules.AsNoTracking().SingleAsync();
        saved.ConfigurationVersion.Should().Be(1);
        saved.Version.Should().Be(rowVersion, "a no-op edit changes no row and raises no change event");
    }

    // ---- A03: bounded list, A07: deleted list ----

    [Fact]
    public async Task Create_AtTheWorkspaceCeiling_IsRefused_AndAnotherWorkspaceIsNotCounted()
    {
        using var context = NewContext();
        for (var i = 0; i < AutomationRuleLimits.MaxRulesPerWorkspace; i++) NewRule(context, $"rule {i}");
        NewRule(context, "elsewhere", workspace: Guid.CreateVersion7());
        var removed = NewRule(context, "gone");
        removed.Remove(Creator, T0);
        await context.SaveChangesAsync();
        var handler = new CreateAutomationRuleCommandHandler(
            context, Request(Creator), new Clock(T0), new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>()), Mock.Of<IWorkActionPort>(), new Mock<IAuditService>().Object);

        var act = () => handler.Handle(
            new CreateAutomationRuleCommand(Workspace, "one more", "ItemCreated", "ChangeStatus", SetStatus.Item2, Board), default);

        (await act.Should().ThrowAsync<DomainBusinessRuleException>()).Which.RuleCode
            .Should().Be(AutomationRuleCodes.Automation_Rule_TooManyRules);
        var otherWorkspace = () => handler.Handle(
            new CreateAutomationRuleCommand(Guid.CreateVersion7(), "fresh", "ItemCreated", "ChangeStatus", SetStatus.Item2, Board), default);
        (await otherWorkspace.Should().NotThrowAsync()).Subject.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Restore_AtTheWorkspaceCeiling_IsRefused()
    {
        using var context = NewContext();
        var gone = NewRule(context, "gone");
        gone.Remove(Creator, T0);
        for (var i = 0; i < AutomationRuleLimits.MaxRulesPerWorkspace; i++) NewRule(context, $"rule {i}");
        await context.SaveChangesAsync();
        var handler = new RestoreAutomationRuleCommandHandler(context, Request(Creator), new Clock(T0.AddDays(1)), new Mock<IAuditService>().Object);

        var act = () => handler.Handle(new RestoreAutomationRuleCommand(gone.Id, Board), default);

        (await act.Should().ThrowAsync<DomainBusinessRuleException>()).Which.RuleCode
            .Should().Be(AutomationRuleCodes.Automation_Rule_TooManyRules);
        (await context.AutomationRules.AsNoTracking().SingleAsync(r => r.Id == gone.Id)).IsRemoved.Should().BeTrue();
    }

    [Fact]
    public async Task DeletedList_HoldsOnlyTheRulesOfTheBoardDeletedInsideTheRestoreWindow_NewestFirst()
    {
        using var context = NewContext();
        var live = NewRule(context, "live");
        var older = NewRule(context, "older");
        var newer = NewRule(context, "newer");
        var expired = NewRule(context, "expired");
        var otherBoard = NewRule(context, "other board", board: Guid.CreateVersion7());
        var otherWorkspace = NewRule(context, "other workspace", workspace: Guid.CreateVersion7());
        expired.Remove(Creator, T0);
        older.Remove(Creator, T0.AddDays(50));
        newer.Remove(Creator, T0.AddDays(60));
        otherBoard.Remove(Creator, T0.AddDays(60));
        otherWorkspace.Remove(Creator, T0.AddDays(60));
        await context.SaveChangesAsync();
        var now = T0.AddDays(100);
        var handler = new GetWorkspaceAutomationsQueryHandler(context, new Clock(now));

        var deleted = await handler.Handle(new GetWorkspaceAutomationsQuery(Workspace, Board, Deleted: true), default);
        var liveList = await handler.Handle(new GetWorkspaceAutomationsQuery(Workspace, Board), default);

        deleted.Data!.Select(r => r.Name).Should().Equal("newer", "older");
        liveList.Data!.Select(r => r.Id).Should().Equal(live.Id);
    }

    // ---- A05: delete ----

    [Fact]
    public async Task Delete_ASecondTime_OrClaimingAnotherBoard_IsNotFound()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var handler = new DeleteAutomationRuleCommandHandler(
            context, Request(Creator), new Clock(T0.AddMinutes(1)), Mock.Of<IBillingCapacityActions>(), new Mock<IAuditService>().Object);

        var wrongBoard = () => handler.Handle(new DeleteAutomationRuleCommand(rule.Id, Guid.CreateVersion7()), default);
        await wrongBoard.Should().ThrowAsync<NotFoundException>();
        (await handler.Handle(new DeleteAutomationRuleCommand(rule.Id, Board), default)).Succeeded.Should().BeTrue();
        await context.SaveChangesAsync();
        var again = () => handler.Handle(new DeleteAutomationRuleCommand(rule.Id, Board), default);

        await again.Should().ThrowAsync<NotFoundException>();
    }

    // ---- D06: not run ----

    [Fact]
    public async Task AFailedRun_ShowsTheStepsItNeverReachedAsNotRun_AndKeepsTheEarlierOnes()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        rule.Revise("three steps", Config(SetStatus, Assign, ("ChangeStatus", SetStatus.Item2)), Creator, T0);
        var execution = AutomationExecution.Create(
            Account, Workspace, rule.Id, Guid.NewGuid(), T0, null, 0,
            rule.ConfigurationVersion, AutomationRuleSnapshot.From(rule).Serialize());
        execution.Start(T0);
        execution.RecordProgress(AutomationExecutionProgress.Write([
            new(0, "ChangeStatus", AutomationExecutionProgress.Succeeded, null),
            new(1, "AssignPerson", AutomationExecutionProgress.Failed, "The person left")]));
        execution.Fail(AutomationFailureClass.TargetGone, "Action 2 (AssignPerson): The person left", T0);
        context.AutomationExecutions.Add(execution);
        await context.SaveChangesAsync();

        var page = await new GetAutomationExecutionsQueryHandler(context, new Clock(T0))
            .Handle(new GetAutomationExecutionsQuery(rule.Id, 1, 20, Board), default);

        page.Data!.Single().Steps!.Select(s => (s.Index, s.Type, s.Status)).Should().Equal(
            (0, "ChangeStatus", "Succeeded"), (1, "AssignPerson", "Failed"), (2, "ChangeStatus", "NotRun"));
    }

    [Fact]
    public void ASucceededOrSkippedRun_AddsNoNotRunSteps()
    {
        var rule = AutomationRule.Create(Account, Workspace, "r", Config(SetStatus, Assign), Creator, T0, Board);
        var snapshot = AutomationRuleSnapshot.From(rule).Serialize();

        AutomationExecutionProgress.WithNotRun(null, snapshot, AutomationExecutionStatus.Skipped).Should().BeNull();
        AutomationExecutionProgress.WithNotRun([], snapshot, AutomationExecutionStatus.Succeeded).Should().BeEmpty();
        AutomationExecutionProgress.WithNotRun(null, snapshot, AutomationExecutionStatus.Cancelled)!
            .Select(s => s.Status).Should().Equal("NotRun", "NotRun");
    }
}
