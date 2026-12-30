using Notrelix.Domain.Automation.Executions.Events;
namespace Notrelix.Domain.Automation.Executions;

public class AutomationExecutionStep : Entity
{
    public Guid ExecutionId { get; private set; }
    public Guid ActionId { get; private set; }
    public AutomationExecutionStatus Status { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? Error { get; private set; }

    private AutomationExecutionStep() : base() { }

    public static AutomationExecutionStep Create(Guid executionId, Guid actionId)
    {
        return new AutomationExecutionStep
        {
            ExecutionId = executionId,
            ActionId = actionId,
            Status = AutomationExecutionStatus.Queued
        };
    }

    public void Start(DateTimeOffset startedAt)
    {
        if (Status != AutomationExecutionStatus.Queued)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Step_CannotStartUnlessQueued, "Step can only start from Queued state.");
        Status = AutomationExecutionStatus.Running;
        StartedAt = startedAt;
    }

    public void Succeed(DateTimeOffset finishedAt)
    {
        if (Status != AutomationExecutionStatus.Running)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Step_CannotSucceedUnlessRunning, "Step can only succeed from Running state.");
        Status = AutomationExecutionStatus.Succeeded;
        FinishedAt = finishedAt;
    }

    public void Fail(string error, DateTimeOffset finishedAt)
    {
        if (Status != AutomationExecutionStatus.Running)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Step_CannotFailUnlessRunning, "Step can only fail from Running state.");
        Status = AutomationExecutionStatus.Failed;
        Error = error;
        FinishedAt = finishedAt;
    }
}

