
namespace Notrelix.Application.Features.Automation.DTOs;

/// <remarks><c>InvalidCode</c> (UC-AUT-B07) is the rule code of why a stored rule cannot run or be turned on (an unknown
/// trigger or action type, a configuration that no longer validates); null for a valid rule.</remarks>
public record AutomationRuleDto(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string TriggerType,
    string ActionType,
    string Configuration,
    bool IsEnabled,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    Guid? ExecutorUserId = null,
    string? DisabledReason = null,
    Guid? BoardId = null,
    string? TriggerConfiguration = null,
    long Version = 1,
    IReadOnlyList<AutomationActionDto>? Actions = null,
    string? Conditions = null,
    string? InvalidCode = null);

/// <summary>
/// UC-AUT-E07: what a person sees before turning a rule on. <c>Code</c> is stable (<c>invalid-configuration</c>,
/// <c>no-runner</c>, <c>runner-lost-access</c>, <c>broken-reference</c>); <c>Severity</c> is <c>blocking</c> (the enable
/// would refuse) or <c>warning</c>. A broken reference names its <c>Kind</c>, <c>Id</c> and <c>Field</c>; an invalid
/// configuration names the rule code in <c>Detail</c>.
/// </summary>
public record AutomationRuleCheckItemDto(string Code, string Severity, string? Kind = null, Guid? Id = null, string? Field = null, string? Detail = null)
{
    public const string Blocking = "blocking";
    public const string Warning = "warning";
}

public record AutomationRuleCheckDto(IReadOnlyList<AutomationRuleCheckItemDto> Items);

/// <summary>One action of a rule, in the order it runs.</summary>
public record AutomationActionDto(string Type, string? Configuration);

/// <summary>What happened to one action of an execution.</summary>
public record AutomationExecutionStepDto(int Index, string Type, string Status, string? Error);

/// <summary>
/// <c>FailureClass</c> (UC-AUT-I02, I04) is the stable code of why a Failed run failed or why a Queued run is
/// being retried (<c>target_gone</c>, <c>permission_revoked</c>, <c>invalid_configuration</c>, <c>rule_inactive</c>,
/// <c>target_rejected</c>, <c>outcome_unknown</c>, <c>transient</c>); null otherwise and for runs that failed before
/// the class was stored. <c>RerunOfExecutionId</c> and <c>RerunStepIndex</c> (UC-AUT-I03) name the failed run a run reran and
/// the action it started from; null for a run a fact started. <c>Error</c> stays a fixed English category (never provider text).
/// </summary>
public record AutomationExecutionDto(
    Guid Id,
    Guid WorkspaceId,
    Guid RuleId,
    AutomationExecutionStatus Status,
    int AttemptCount,
    string? Payload,
    string? Error,
    DateTime CreatedAt,
    long? RuleVersion = null,
    IReadOnlyList<AutomationExecutionStepDto>? Steps = null,
    string? FailureClass = null,
    Guid? RerunOfExecutionId = null,
    int? RerunStepIndex = null);

/// <summary>UC-AUT-G06: one step of a rule's test run, <c>would-run</c> or <c>not-run</c>.</summary>
public record AutomationRuleTestStepDto(int Index, string Type, string Outcome);

/// <summary>
/// UC-AUT-G06: what a rule would do for a sample item, with nothing run and nothing written. <c>Outcome</c> is
/// <c>would-run</c>, <c>conditions-not-met</c>, <c>conditions-unevaluable</c> (the item cannot be read) or <c>blocked</c>
/// (<c>Problems</c> lists what stops the rule, the same findings as the check before turning it on).
/// </summary>
public record AutomationRuleTestDto(
    string Outcome,
    IReadOnlyList<AutomationRuleCheckItemDto> Problems,
    IReadOnlyList<AutomationRuleTestStepDto> Steps);

/// <summary>UC-AUT-B06: a manual rule a person can run on an item of its board.</summary>
public record ManualAutomationRuleDto(Guid Id, string Name);

/// <summary>
/// UC-AUT-B06: what pressing Run kept. <c>Status</c> is the execution's status name; a Skipped run carries its
/// stable <c>Reason</c> (for example the item did not meet the rule's conditions).
/// </summary>
public record ManualAutomationRunDto(Guid ExecutionId, string Status, string? Reason);
