using Notrelix.Application.Common.Auditing;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleEnabled;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Billing.Public.Capacity;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Rules;

/// <summary>
/// UC-AUT-E01, E02: a switch quotes the rule version the caller read. A stale version is refused and changes
/// nothing, a switch to the state the rule already has is a no-op with no version bump, and the command is
/// idempotent and needs a version before it reaches the handler.
/// </summary>
public sealed class AutomationRuleSwitchVersionTests
{
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule NewRule(TestAutomationDbContext context)
    {
        var rule = AutomationRule.Create(
            Guid.CreateVersion7(), Workspace, "rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated", "{}"),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"some-hook"}""")),
            Actor, T0, boardId: null);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static (SetAutomationRuleEnabledCommandHandler Handler, Mock<IBillingCapacityActions> Capacity) Switcher(TestAutomationDbContext context)
    {
        var capacity = new Mock<IBillingCapacityActions>();
        capacity.Setup(c => c.ConsumeAsync(It.IsAny<ConsumeCapacityRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsumeCapacityResult(AlreadyConsumed: false, Remaining: null));
        capacity.Setup(c => c.ReleaseAsync(It.IsAny<ReleaseCapacityRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseCapacityResult(AlreadyReleased: false, Remaining: null));
        var handler = new SetAutomationRuleEnabledCommandHandler(
            context,
            Mock.Of<ICurrentUser>(u => u.UserId == Actor),
            Mock.Of<IDateTimeProvider>(c => c.UtcNow == T0),
            new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>()),
            capacity.Object, new Mock<IAuditService>().Object);
        return (handler, capacity);
    }

    [Fact]
    public async Task StaleVersion_IsRefused_AndTheRuleAndItsSlotAreUntouched()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var (handler, capacity) = Switcher(context);

        var act = () => handler.Handle(
            new SetAutomationRuleEnabledCommand(rule.Id, true, null, ExpectedVersion: rule.ConfigurationVersion + 1), default);

        var refused = await act.Should().ThrowAsync<PreconditionFailedException>();
        refused.Which.ErrorCode.Should().Be("automation.rule.version-conflict");
        rule.Status.Should().Be(AutomationRuleStatus.Draft);
        capacity.Verify(c => c.ConsumeAsync(It.IsAny<ConsumeCapacityRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CurrentVersion_Switches_AndAnEditElsewhereMakesTheNextSwitchStale()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var (handler, _) = Switcher(context);
        var read = rule.ConfigurationVersion;

        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, true, null, read), default);
        rule.IsEnabled.Should().BeTrue();
        rule.ConfigurationVersion.Should().Be(read, "switching never changes the definition version");

        // Someone else edits the rule, then this screen (still on the old version) turns it off.
        rule.Revise("rule v2", rule.Configuration, Actor, T0);
        var act = () => handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, false, null, read), default);
        await act.Should().ThrowAsync<PreconditionFailedException>();
        rule.IsEnabled.Should().BeTrue("the stale switch changed nothing");
    }

    [Fact]
    public async Task SwitchingToTheStateItAlreadyHas_IsANoOp_WithNoVersionBump_AndNoSecondSlot()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        await context.SaveChangesAsync();
        var (handler, capacity) = Switcher(context);
        var version = rule.ConfigurationVersion;

        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, true, null, version), default);
        var aggregateVersion = rule.Version;
        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, true, null, version), default);

        rule.Version.Should().Be(aggregateVersion, "enabling an enabled rule is a no-op");
        capacity.Verify(c => c.ConsumeAsync(It.IsAny<ConsumeCapacityRequest>(), It.IsAny<CancellationToken>()), Times.Once);

        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, false, null, version), default);
        var afterDisable = rule.Version;
        await handler.Handle(new SetAutomationRuleEnabledCommand(rule.Id, false, null, version), default);
        rule.Version.Should().Be(afterDisable, "disabling a disabled rule is a no-op");
        capacity.Verify(c => c.ReleaseAsync(It.IsAny<ReleaseCapacityRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void TheCommandNeedsAVersion_AndIsIdempotent()
    {
        new SetAutomationRuleEnabledCommandValidator()
            .Validate(new SetAutomationRuleEnabledCommand(Guid.NewGuid(), true))
            .IsValid.Should().BeFalse("a switch without the version it read is not accepted");
        new SetAutomationRuleEnabledCommandValidator()
            .Validate(new SetAutomationRuleEnabledCommand(Guid.NewGuid(), true, null, 1))
            .IsValid.Should().BeTrue();
        typeof(SetAutomationRuleEnabledCommand).Should().BeAssignableTo<IIdempotentRequest>();
    }
}
