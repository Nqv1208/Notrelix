using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Auditing;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Commands.DeleteAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.RestoreAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleEnabled;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleRunner;
using Notrelix.Application.Features.Automation.Rules.Commands.UpdateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Billing.Public.Capacity;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Rules;

/// <summary>
/// UC-AUT-J05: each rule change writes one workspace audit row naming the actor, the rule and its name, status, version,
/// runner and board before and after. The row never carries the trigger, the conditions, the actions or a webhook path.
/// A refused command or a no-op writes none, and a change the platform made carries the system actor and the reason.
/// </summary>
public sealed class AutomationRuleAuditTests
{
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();
    private static readonly Guid Board = Guid.CreateVersion7();
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
    private const string HookPath = "private-hook-path-value";
    private const string OptionId = "11111111-2222-3333-4444-555555555555";

    private sealed record Row(Guid ActorId, string Action, string Kind, Guid ResourceId, AuditChange? Change);

    private sealed class RecordingAudit : IAuditService
    {
        public List<Row> Rows { get; } = [];

        public Task RecordAsync(
            Guid workspaceId,
            Guid actorId,
            string action,
            ResourceRef target,
            AuditMetadata metadata,
            AuditSeverity severity,
            string ipAddress = "",
            string userAgent = "",
            CancellationToken cancellationToken = default,
            AuditChange? change = null)
        {
            Rows.Add(new Row(actorId, action, target.Kind.Value, target.ResourceId, change));
            return Task.CompletedTask;
        }
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule NewRule(TestAutomationDbContext context, Guid? board = null, string actionType = "Webhook")
    {
        var action = actionType == "Webhook"
            ? AutomationActionDefinition.Create("Webhook", $$"""{"webhookPath":"{{HookPath}}"}""")
            : AutomationActionDefinition.Create("ChangeStatus", $$"""{"optionId":"{{OptionId}}"}""");
        var rule = AutomationRule.Create(
            Guid.CreateVersion7(), Workspace, "rule",
            AutomationConfiguration.Create(AutomationTriggerDefinition.Create("ItemCreated", "{}"), action),
            Actor, T0, board);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static SetAutomationRuleEnabledCommandHandler Switcher(TestAutomationDbContext context, RecordingAudit audit)
    {
        var capacity = new Mock<IBillingCapacityActions>();
        capacity.Setup(c => c.ConsumeAsync(It.IsAny<ConsumeCapacityRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsumeCapacityResult(AlreadyConsumed: false, Remaining: null));
        capacity.Setup(c => c.ReleaseAsync(It.IsAny<ReleaseCapacityRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseCapacityResult(AlreadyReleased: false, Remaining: null));
        return new SetAutomationRuleEnabledCommandHandler(
            context,
            Mock.Of<ICurrentUser>(u => u.UserId == Actor),
            Mock.Of<IDateTimeProvider>(c => c.UtcNow == T0),
            new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>()),
            capacity.Object,
            audit);
    }

    private static string Json(object? value) => JsonSerializer.Serialize(value);

    [Fact]
    public async Task EnableByAPerson_WritesOneRow_WithTheStatusChange_AndNoActionBody()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();

        await Switcher(context, audit).Handle(
            new SetAutomationRuleEnabledCommand(rule.Id, true, null, ExpectedVersion: rule.ConfigurationVersion), default);

        var row = audit.Rows.Should().ContainSingle().Subject;
        row.Action.Should().Be(AutomationRuleAudit.Enabled);
        row.ActorId.Should().Be(Actor);
        row.Kind.Should().Be(AutomationRuleAudit.RuleResourceKind);
        row.ResourceId.Should().Be(rule.Id);
        row.Change!.Before.Should().BeOfType<AutomationRuleAuditState>().Which.Status.Should().Be("Draft");
        row.Change.After.Should().BeOfType<AutomationRuleAuditState>().Which.Status.Should().Be("Active");
        Json(row.Change).Should().NotContain(HookPath).And.NotContain("webhookPath");
    }

    [Fact]
    public async Task EnableAnEnabledRule_IsANoOp_AndWritesNoRow()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();
        var handler = Switcher(context, audit);
        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, true, null, rule.ConfigurationVersion), default);

        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, true, null, rule.ConfigurationVersion), default);

        audit.Rows.Should().ContainSingle(row => row.Action == AutomationRuleAudit.Enabled);
    }

    [Fact]
    public async Task DisableByAPerson_WritesOneRow_WithTheActor()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();
        var handler = Switcher(context, audit);
        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, true, null, rule.ConfigurationVersion), default);

        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, false, null, rule.ConfigurationVersion), default);

        var disabled = audit.Rows.Should().ContainSingle(row => row.Action == AutomationRuleAudit.Disabled).Subject;
        disabled.ActorId.Should().Be(Actor);
        disabled.Change!.Before.Should().BeOfType<AutomationRuleAuditState>().Which.Status.Should().Be("Active");
        disabled.Change.After.Should().BeOfType<AutomationRuleAuditState>().Which.Status.Should().Be("Disabled");
    }

    private static SetAutomationRuleRunnerCommandHandler RunnerSwitcher(TestAutomationDbContext context, RecordingAudit audit) =>
        new(
            context,
            Mock.Of<ICurrentRequestContext>(r => r.UserId == Actor && r.RequireAccountId() == Guid.CreateVersion7()),
            Mock.Of<IDateTimeProvider>(c => c.UtcNow == T0),
            new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>()),
            audit);

    [Fact]
    public async Task RunnerChange_WritesOneRow_WithTheRunnerBeforeAndAfter_AndNoActionBody()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();
        var newRunner = Guid.CreateVersion7();

        await RunnerSwitcher(context, audit).Handle(
            new SetAutomationRuleRunnerCommand(rule.Id, newRunner, rule.ConfigurationVersion), default);

        var row = audit.Rows.Should().ContainSingle().Subject;
        row.Action.Should().Be(AutomationRuleAudit.RunnerChanged);
        row.ActorId.Should().Be(Actor);
        row.Kind.Should().Be(AutomationRuleAudit.RuleResourceKind);
        row.ResourceId.Should().Be(rule.Id);
        var before = row.Change!.Before.Should().BeOfType<AutomationRuleAuditState>().Subject;
        var after = row.Change.After.Should().BeOfType<AutomationRuleAuditState>().Subject;
        before.RunnerUserId.Should().Be(Actor);
        after.RunnerUserId.Should().Be(newRunner);
        after.Version.Should().Be(before.Version + 1);
        Json(row.Change).Should().NotContain(HookPath).And.NotContain("webhookPath");
    }

    [Fact]
    public async Task RunnerChange_ToTheSameRunner_OrOnAStaleVersion_WritesNoRow()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();
        var handler = RunnerSwitcher(context, audit);

        await handler.Handle(new SetAutomationRuleRunnerCommand(rule.Id, Actor, rule.ConfigurationVersion), default);
        var stale = () => handler.Handle(
            new SetAutomationRuleRunnerCommand(rule.Id, Guid.CreateVersion7(), rule.ConfigurationVersion + 1), default);

        await stale.Should().ThrowAsync<PreconditionFailedException>();
        audit.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task StaleVersion_IsRefused_AndWritesNoRow()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();

        var act = () => Switcher(context, audit).Handle(
            new SetAutomationRuleEnabledCommand(rule.Id, true, null, ExpectedVersion: rule.ConfigurationVersion + 1), default);

        await act.Should().ThrowAsync<PreconditionFailedException>();
        audit.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Edit_WritesOneEditedRow_WithTheNameBeforeAndAfter_AndNoActionBody()
    {
        using var context = NewContext();
        var rule = NewRule(context, Board, actionType: "ChangeStatus");
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();
        var handler = new UpdateAutomationRuleCommandHandler(
            context,
            Mock.Of<ICurrentRequestContext>(r => r.UserId == Actor && r.RequireAccountId() == Guid.CreateVersion7()),
            Mock.Of<IDateTimeProvider>(c => c.UtcNow == T0.AddHours(1)),
            new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>()),
            Mock.Of<IWorkActionPort>(),
            audit);

        await handler.Handle(new UpdateAutomationRuleCommand(
            rule.Id, "renamed", "ItemCreated", "{}",
            [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{OptionId}}"}""")],
            rule.ConfigurationVersion, null, Board), default);

        var row = audit.Rows.Should().ContainSingle().Subject;
        row.Action.Should().Be(AutomationRuleAudit.Edited);
        row.ActorId.Should().Be(Actor);
        row.Change!.Before.Should().BeOfType<AutomationRuleAuditState>().Which.Name.Should().Be("rule");
        row.Change.After.Should().BeOfType<AutomationRuleAuditState>().Which.Name.Should().Be("renamed");
        Json(row.Change).Should().NotContain(OptionId).And.NotContain("optionId");
    }

    [Fact]
    public async Task DeleteADraft_WritesOneRemovedRow()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();
        var handler = new DeleteAutomationRuleCommandHandler(
            context,
            Mock.Of<ICurrentRequestContext>(r => r.UserId == Actor),
            Mock.Of<IDateTimeProvider>(c => c.UtcNow == T0),
            new Mock<IBillingCapacityActions>().Object,
            audit);

        await handler.Handle(new DeleteAutomationRuleCommand(rule.Id), default);

        var row = audit.Rows.Should().ContainSingle().Subject;
        row.Action.Should().Be(AutomationRuleAudit.Removed);
        row.ActorId.Should().Be(Actor);
        row.Change!.After.Should().BeOfType<AutomationRuleAuditState>().Which.Status.Should().Be("Archived");
    }

    [Fact]
    public async Task DeleteThenRestore_WritesTheRemovedRowThenTheRestoredRow()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var audit = new RecordingAudit();
        var clock = Mock.Of<IDateTimeProvider>(c => c.UtcNow == T0);
        var requests = Mock.Of<ICurrentRequestContext>(r => r.UserId == Actor);
        await new DeleteAutomationRuleCommandHandler(context, requests, clock, new Mock<IBillingCapacityActions>().Object, audit)
            .Handle(new DeleteAutomationRuleCommand(rule.Id), default);

        await new RestoreAutomationRuleCommandHandler(context, requests, clock, audit)
            .Handle(new RestoreAutomationRuleCommand(rule.Id), default);

        audit.Rows.Select(row => row.Action).Should().Equal(AutomationRuleAudit.Removed, AutomationRuleAudit.Restored);
        audit.Rows[1].Change!.After.Should().BeOfType<AutomationRuleAuditState>().Which.Status.Should().Be("Disabled");
    }

    [Fact]
    public async Task PlatformDisable_WritesTheSystemActorAndTheReason_AndAnAlreadyStoppedRuleWritesNone()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var enabler = Switcher(context, new RecordingAudit());
        await enabler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, true, null, rule.ConfigurationVersion), default);
        var audit = new RecordingAudit();

        await AutomationRuleAudit.DisableByPlatformAsync(audit, rule, "The runner lost access.", T0, default);
        await AutomationRuleAudit.DisableByPlatformAsync(audit, rule, "The runner lost access.", T0, default);

        var row = audit.Rows.Should().ContainSingle().Subject;
        row.Action.Should().Be(AutomationRuleAudit.Disabled);
        row.ActorId.Should().Be(AutomationRuleAudit.SystemActor);
        row.Change!.After.Should().BeOfType<AutomationRuleAuditState>().Which.Reason.Should().Be("The runner lost access.");
    }
}
