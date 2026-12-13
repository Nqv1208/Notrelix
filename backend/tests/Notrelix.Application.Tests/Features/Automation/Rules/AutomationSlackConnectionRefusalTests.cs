using Notrelix.Application.Features.Automation.Ports;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Commands.CreateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Governance.Permissions;
using BusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Automation.Rules;

/// <summary>
/// A Slack action is saved only for a connection that can post now, and each refusal reaches the form under its own
/// stable code. Creating one needs ManageIntegrations as a Webhook does. No Slack call is made: the check is a fake.
/// </summary>
public sealed class AutomationSlackConnectionRefusalTests
{
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Connection = Guid.CreateVersion7();

    private static AutomationActionDefinition Slack() => AutomationActionDefinition.Create(
        "SlackMessage", $$"""{"connectionId":"{{Connection}}","channel":"#general","text":"Done"}""");

    private static Task Save(string? refusal)
    {
        var check = new Mock<IAutomationSlackConnectionCheck>();
        check.Setup(c => c.CheckUsableAsync(Workspace, Connection, It.IsAny<CancellationToken>())).ReturnsAsync(refusal);
        var sut = new AutomationExecutorAuthority(Mock.Of<IWorkActionPort>(), check.Object);
        return sut.EnsureCanExecuteAsync(Guid.CreateVersion7(), Workspace, Guid.CreateVersion7(), Slack(), default, null);
    }

    [Theory]
    [InlineData(AutomationRuleCodes.Automation_Action_SlackConnectionNotFound)]
    [InlineData(AutomationRuleCodes.Automation_Action_SlackConnectionNotActive)]
    [InlineData(AutomationRuleCodes.Automation_Action_SlackConnectionExpired)]
    [InlineData(AutomationRuleCodes.Automation_Action_SlackConnectionNotGranted)]
    public async Task AConnectionThatCannotPost_IsRefusedWithItsOwnCode(string code)
    {
        var save = () => Save(code);

        (await save.Should().ThrowAsync<BusinessRuleException>()).Which.RuleCode.Should().Be(code);
    }

    [Fact]
    public async Task AUsableConnection_IsSaved() => await Save(null);

    [Fact]
    public void CreatingASlackRule_NeedsManageIntegrations_AsAWebhookRuleDoes()
    {
        var command = new CreateAutomationRuleCommand(
            Workspace, "r", "ItemCreated", "SlackMessage", "{}",
            Actions: [new RuleActionInput("SlackMessage", "{}")]);

        ((IRequireAdditionalPermission)command).AdditionalActionNames.Should().Equal(nameof(PermissionAction.ManageIntegrations));
    }
}
