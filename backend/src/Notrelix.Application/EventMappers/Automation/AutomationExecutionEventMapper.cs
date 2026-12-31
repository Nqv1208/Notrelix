using Notrelix.Application.Events.Automation;
using Notrelix.Domain.Automation.Executions.Events;

namespace Notrelix.Application.EventMappers.Automation;

/// <summary>
/// Maps the lifecycle facts of an Automation run to <c>automation.execution-changed</c> (outbox, same transaction as the
/// state change). A run entering the queue is <c>started</c> (it appears in the log), a run starting its work is
/// <c>step-updated</c>, a run that finished well, was cancelled or skipped is <c>completed</c>, a failed run is <c>failed</c>.
/// </summary>
public sealed class AutomationExecutionEventMapper : IIntegrationEventMapper
{
    public const string Started = "started";
    public const string StepUpdated = "step-updated";
    public const string Completed = "completed";
    public const string Failed = "failed";

    public IReadOnlyList<IntegrationEventMapping> Map(IDomainEvent domainEvent)
    {
        var changed = domainEvent switch
        {
            AutomationExecutionQueuedDomainEvent e => Changed(e, e.AccountId, e.WorkspaceId, e.ExecutionId, e.RuleId, Started),
            AutomationExecutionStartedDomainEvent e => Changed(e, e.AccountId, e.WorkspaceId, e.ExecutionId, e.RuleId, StepUpdated),
            AutomationExecutionSucceededDomainEvent e => Changed(e, e.AccountId, e.WorkspaceId, e.ExecutionId, e.RuleId, Completed),
            AutomationExecutionCancelledDomainEvent e => Changed(e, e.AccountId, e.WorkspaceId, e.ExecutionId, e.RuleId, Completed),
            AutomationExecutionSkippedDomainEvent e => Changed(e, e.AccountId, e.WorkspaceId, e.ExecutionId, e.RuleId, Completed),
            AutomationExecutionFailedDomainEvent e => Changed(e, e.AccountId, e.WorkspaceId, e.ExecutionId, e.RuleId, Failed),
            _ => null,
        };
        if (changed is null) return [];
        // A successful run is also a fact of its own, for who counts runs (Billing metering).
        return domainEvent is AutomationExecutionSucceededDomainEvent s
            ?
            [
                new IntegrationEventMapping(changed),
                new IntegrationEventMapping(new AutomationExecutionSucceededV1(
                    EventId: Guid.CreateVersion7(),
                    AccountId: s.AccountId,
                    WorkspaceId: s.WorkspaceId,
                    ExecutionId: s.ExecutionId,
                    CorrelationId: s.EventId,
                    OccurredAt: s.OccurredAt)),
            ]
            : [new IntegrationEventMapping(changed)];
    }

    private static AutomationExecutionChangedV1 Changed(
        IDomainEvent source, Guid accountId, Guid workspaceId, Guid executionId, Guid ruleId, string change) =>
        new(
            EventId: Guid.CreateVersion7(),
            AccountId: accountId,
            WorkspaceId: workspaceId,
            ExecutionId: executionId,
            RuleId: ruleId,
            Change: change,
            CorrelationId: source.EventId,
            OccurredAt: source.OccurredAt);
}
