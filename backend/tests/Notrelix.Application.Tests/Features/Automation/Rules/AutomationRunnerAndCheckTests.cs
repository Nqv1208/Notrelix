using Notrelix.Application.Common.Auditing;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleRunner;
using Notrelix.Application.Features.Automation.Rules.Queries.CheckAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Queries.GetWorkspaceAutomations;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Common;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Automation.Rules;

/// <summary>
/// UC-AUT-E04 (change the person a rule runs as), UC-AUT-E07 (check a rule before enabling it) and UC-AUT-B07
/// (a rule the code no longer understands is reported invalid): each refusal changes nothing.
/// </summary>
public sealed class AutomationRunnerAndCheckTests
{
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Board = Guid.CreateVersion7();
    private static readonly Guid Creator = Guid.CreateVersion7();
    private static readonly Guid Manager = Guid.CreateVersion7();
    private static readonly Guid NewRunner = Guid.CreateVersion7();
    private static readonly Guid Option = Guid.CreateVersion7();
    private static readonly Guid GoneOption = Guid.CreateVersion7();
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static ICurrentRequestContext Request() =>
        Mock.Of<ICurrentRequestContext>(r => r.UserId == Manager && r.RequireAccountId() == Account);

    private static AutomationRule NewRule(TestAutomationDbContext context, string actionType = "ChangeStatus", string? json = null, Guid? board = null)
    {
        var configuration = AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ItemCreated", "{}"),
            AutomationActionDefinition.Create(actionType, json ?? $$"""{"optionId":"{{Option}}"}"""));
        var rule = AutomationRule.Create(Account, Workspace, "rule", configuration, Creator, T0, board ?? Board);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static SetAutomationRuleRunnerCommandHandler RunnerHandler(TestAutomationDbContext context, Mock<IWorkActionPort>? port = null) =>
        new(context, Request(), new Clock(T0.AddHours(1)), new AutomationExecutorAuthority((port ?? new Mock<IWorkActionPort>()).Object), new Mock<IAuditService>().Object);

    private static CheckAutomationRuleQueryHandler CheckHandler(TestAutomationDbContext context, Mock<IWorkActionPort>? port = null) =>
        new(context, new AutomationExecutorAuthority((port ?? new Mock<IWorkActionPort>()).Object));

    [Fact]
    public async Task ANewRunnerWhoCanEdit_BecomesTheExecutor_AsANewVersion()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();

        await RunnerHandler(context).Handle(new SetAutomationRuleRunnerCommand(rule.Id, NewRunner, 1, Board), default);

