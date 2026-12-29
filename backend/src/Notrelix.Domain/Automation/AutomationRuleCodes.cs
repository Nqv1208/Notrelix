namespace Notrelix.Domain.Automation;

/// <summary>
/// Rule codes for the Automation bounded context.
/// </summary>
public static class AutomationRuleCodes
{
    // ── Rule ──────────────────────────────────────────────────────────────
    public const string Automation_Rule_NameCannotBeEmpty = "Automation_Rule_NameCannotBeEmpty";
    public const string Automation_Rule_MustHaveConfiguration = "Automation_Rule_MustHaveConfiguration";
    public const string Automation_Rule_MustHaveTrigger = "Automation_Rule_MustHaveTrigger";
    public const string Automation_Rule_MustHaveAction = "Automation_Rule_MustHaveAction";
    public const string Automation_Rule_MustHaveExecutor = "Automation_Rule_MustHaveExecutor";
    public const string Automation_Rule_BrokenReference = "Automation_Rule_BrokenReference";
    public const string Automation_Rule_TooManyRules = "Automation_Rule_TooManyRules";

    // ── Execution ─────────────────────────────────────────────────────────
    public const string Automation_Execution_CannotStartUnlessQueued = "Automation_Execution_CannotStartUnlessQueued";
    public const string Automation_Execution_CannotSucceedUnlessRunning = "Automation_Execution_CannotSucceedUnlessRunning";
    public const string Automation_Execution_CannotFailUnlessRunning = "Automation_Execution_CannotFailUnlessRunning";
    public const string Automation_Execution_ErrorRequiredOnFail = "Automation_Execution_ErrorRequiredOnFail";
    public const string Automation_Execution_CannotCancelUnlessQueuedOrRunning = "Automation_Execution_CannotCancelUnlessQueuedOrRunning";
    public const string Automation_Execution_CannotCancelUnlessQueued = "Automation_Execution_CannotCancelUnlessQueued";
    public const string Automation_Execution_FailureClassNotTerminal = "Automation_Execution_FailureClassNotTerminal";
    public const string Automation_Execution_FailureClassNotRetryable = "Automation_Execution_FailureClassNotRetryable";

    // ── Rerun (UC-AUT-I03) ────────────────────────────────────────────────
    public const string Automation_Rerun_NotRerunnable = "Automation_Rerun_NotRerunnable";
    public const string Automation_Rerun_RuleNotActive = "Automation_Rerun_RuleNotActive";
    public const string Automation_Rerun_RuleInvalid = "Automation_Rerun_RuleInvalid";
    public const string Automation_Rerun_LimitReached = "Automation_Rerun_LimitReached";
    public const string Automation_Rerun_InProgress = "Automation_Rerun_InProgress";

    // ── Test run (UC-AUT-G06) ─────────────────────────────────────────────
    public const string Automation_Test_ItemRequired = "Automation_Test_ItemRequired";

    // ── Manual run (UC-AUT-B06) ───────────────────────────────────────────
    public const string Automation_Manual_NotManual = "Automation_Manual_NotManual";
    public const string Automation_Manual_RuleNotActive = "Automation_Manual_RuleNotActive";
    public const string Automation_Manual_NotStarted = "Automation_Manual_NotStarted";

    // ── Agent ─────────────────────────────────────────────────────────────
    public const string Automation_Agent_InvalidStatusTransition = "Automation_Agent_InvalidStatusTransition";
    public const string Automation_Agent_InvalidInstructionJson = "Automation_Agent_InvalidInstructionJson";
    public const string Automation_Agent_InvalidModelPolicyJson = "Automation_Agent_InvalidModelPolicyJson";
    public const string Automation_Agent_InvalidToolPermissionsJson = "Automation_Agent_InvalidToolPermissionsJson";

    // ── ScheduledJob ──────────────────────────────────────────────────────
    public const string Automation_ScheduledJob_CannotCompleteFromStatus = "Automation_ScheduledJob_CannotCompleteFromStatus";
    public const string Automation_ScheduledJob_CannotFailFromStatus = "Automation_ScheduledJob_CannotFailFromStatus";

    // ── Configuration (AUT-029) ───────────────────────────────────────────
    public const string Automation_Configuration_SecretFieldNotAllowed = "Automation_Configuration_SecretFieldNotAllowed";

