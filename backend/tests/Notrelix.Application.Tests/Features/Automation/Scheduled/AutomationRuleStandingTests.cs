using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>The stop reason the enable checks give a rule, which the board unarchive and the schedule worker both apply.</summary>
public class AutomationRuleStandingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid OptionId = Guid.CreateVersion7();

    private static AutomationRule BoardRule(Guid boardId) => AutomationRule.Create(
        AccountId, WorkspaceId, "board rule",
        AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ItemCreated"),
            AutomationActionDefinition.Create(
                AutomationActionConfigs.Types.ChangeStatus, $$"""{"optionId":"{{OptionId}}"}""")),
        UserId, T0, boardId);

    private static AutomationRule ScheduledRule() => AutomationRule.Create(
        AccountId, WorkspaceId, "scheduled rule",
        AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ScheduleTrigger", """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}"""),
            AutomationActionDefinition.Create("Webhook", """{"webhookPath":"digest"}""")),
        UserId, T0);

    private static AutomationRuleStanding Standing(Mock<IWorkActionPort> port, string role = "Owner") =>
        new(new AutomationExecutorAuthority(port.Object), Members(role));

    /// <summary>The runner's current membership: an active member with the given built-in role.</summary>
    internal static IWorkspaceMemberFacts Members(string role)
    {
        var members = new Mock<IWorkspaceMemberFacts>();
        members.Setup(m => m.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkspaceMemberFact(UserId, role, true));
        return members.Object;
    }

    [Fact]
    public async Task AHealthyRule_HasNoStopReason()
    {
        var port = new Mock<IWorkActionPort>();

        (await Standing(port).FindStopReasonAsync(BoardRule(Guid.NewGuid()), CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task ATargetThatIsGone_GivesTheEnableReason()
    {
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureStatusOptionAsync(It.IsAny<Guid>(), OptionId, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Status", OptionId));

        var reason = await Standing(port).FindStopReasonAsync(BoardRule(Guid.NewGuid()), CancellationToken.None);

        reason.Should().StartWith("The rule cannot be enabled: 1 target(s)");
    }

    [Fact]
    public async Task ARunnerWhoLostPermission_GivesTheRunnerReason()
    {
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.EnsureBoardGroupAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException());

        var reason = await Standing(port).FindStopReasonAsync(BoardRule(Guid.NewGuid()), CancellationToken.None);

        reason.Should().Be(AutomationRuleStanding.RunnerNoLongerPermittedReason);
    }

    [Fact]
    public async Task AnInvalidRule_GivesItsValidationReason_AndNeverAsksTheRunner()
    {
        var rule = ScheduledRule();
        typeof(AutomationRule)
            .GetProperty(nameof(AutomationRule.Configuration))!
            .SetValue(rule, AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ScheduleTrigger", """{"repeat":"hourly"}"""),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"digest"}""")));
        var port = new Mock<IWorkActionPort>(MockBehavior.Strict);

        var reason = await Standing(port).FindStopReasonAsync(rule, CancellationToken.None);

        reason.Should().NotBeNullOrWhiteSpace();
        port.VerifyNoOtherCalls();
    }
}
