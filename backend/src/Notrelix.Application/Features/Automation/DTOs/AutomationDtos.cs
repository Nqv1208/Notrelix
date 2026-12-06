
namespace Notrelix.Application.Features.Automation.DTOs;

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
    string? Conditions = null);

/// <summary>One action of a rule, in the order it runs.</summary>
public record AutomationActionDto(string Type, string? Configuration);

/// <summary>What happened to one action of an execution.</summary>
public record AutomationExecutionStepDto(int Index, string Type, string Status, string? Error);

/// <summary>
/// <c>FailureClass</c> (UC-AUT-I02, I04) is the stable code of why a Failed run failed or why a Queued run is
/// being retried (<c>target_gone</c>, <c>permission_revoked</c>, <c>invalid_configuration</c>, <c>rule_inactive</c>,
/// <c>target_rejected</c>, <c>outcome_unknown</c>, <c>transient</c>); null otherwise and for runs that failed before
/// the class was stored. <c>Error</c> stays a fixed English category (never provider text).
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
    string? FailureClass = null);