    // ── ActionValidator ───────────────────────────────────────────────────
    public const string Automation_Action_InvalidConfigJson = "Automation_Action_InvalidConfigJson";
    public const string Automation_Action_ConfigCannotBeNullJson = "Automation_Action_ConfigCannotBeNullJson";
    public const string Automation_Action_InvalidType = "Automation_Action_InvalidType";
    public const string Automation_Action_NotRunnable = "Automation_Action_NotRunnable";
    // A Slack action's connection refused at save: the form tells each apart.
    public const string Automation_Action_SlackConnectionNotFound = "Automation_Action_SlackConnectionNotFound";
    public const string Automation_Action_SlackConnectionNotActive = "Automation_Action_SlackConnectionNotActive";
    public const string Automation_Action_SlackConnectionExpired = "Automation_Action_SlackConnectionExpired";
    public const string Automation_Action_SlackConnectionNotGranted = "Automation_Action_SlackConnectionNotGranted";
    public const string Automation_ActionValidator_UnknownActionType = "Automation_ActionValidator_UnknownActionType";
    public const string Automation_ActionValidator_InvalidWebhookJson = "Automation_ActionValidator_InvalidWebhookJson";
    public const string Automation_ActionValidator_InvalidSendEmailJson = "Automation_ActionValidator_InvalidSendEmailJson";
    public const string Automation_ActionValidator_InvalidSlackMessageJson = "Automation_ActionValidator_InvalidSlackMessageJson";
    public const string Automation_ActionValidator_InvalidUpdateFieldJson = "Automation_ActionValidator_InvalidUpdateFieldJson";
    public const string Automation_ActionValidator_InvalidCreateItemJson = "Automation_ActionValidator_InvalidCreateItemJson";
    public const string Automation_ActionValidator_InvalidMoveItemJson = "Automation_ActionValidator_InvalidMoveItemJson";
    public const string Automation_ActionValidator_InvalidNotifyMemberJson = "Automation_ActionValidator_InvalidNotifyMemberJson";

    // ── TriggerValidator ──────────────────────────────────────────────────
    public const string Automation_Trigger_InvalidConfigJson = "Automation_Trigger_InvalidConfigJson";
    public const string Automation_Trigger_ConfigCannotBeNullJson = "Automation_Trigger_ConfigCannotBeNullJson";
    public const string Automation_Trigger_InvalidType = "Automation_Trigger_InvalidType";
    public const string Automation_Trigger_NotRunnable = "Automation_Trigger_NotRunnable";
    public const string Automation_Condition_ConfigMustBeValidJson = "Automation_Condition_ConfigMustBeValidJson";
    public const string Automation_Condition_InvalidConfigJson = "Automation_Condition_InvalidConfigJson";
    public const string Automation_TriggerValidator_UnknownTriggerType = "Automation_TriggerValidator_UnknownTriggerType";
    public const string Automation_TriggerValidator_InvalidFieldChangedJson = "Automation_TriggerValidator_InvalidFieldChangedJson";
    public const string Automation_TriggerValidator_InvalidItemMovedToGroupJson = "Automation_TriggerValidator_InvalidItemMovedToGroupJson";
    public const string Automation_TriggerValidator_InvalidScheduleTriggerJson = "Automation_TriggerValidator_InvalidScheduleTriggerJson";

    // ── Step ──────────────────────────────────────────────────────────────
    public const string Automation_Step_CannotStartUnlessQueued = "Automation_Step_CannotStartUnlessQueued";
    public const string Automation_Step_CannotSucceedUnlessRunning = "Automation_Step_CannotSucceedUnlessRunning";
    public const string Automation_Step_CannotFailUnlessRunning = "Automation_Step_CannotFailUnlessRunning";

    // ── AgentRun ──────────────────────────────────────────────────────────
    public const string Automation_AgentRun_CannotStartUnlessQueued = "Automation_AgentRun_CannotStartUnlessQueued";
    public const string Automation_AgentRun_CannotSucceedUnlessRunning = "Automation_AgentRun_CannotSucceedUnlessRunning";
    public const string Automation_AgentRun_CannotFailUnlessRunning = "Automation_AgentRun_CannotFailUnlessRunning";
    public const string Automation_AgentRun_CannotCancelUnlessQueuedOrRunning = "Automation_AgentRun_CannotCancelUnlessQueuedOrRunning";

    // ── Template ──────────────────────────────────────────────────────────
    public const string Automation_Template_AlreadyArchived = "Automation_Template_AlreadyArchived";
}
