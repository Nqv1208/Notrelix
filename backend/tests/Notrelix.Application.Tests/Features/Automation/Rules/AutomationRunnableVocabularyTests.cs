using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.RulesEngine;
using BusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Automation.Rules;

/// <summary>
/// AIREQ024 and AIREQ025: a rule is saved only with a trigger a fact fires and an action an executor runs; anything else
/// is refused at save with its own stable code, so it never sits enabled and silent.
/// </summary>
public sealed class AutomationRunnableVocabularyTests
{
    private static readonly Guid Option = Guid.CreateVersion7();
    private static readonly Guid Group = Guid.CreateVersion7();
    private static readonly string Status = $$"""{"optionId":"{{Option}}"}""";

    private static AutomationConfiguration Assemble(string trigger, string? triggerConfiguration, string actionType, string actionJson) =>
        AutomationRuleAssembler.Assemble(
            trigger, triggerConfiguration, Guid.CreateVersion7(), [new RuleActionInput(actionType, actionJson)], null);

    [Theory]
    [InlineData("ItemCreated", "{}")]
    [InlineData("ItemMovedToGroup", """{"groupId":"11111111-1111-1111-1111-111111111111"}""")]
    [InlineData("ItemAssigned", "{}")]
    public void ATriggerAFactFires_IsSaved(string trigger, string configuration) =>
        Assemble(trigger, configuration, "ChangeStatus", Status).Trigger.Type.Should().Be(trigger);

    [Theory]
    [InlineData("ItemUpdated", "{}")]
    [InlineData("FieldChanged", """{"fieldId":"11111111-1111-1111-1111-111111111111"}""")]
    [InlineData("ItemDeleted", "{}")]
    [InlineData("FormSubmitted", "{}")]
    [InlineData("ScheduleTrigger", """{"cron":"0 9 * * *"}""")]
    public void ATriggerNoFactFiresYet_IsRefusedWithItsOwnCode(string trigger, string configuration)
    {
        var save = () => Assemble(trigger, configuration, "ChangeStatus", Status);

        save.Should().Throw<BusinessRuleException>()
            .Which.RuleCode.Should().Be(AutomationRuleCodes.Automation_Trigger_NotRunnable);
    }

    [Fact]
    public void ASlackMessageAction_IsSaved_OnAWorkspaceRule_WithItsConnectionChannelAndText() =>
        AutomationRuleAssembler.Assemble(
                "ItemCreated", "{}", null,
                [new RuleActionInput("SlackMessage", """{"connectionId":"6f1c2a3e-0000-4000-8000-000000000001","channel":"C0123456789","text":"Done"}""")],
                null)
            .Action.Type.Should().Be("SlackMessage");

    [Fact]
    public void AnActionWithoutAnExecutor_IsRefusedWithItsOwnCode()
    {
        const string action = "CreateItem";
        var json = $$"""{"targetGroupId":"{{Group}}"}""";

        var save = () => Assemble("ItemCreated", "{}", action, json);

        save.Should().Throw<BusinessRuleException>()
            .Which.RuleCode.Should().Be(AutomationRuleCodes.Automation_Action_NotRunnable);
    }
}
