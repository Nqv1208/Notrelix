using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Automation.Scheduled;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>One action of a rule as the caller sends it.</summary>
public sealed record RuleActionInput(string Type, string? Configuration);

/// <summary>
/// Builds a rule's configuration from what the author sent: one trigger, optional conditions (all or any, one nested group)
/// and up to five ordered actions. Only triggers with a consumer and actions with an executor are accepted, and a board rule
/// takes no integration action (those need the integrations permission). A scheduled rule may belong to a board (UC-AUT-B05).
/// </summary>
public static class AutomationRuleAssembler
{
    public static AutomationConfiguration Assemble(
        string triggerEvent,
        string? triggerConfiguration,
        Guid? boardId,
        IReadOnlyList<RuleActionInput> actions,
        string? conditions)
    {
        if (actions.Count == 0)
            throw Invalid("A rule needs at least one action.");

        var isSchedule = string.Equals(triggerEvent, "ScheduleTrigger", StringComparison.OrdinalIgnoreCase);
        var isProvider = string.Equals(triggerEvent, ProviderEventTrigger.Type, StringComparison.OrdinalIgnoreCase);
        // UC-AUT-B08: a provider event has no board item, so the rule is a workspace rule with integration actions.
        if (isProvider && boardId is not null)
            throw Invalid("A provider event rule belongs to the workspace, not to a board.");
        // A rule without a board keeps the single configuration both its trigger and action read, except a schedule,
        // whose trigger configuration is always its own.
        var trigger = AutomationTriggerDefinition.Create(
            triggerEvent, boardId is null && !isSchedule && !isProvider ? actions[0].Configuration : triggerConfiguration);
        // AIREQ024: a trigger nothing fires yet is refused here, never saved to wait forever.
        if (!AutomationTriggerKinds.HasConsumer(trigger.Type))
            throw new DomainBusinessRuleException(
                AutomationRuleCodes.Automation_Trigger_NotRunnable, $"The trigger '{triggerEvent}' cannot run yet.");
        if (isSchedule && !ScheduleTriggerConfiguration.TryParse(trigger.Configuration, out _, out var scheduleReason))
            throw new DomainBusinessRuleException(
                AutomationRuleCodes.Automation_Trigger_NotRunnable, $"The trigger '{triggerEvent}' cannot run yet: {scheduleReason}");

        // UC-AUT-B06: a manual rule runs on one item a person picks, so it belongs to a board.
        if (trigger.Type == "Manual" && boardId is null)
            throw Invalid("A manual rule needs a board; it runs on an item of that board.");

        var definitions = new List<AutomationActionDefinition>();
        foreach (var input in actions)
        {
            var definition = AutomationActionDefinition.Create(input.Type, input.Configuration);
            if (!AutomationActionConfigs.HasExecutor(definition.Type))
                throw new DomainBusinessRuleException(
                    AutomationRuleCodes.Automation_Action_NotRunnable, $"The action '{definition.Type}' cannot run yet.");
            if (boardId is not null && AutomationActionKinds.IsIntegration(definition.Type))
                throw Invalid("A board rule cannot use an integration action.");
            if (boardId is null && definition.Type is not (AutomationActionConfigs.Types.MoveItem or AutomationActionConfigs.Types.Webhook
                or AutomationActionConfigs.Types.SlackMessage))
                throw Invalid($"The action '{definition.Type}' needs a board rule.");
            if (definition.Type is AutomationActionConfigs.Types.Webhook or AutomationActionConfigs.Types.SlackMessage)
                AutomationActionValidator.Validate(definition);
            definitions.Add(definition);
        }

        if (isSchedule && boardId is null)
        {
            // A workspace occurrence has no item and no actor to act for: only webhook actions can run.
            // A board occurrence fans out over the board's items at fire time, so its item actions and conditions are valid.
            if (definitions.Any(d => AutomationActionConfigs.ActsOnItem(d.Type)))
                throw Invalid("A scheduled rule can only send webhooks; item actions need an item.");
            if (!string.IsNullOrWhiteSpace(conditions))
                throw Invalid("A scheduled rule cannot have conditions; conditions read an item.");
        }

        if (isProvider && definitions.Any(d => AutomationActionConfigs.ActsOnItem(d.Type)))
            throw Invalid("A provider event rule can only send webhooks or Slack messages; item actions need an item.");

        AutomationConditionDefinition? condition = null;
        if (!string.IsNullOrWhiteSpace(conditions))
        {
            if (boardId is null || !AutomationConditions.TryParse(conditions, out var parsed))
                throw Invalid("Conditions need a board rule and must be well formed.");
            if (isSchedule && parsed.Tests().Any(t => t.Condition.Kind is "actor" or "team"))
                throw Invalid("A scheduled rule has no person who caused it; remove the person and team conditions.");
            condition = AutomationConditionDefinition.Create(conditions);
        }

        return AutomationConfiguration.Create(trigger, definitions[0], condition, definitions.Skip(1));
    }

    private static DomainBusinessRuleException Invalid(string message) =>
        new(AutomationRuleCodes.Automation_Action_InvalidConfigJson, message);
}
