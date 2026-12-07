namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>The trigger types a Work Management fact fires today; the rule evaluator matches on exactly these.</summary>
public static class AutomationTriggerKinds
{
    public static bool HasConsumer(string? type) =>
        type is "ItemCreated" or "ItemMovedToGroup" or "ItemAssigned";
}
