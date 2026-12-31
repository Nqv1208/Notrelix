namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>The trigger types the runtime fires today: Work Management facts the schedule worker (UC-AUT-B05) and a person pressing Run on an item (UC-AUT-B06).</summary>
public static class AutomationTriggerKinds
{
    public static bool HasConsumer(string? type) =>
        type is "ItemCreated" or "ItemMovedToGroup" or "ItemAssigned" or "ScheduleTrigger" or "Manual" or "ProviderEvent";
}