        rule.ExecutorUserId.Should().Be(NewRunner);
        rule.ConfigurationVersion.Should().Be(2);
    }

    [Fact]
    public async Task TheSameRunner_IsANoOp_AndRaisesNothing()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        ((IHasDomainEvents)rule).ClearDomainEvents();

        await RunnerHandler(context).Handle(new SetAutomationRuleRunnerCommand(rule.Id, Creator, 1, Board), default);

        rule.ConfigurationVersion.Should().Be(1);
        rule.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public async Task AStaleVersion_IsRefusedWith412_AndNothingChanges()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();

        var act = () => RunnerHandler(context).Handle(new SetAutomationRuleRunnerCommand(rule.Id, NewRunner, 7, Board), default);

        var failure = await act.Should().ThrowAsync<PreconditionFailedException>();
        failure.Which.Message.Should().NotBeEmpty();
        rule.ExecutorUserId.Should().Be(Creator);
        rule.ConfigurationVersion.Should().Be(1);
    }

    [Fact]
    public async Task ARunnerWhoCannotEditTheBoard_IsRefused_AndTheRunnerStays()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureStatusOptionAsync(Board, Option, It.Is<AutomationPrincipal>(who => who.ExecutorUserId == NewRunner), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("no access"));

        var act = () => RunnerHandler(context, port).Handle(new SetAutomationRuleRunnerCommand(rule.Id, NewRunner, 1, Board), default);

        await act.Should().ThrowAsync<ForbiddenException>();
        rule.ExecutorUserId.Should().Be(Creator);
        rule.ConfigurationVersion.Should().Be(1);
    }

    [Fact]
    public async Task AnotherBoardsRule_IsNotFound_AndTheRunnerStays()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();

        var act = () => RunnerHandler(context).Handle(new SetAutomationRuleRunnerCommand(rule.Id, NewRunner, 1, Guid.CreateVersion7()), default);

        await act.Should().ThrowAsync<NotFoundException>();
        rule.ExecutorUserId.Should().Be(Creator);
    }

    [Fact]
    public async Task ADeletedRule_IsNotFound()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        rule.Remove(Manager, T0);
        await context.SaveChangesAsync();

        var act = () => RunnerHandler(context).Handle(new SetAutomationRuleRunnerCommand(rule.Id, NewRunner, 1, Board), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task TheBoardPath_NeverChangesTheRunnerOfARuleWithAnIntegrationAction()
    {
        using var context = NewContext();
        var rule = NewRule(context, "Webhook", """{"webhookPath":"hook"}""");
        await context.SaveChangesAsync();

        var act = () => RunnerHandler(context).Handle(new SetAutomationRuleRunnerCommand(rule.Id, NewRunner, 1, Board), default);

        await act.Should().ThrowAsync<ForbiddenException>();
        rule.ExecutorUserId.Should().Be(Creator);
    }

    [Fact]
    public async Task TheCommand_IsAuthorizedLikeTheOtherRuleCommands()
    {
        var onBoard = new SetAutomationRuleRunnerCommand(Guid.CreateVersion7(), NewRunner, 1, Board);
        var onWorkspace = new SetAutomationRuleRunnerCommand(Guid.CreateVersion7(), NewRunner, 1);

        onBoard.Action.Should().Be(PermissionAction.ManageBoard);
        onWorkspace.Action.Should().Be(PermissionAction.ManageAutomation);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Check_ListsEveryBlockingTarget_AndChangesNothing()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureStatusOptionAsync(Board, Option, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("option"));

        var result = await CheckHandler(context, port).Handle(new CheckAutomationRuleQuery(rule.Id, Board), default);

        var items = result.Data!.Items;
        items.Should().ContainSingle();
        items[0].Code.Should().Be("broken-reference");
        items[0].Severity.Should().Be(AutomationRuleCheckItemDto.Blocking);
        items[0].Id.Should().Be(Option);
        items[0].Field.Should().Be("actions[0]");
        rule.IsEnabled.Should().BeFalse();
        rule.ConfigurationVersion.Should().Be(1);
    }

    [Fact]
    public async Task Check_OfAHealthyRule_IsAllClear()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();

        var result = await CheckHandler(context).Handle(new CheckAutomationRuleQuery(rule.Id, Board), default);

        result.Data!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Check_WhenTheRunnerLostAccess_SaysSoAsBlocking()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureStatusOptionAsync(Board, Option, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("no access"));

        var result = await CheckHandler(context, port).Handle(new CheckAutomationRuleQuery(rule.Id, Board), default);

        result.Data!.Items.Select(item => item.Code).Should().Equal("runner-lost-access");
    }

    [Fact]
    public async Task Check_OfAnotherBoardsRule_IsNotFound()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();

        var act = () => CheckHandler(context).Handle(new CheckAutomationRuleQuery(rule.Id, Guid.CreateVersion7()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AStoredRuleWithAnUnknownTrigger_IsReportedInvalid_InTheListAndTheCheck_AndCannotBeEnabled()
    {
        using var context = NewContext();
        var invalid = NewRule(context);
        var valid = NewRule(context);
        // A rule saved by older code: the loader keeps the stored discriminator, nothing coerces it to a known one.
        typeof(AutomationTriggerDefinition).GetProperty(nameof(AutomationTriggerDefinition.Type))!
            .SetValue(invalid.Configuration.Trigger, "RetiredTrigger");
        await context.SaveChangesAsync();

        var list = await new GetWorkspaceAutomationsQueryHandler(context, new Clock(T0))
            .Handle(new GetWorkspaceAutomationsQuery(Workspace, Board), default);
        var check = await CheckHandler(context).Handle(new CheckAutomationRuleQuery(invalid.Id, Board), default);

        list.Data!.Single(rule => rule.Id == invalid.Id).InvalidCode
            .Should().Be(AutomationRuleCodes.Automation_TriggerValidator_UnknownTriggerType);
        list.Data!.Single(rule => rule.Id == valid.Id).InvalidCode.Should().BeNull();
        check.Data!.Items.Should().ContainSingle(item => item.Code == "invalid-configuration")
            .Which.Detail.Should().Be(AutomationRuleCodes.Automation_TriggerValidator_UnknownTriggerType);
        var enable = () => invalid.Enable(Manager, T0);
        enable.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
        invalid.IsEnabled.Should().BeFalse();
    }
}
