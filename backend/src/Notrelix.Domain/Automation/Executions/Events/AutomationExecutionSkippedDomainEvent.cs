namespace Notrelix.Domain.Automation.Executions.Events;

[EventName("automation.automation-execution-skipped")]
public sealed record AutomationExecutionSkippedDomainEvent(
    Guid AccountId,
    Guid WorkspaceId,
    Guid ExecutionId,
    Guid RuleId,
    DateTimeOffset OccurredAt
) : WorkspaceScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
