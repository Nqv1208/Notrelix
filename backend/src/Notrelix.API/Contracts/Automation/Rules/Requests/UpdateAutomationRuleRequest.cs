namespace Notrelix.API.Contracts.Automation.Rules.Requests;

/// <summary>
/// The new definition of a rule (a new version). <c>BoardId</c> names the board the caller manages
/// when they are not a workspace Owner or Admin; it must be the rule's board. <c>ExpectedVersion</c> is the
/// rule's <c>version</c> the caller read; a stale one answers 412 and changes nothing.
/// </summary>
public sealed record UpdateAutomationRuleRequest(
    string Name,
    string TriggerEvent,
    IReadOnlyList<AutomationActionRequest> Actions,
    string? TriggerConfiguration = null,
    string? Conditions = null,
    Guid? BoardId = null,
    long? ExpectedVersion = null);
