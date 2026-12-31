using System.Text.Json;
using Notrelix.Domain.Automation.Scheduled;

namespace Notrelix.Domain.Automation.RulesEngine;

public static class AutomationTriggerValidator
{
    public static void Validate(AutomationTriggerDefinition trigger)
    {
        AutomationSecretFieldGuard.Ensure(trigger.Configuration);

        switch (trigger.Type)
        {
            case "ScheduleTrigger":
                ValidateScheduleConfig(trigger.Configuration);
                break;
            case "FieldChanged":
                ValidateFieldChangedConfig(trigger.Configuration);
                break;
            case "ItemMovedToGroup":
                ValidateItemMovedToGroupConfig(trigger.Configuration);
                break;
            case "ProviderEvent":
                ValidateProviderEventConfig(trigger.Configuration);
                break;
            case "ItemCreated":
            case "ItemUpdated":
            case "ItemDeleted":
            case "FormSubmitted":
            case "ItemAssigned":
            case "Manual":
                ValidateHasJsonConfig(trigger.Configuration);
                break;
            default:
                throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_UnknownTriggerType, $"Unknown trigger type '{trigger.Type}'.");
        }
    }

    private static void ValidateProviderEventConfig(string? configuration)
    {
        if (!ProviderEventTrigger.TryParse(configuration, out _, out _))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Trigger_InvalidConfigJson,
                "A provider event trigger needs a linked repository and one of its event types.");
    }

    private static void ValidateHasJsonConfig(string? configuration)
    {
        if (configuration is null) return;
        try
        {
            using var doc = JsonDocument.Parse(configuration);
        }
        catch (JsonException ex)
        {
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Trigger_InvalidConfigJson, $"Invalid trigger configuration JSON: {ex.Message}");
        }
    }

    private static void ValidateScheduleConfig(string? configuration)
    {
        // The shape the runtime runs (daily or weekly, IANA zone) is accepted; the structural cron or interval check
        // below stays as it was. Saving refuses a cron or interval schedule, which nothing runs (ScheduleTriggerConfiguration).
        if (ScheduleTriggerConfiguration.TryParse(configuration, out _, out _)) return;

        if (string.IsNullOrWhiteSpace(configuration))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidScheduleTriggerJson, "ScheduleTrigger requires a configuration with 'cron' or 'interval' property.");

        try
        {
            using var doc = JsonDocument.Parse(configuration);
            var root = doc.RootElement;

            if (!root.TryGetProperty("cron", out _) && !root.TryGetProperty("interval", out _))
                throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidScheduleTriggerJson, "ScheduleTrigger configuration must contain 'cron' or 'interval'.");
        }
        catch (JsonException ex)
        {
            throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidScheduleTriggerJson, $"Invalid ScheduleTrigger configuration JSON: {ex.Message}");
        }
    }

    private static void ValidateFieldChangedConfig(string? configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidFieldChangedJson, "FieldChanged trigger requires a configuration with 'fieldId' property.");

        try
        {
            using var doc = JsonDocument.Parse(configuration);
            var root = doc.RootElement;

            if (!root.TryGetProperty("fieldId", out _))
                throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidFieldChangedJson, "FieldChanged trigger configuration must contain 'fieldId'.");
        }
        catch (JsonException ex)
        {
            throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidFieldChangedJson, $"Invalid FieldChanged configuration JSON: {ex.Message}");
        }
    }

    private static void ValidateItemMovedToGroupConfig(string? configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidItemMovedToGroupJson, "ItemMovedToGroup trigger requires a configuration with 'groupId' or 'fromGroupId' property.");

        try
        {
            using var doc = JsonDocument.Parse(configuration);
            var root = doc.RootElement;

            if (!root.TryGetProperty("groupId", out _) && !root.TryGetProperty("fromGroupId", out _))
                throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidItemMovedToGroupJson, "ItemMovedToGroup trigger configuration must contain 'groupId' or 'fromGroupId'.");
        }
        catch (JsonException ex)
        {
            throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidItemMovedToGroupJson, $"Invalid ItemMovedToGroup configuration JSON: {ex.Message}");
        }
    }
}