public class AutomationExecution : AggregateRoot, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid RuleId { get; private set; }
    public Guid TriggerId { get; private set; }
    public AutomationExecutionStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? Error { get; private set; }

    /// <summary>UC-AUT-I04: the stable class of the last failure or retried attempt; null for a legacy row or no failure.</summary>
    public AutomationFailureClass? FailureClass { get; private set; }
    public string? Payload { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastResponse { get; private set; }

    /// <summary>
    /// AUT-022: the Automation execution whose action produced the fact that
    /// triggered this one (null for a fact not caused by Automation).
    /// </summary>
    public Guid? CausationExecutionId { get; private set; }

    /// <summary>Recursion depth: 0 for a fact not caused by Automation, parent depth + 1 otherwise.</summary>
    public int ChainDepth { get; private set; }

    /// <summary>The version of the rule this execution started on; it finishes on that version.</summary>
    public long? RuleVersion { get; private set; }

    /// <summary>The rule's configuration as it was when this execution started (Application-owned JSON).</summary>
    public string? ConfigurationSnapshot { get; private set; }

    /// <summary>The item the trigger fact was about (board rules), kept so a manual rerun can act on the same item.</summary>
    public Guid? TriggerItemId { get; private set; }

    /// <summary>The trusted actor of the trigger fact, kept for the same reason.</summary>
    public Guid? TriggerActorUserId { get; private set; }

    /// <summary>
    /// The scheduled occurrence this execution belongs to (UC-AUT-B05); null for an execution a fact started. Every
    /// execution a scheduled occurrence fans out to shares it, so the rate limit counts that occurrence once.
    /// </summary>
    public Guid? ScheduledOccurrenceId { get; private set; }

    /// <summary>UC-AUT-I03: the failed execution this one reruns; null for an execution a fact started.</summary>
    public Guid? RerunOfExecutionId { get; private set; }

    /// <summary>UC-AUT-I03: the action (zero-based) the rerun starts from.</summary>
    public int? RerunStepIndex { get; private set; }

    private readonly List<AutomationExecutionStep> _steps = new();
    public IReadOnlyCollection<AutomationExecutionStep> Steps => _steps.AsReadOnly();

    private AutomationExecution() : base() { }

    /// <summary>
    /// UC-AUT-C02: records a fact whose rule conditions were evaluated and not met. The execution is retained
    /// as Skipped (no action runs, nothing is dispatched, and it is not a failure, so it never counts toward
    /// the consecutive-failure limit). <paramref name="skipReason"/> names the stable reason when the rule did not run for a
    /// reason other than its conditions (UC-WSP-D06: <c>account.suspended</c>).
    /// </summary>
    public static AutomationExecution CreateSkipped(
        Guid accountId,
        Guid workspaceId,
        Guid ruleId,
        Guid triggerId,
        DateTimeOffset occurredAt,
        long? ruleVersion,
        string? configurationSnapshot,
        DateTimeOffset skippedAt,
        string? skipReason = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(ruleId);
        Guard.NotEmpty(triggerId);

        var execution = new AutomationExecution
        {
            // The stable code of why nothing ran when it is not a condition (for example account.suspended); null for a condition not met.
            Error = skipReason,
            AccountId = accountId,
            WorkspaceId = workspaceId,
            RuleId = ruleId,
            TriggerId = triggerId,
            Status = AutomationExecutionStatus.Skipped,
            StartedAt = occurredAt,
            FinishedAt = skippedAt,
            AttemptCount = 0,
            ChainDepth = 0,
            RuleVersion = ruleVersion,
            ConfigurationSnapshot = configurationSnapshot
        };

        execution.SetAuditOnCreate(null, skippedAt);
        return execution;
    }

    public static AutomationExecution Create(
        Guid accountId,
        Guid workspaceId,
        Guid ruleId,
        Guid triggerId,
        DateTimeOffset startedAt,
        Guid? causationExecutionId = null,
        int chainDepth = 0,
        long? ruleVersion = null,
        string? configurationSnapshot = null,
        Guid? triggerItemId = null,
        Guid? triggerActorUserId = null,
        Guid? scheduledOccurrenceId = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(ruleId);
        Guard.NotEmpty(triggerId);
        if (chainDepth < 0 || (causationExecutionId is null) != (chainDepth == 0))
            throw new ArgumentException("A caused execution needs a causation id and a depth of at least 1; an uncaused one has depth 0.", nameof(chainDepth));

        var execution = new AutomationExecution
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            RuleId = ruleId,
            TriggerId = triggerId,
            Status = AutomationExecutionStatus.Queued,
            StartedAt = startedAt,
            AttemptCount = 0,
            CausationExecutionId = causationExecutionId,
            ChainDepth = chainDepth,
            RuleVersion = ruleVersion,
            ConfigurationSnapshot = configurationSnapshot,
            TriggerItemId = triggerItemId,
            TriggerActorUserId = triggerActorUserId,
            ScheduledOccurrenceId = scheduledOccurrenceId,
        };

        execution.SetAuditOnCreate(null, startedAt);
        execution.RaiseDomainEvent(new AutomationExecutionQueuedDomainEvent(accountId, workspaceId, execution.Id, ruleId, startedAt));
        return execution;
    }

    /// <summary>
    /// UC-AUT-I03: a new Queued execution that reruns <paramref name="original"/> from action <paramref name="stepIndex"/>
    /// on the same rule version snapshot. The original is never changed. <paramref name="progress"/> marks the actions
    /// before the step as already done, so only the step and the actions after it run.
    /// </summary>
    public static AutomationExecution CreateRerun(
        AutomationExecution original, int stepIndex, Guid triggerId, string progress, DateTimeOffset now)
    {
        Guard.NotNull(original);
        if (stepIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(stepIndex));

        var rerun = Create(
            original.AccountId, original.WorkspaceId, original.RuleId, triggerId, now,
            original.CausationExecutionId, original.ChainDepth,
            original.RuleVersion, original.ConfigurationSnapshot,
            original.TriggerItemId, original.TriggerActorUserId);
        rerun.RerunOfExecutionId = original.Id;
        rerun.RerunStepIndex = stepIndex;
        rerun.LastResponse = progress;
        return rerun;
    }

    /// <summary>Records which actions have run and how (Application-owned JSON), so a redelivery resumes after them.</summary>
    public void RecordProgress(string progress)
    {
        LastResponse = progress;
        IncrementVersion();
    }

    public void SetPayload(string payload)
    {
        Payload = payload;
        IncrementVersion();
    }

    public void Start(DateTimeOffset startedAt)
    {
        if (Status != AutomationExecutionStatus.Queued)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_CannotStartUnlessQueued, "Execution can only start from Queued state.");
        Status = AutomationExecutionStatus.Running;
        StartedAt = startedAt;
        IncrementVersion();
        RaiseDomainEvent(new AutomationExecutionStartedDomainEvent(AccountId, WorkspaceId, Id, RuleId, startedAt));
    }

    public void Succeed(DateTimeOffset finishedAt)
    {
        if (Status != AutomationExecutionStatus.Running)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_CannotSucceedUnlessRunning, "Execution can only succeed from Running state.");
        Status = AutomationExecutionStatus.Succeeded;
        FinishedAt = finishedAt;
        IncrementVersion();
        RaiseDomainEvent(new AutomationExecutionSucceededDomainEvent(AccountId, WorkspaceId, Id, RuleId, finishedAt));
    }

    public void Fail(AutomationFailureClass failureClass, string error, DateTimeOffset finishedAt)
    {
        if (Status != AutomationExecutionStatus.Running)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_CannotFailUnlessRunning, "Execution can only fail from Running state.");
        if (failureClass.IsRetryable())
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_FailureClassNotTerminal, "A transient failure is retried, not failed.");
        if (string.IsNullOrWhiteSpace(error))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_ErrorRequiredOnFail, "Error must not be empty when execution fails.");

        Status = AutomationExecutionStatus.Failed;
        Error = error;
        FailureClass = failureClass;
        FinishedAt = finishedAt;
        IncrementVersion();
        RaiseDomainEvent(new AutomationExecutionFailedDomainEvent(AccountId, WorkspaceId, Id, RuleId, error, finishedAt));
    }

    /// <summary>
    /// A running attempt whose step does not apply (for example the connection it needs is paused). The run ends as Skipped
    /// with the reason; a skip never counts as a failure.
    /// </summary>
    public void Skip(string reason, DateTimeOffset finishedAt)
    {
        if (Status != AutomationExecutionStatus.Running)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_CannotFailUnlessRunning, "Execution can only be skipped from Running state.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_ErrorRequiredOnFail, "A skip needs a reason.");

        Status = AutomationExecutionStatus.Skipped;
        Error = reason;
        FinishedAt = finishedAt;
        IncrementVersion();
        RaiseDomainEvent(new AutomationExecutionSkippedDomainEvent(AccountId, WorkspaceId, Id, RuleId, finishedAt));
    }

    /// <summary>
    /// Automation-owned retry semantic for a failed dispatch attempt: the
    /// execution records the attempt evidence and returns to Queued so a later
    /// Automation attempt can run against the same execution identity.
    /// AttemptCount grows with every recorded attempt.
    /// </summary>
    public void RecordRetryableDispatchFailure(AutomationFailureClass failureClass, string error, DateTimeOffset attemptedAt)
    {
        if (Status != AutomationExecutionStatus.Running)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_CannotStartUnlessQueued, "A retryable dispatch failure can only be recorded from a running attempt.");
        if (!failureClass.IsRetryable())
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_FailureClassNotRetryable, "Only a transient failure can be retried; a terminal failure must fail the execution.");
        if (string.IsNullOrWhiteSpace(error))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_ErrorRequiredOnFail, "Error must not be empty when a retryable dispatch failure is recorded.");

        Status = AutomationExecutionStatus.Queued;
        Error = error;
        FailureClass = failureClass;
        AttemptCount++;
        ApplyAuditUpdate(PrepareAuditUpdate(null, attemptedAt));
        IncrementVersion();
    }

    public void Cancel(Guid cancelledBy, DateTimeOffset cancelledAt)
    {
        if (Status != AutomationExecutionStatus.Queued && Status != AutomationExecutionStatus.Running)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_CannotCancelUnlessQueuedOrRunning, "Execution can only be cancelled from Queued or Running state.");

        Status = AutomationExecutionStatus.Cancelled;
        FinishedAt = cancelledAt;
        IncrementVersion();
        RaiseDomainEvent(new AutomationExecutionCancelledDomainEvent(AccountId, WorkspaceId, Id, RuleId, cancelledBy, cancelledAt));
    }

    /// <summary>
    /// UC-AUT-H04: a person cancels an execution that has not started. Only a Queued execution can be
    /// cancelled this way: a running or finished one is refused, so no action is ever cut short by a person.
    /// </summary>
    public void CancelBeforeStart(Guid cancelledBy, DateTimeOffset cancelledAt)
    {
        if (Status != AutomationExecutionStatus.Queued)
            throw new BusinessRuleException(AutomationRuleCodes.Automation_Execution_CannotCancelUnlessQueued, "Execution can only be cancelled while it is Queued.");

        Status = AutomationExecutionStatus.Cancelled;
        FinishedAt = cancelledAt;
        IncrementVersion();
        RaiseDomainEvent(new AutomationExecutionCancelledDomainEvent(AccountId, WorkspaceId, Id, RuleId, cancelledBy, cancelledAt));
    }
}
