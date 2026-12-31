/**
 * The automation rules of a board, as the backend defines them: one trigger,
 * optional conditions (all or any of them, with one level of groups), and up to five actions that run in
 * order on the item that triggered the rule. No branching, no loops.
 */

/** The triggers the runtime evaluates and a rule may be created with. */
export type WorkspaceAutomationTrigger =
  | "ItemCreated"
  | "ItemAssigned"
  | "ItemMovedToGroup"
  | "ScheduleTrigger"
  | "Manual";

/**
 * A schedule the runtime runs: a daily or weekly local time in one IANA zone. `days` are ISO weekdays (1 = Monday ..
 * 7 = Sunday), empty for a daily schedule. `missed` is what a missed occurrence does: run once to catch up, or skip.
 * Cron, interval and one-time schedules are refused by the server and never offered.
 */
export interface AutomationScheduleInput {
  readonly repeat: "daily" | "weekly";
  /** Local time as HH:mm. */
  readonly time: string;
  readonly timeZone: string;
  readonly days: readonly number[];
  readonly missed: "catch-up" | "skip";
}

/** The most actions one rule runs. */
export const MAX_AUTOMATION_ACTIONS = 5;

/**
 * How a Set-field value is stored, which the field's type decides: text is a JSON string (so "007" stays "007"),
 * a number a JSON number, a checkbox a boolean and a date a round-trip date text. Work Management refuses any other kind.
 */
export type AutomationFieldValueType = "text" | "number" | "date" | "checkbox";

/** An action of a rule; the ones the runtime can execute. */
export type AutomationActionInput =
  | { readonly type: "MoveItem"; readonly groupId: string }
  | { readonly type: "ChangeStatus"; readonly optionId: string }
  | { readonly type: "AssignPerson"; readonly userId: string }
  | {
      readonly type: "UpdateField";
      readonly fieldId: string;
      /** Text as typed; a date as yyyy-mm-dd; a checkbox as "true" or "false". */
      readonly value: string;
      readonly valueType: AutomationFieldValueType;
    }
  | {
      readonly type: "NotifyMember";
      readonly userId: string;
      readonly message: string;
    }
  | {
      readonly type: "SendEmail";
      readonly userId: string;
      readonly subject: string;
      readonly body: string;
    };

export type AutomationActionType = AutomationActionInput["type"];

/** How the conditions of a rule or of one group combine. */
export type AutomationConditionMatch = "all" | "any";

/** One test on the item that triggered the rule, the person who caused the trigger, or the time. */
export type AutomationConditionTest =
  | { readonly type: "group"; readonly groupId: string }
  | { readonly type: "status"; readonly optionId: string }
  | {
      readonly type: "field";
      readonly fieldId: string;
      readonly value: string;
      readonly valueType: "text" | "number";
    }
  | { readonly type: "actor"; readonly userId: string }
  | { readonly type: "team"; readonly teamId: string }
  | {
      readonly type: "elapsed";
      readonly since: "created" | "due";
      /** Whole days, as typed. */
      readonly days: string;
    };

/** A test, or one group of tests (groups do not nest further). */
export type AutomationConditionInput =
  | AutomationConditionTest
  | {
      readonly type: "set";
      readonly match: AutomationConditionMatch;
      readonly conditions: readonly AutomationConditionTest[];
    };

export interface WorkspaceAutomationRuleDto {
  readonly id: string;
  readonly name: string;
  /** The backend's trigger type ("ItemCreated", "ItemAssigned", ...). */
  readonly trigger: string;
  /** The actions in the order they run (those the editor knows). */
  readonly actions: readonly AutomationActionInput[];
  readonly conditions: readonly AutomationConditionInput[];
  /** How the conditions combine; absent = all must hold. */
  readonly conditionsMatch?: AutomationConditionMatch;
  /** The board the rule belongs to; null for a rule made before rules were board-scoped. */
  readonly boardId: string | null;
  /** The trigger's group filter ("an item is moved to this group"). */
  readonly triggerGroupId: string | null;
  /** The schedule of a `ScheduleTrigger` rule; null for any other trigger. */
  readonly schedule?: AutomationScheduleInput | null;
  readonly enabled: boolean;
  /** Why the platform turned the rule off, when it did. */
  readonly disabledReason: string | null;
  /** The rule's version: an edit creates a new one. */
  readonly version: number;
  readonly createdAt: string;
  /** When the rule last changed; for a deleted rule, when it was deleted. */
  readonly changedAt: string | null;
  /** The person the rule runs as (the one who saved it last); null when the rule has none. */
  readonly executorUserId?: string | null;
  /**
   * The stable rule code of why a stored rule cannot run or be turned on (an unknown trigger or action type, a
   * configuration that no longer validates); null for a valid rule.
   */
  readonly invalidCode?: string | null;
}

/** One finding of the check a person runs before turning a rule on. */
export interface WorkspaceAutomationCheckItem {
  /** "invalid-configuration", "no-runner", "runner-lost-access" or "broken-reference". */
  readonly code: string;
  /** `blocking`: the turn-on would be refused; `warning`: it would go through. */
  readonly severity: "blocking" | "warning";
  /** A broken reference names the kind ("group", "option", "field", "member"), the id and where it sits. */
  readonly kind: string | null;
  readonly id: string | null;
  readonly field: string | null;
}

export type WorkspaceAutomationCheckResult =
  | {
      readonly ok: true;
      readonly items: readonly WorkspaceAutomationCheckItem[];
    }
  | {
      readonly ok: false;
      readonly reason: "forbidden" | "not-found" | "failed";
    };

/** One step of a test run: whether the action would run for the sample item. */
export interface WorkspaceAutomationTestStep {
  readonly index: number;
  readonly type: string;
  readonly outcome: "would-run" | "not-run";
}

/**
 * UC-AUT-G06: what a rule would do for a sample item, with nothing run and nothing written. `blocked` lists the same
 * findings as the check before turning a rule on; `conditions-unevaluable` is an item the runner cannot read.
 */
export type WorkspaceAutomationTestResult =
  | {
      readonly ok: true;
      readonly outcome:
        | "would-run"
        | "conditions-not-met"
        | "conditions-unevaluable"
        | "blocked";
      readonly problems: readonly WorkspaceAutomationCheckItem[];
      readonly steps: readonly WorkspaceAutomationTestStep[];
    }
  | {
      readonly ok: false;
      readonly reason: "forbidden" | "not-found" | "item-required" | "failed";
    };

export type WorkspaceAutomationRunStatus =
  "queued" | "running" | "succeeded" | "failed" | "cancelled" | "skipped";

/** What one action of a run did. */
export interface WorkspaceAutomationRunStepDto {
  readonly index: number;
  readonly type: string;
  /** `not-run`: the run ended before this action, so it never started. */
  readonly status: "succeeded" | "failed" | "not-run";
  readonly error: string | null;
}

export interface WorkspaceAutomationRunDto {
  readonly id: string;
  readonly status: WorkspaceAutomationRunStatus;
  readonly attempts: number;
  readonly error: string | null;
  /**
   * The stable class of a failure or of a retry in progress ("target_gone",
   * "permission_revoked", "invalid_configuration", "rule_inactive",
   * "target_rejected", "outcome_unknown", "transient"); null otherwise.
   */
  readonly failureClass: string | null;
  /** The rule version the run started on. */
  readonly ruleVersion: number | null;
  /**
   * Why a Skipped run did not run, when it was not its conditions: "account.suspended",
   * "automation.conditions-unevaluable", "automation.chain-stopped", "automation.rate-limited" or "automation.workspace-paused"; null for a
   * condition not met or any run that was not skipped.
   */
  readonly skipReason?: string | null;
  readonly steps: readonly WorkspaceAutomationRunStepDto[];
  readonly createdAt: string;
  /** The failed run this one reran, and the action (zero-based) it started from; null for a run a fact started. */
  readonly rerunOfId?: string | null;
  readonly rerunStep?: number | null;
}

export interface WorkspaceAutomationDefinition {
  readonly name: string;
  readonly trigger: WorkspaceAutomationTrigger;
  /** For "an item is moved to a group": the group it moves into. */
  readonly triggerGroupId?: string;
  /** For `ScheduleTrigger`: when it runs. */
  readonly schedule?: AutomationScheduleInput;
  readonly conditions: readonly AutomationConditionInput[];
  readonly conditionsMatch?: AutomationConditionMatch;
  readonly actions: readonly AutomationActionInput[];
}

export interface CreateWorkspaceAutomationInput extends WorkspaceAutomationDefinition {
  readonly boardId: string;
}

export type WorkspaceAutomationWriteResult =
  | { ok: true }
  | {
      ok: false;
      reason:
        | "limit"
        | "too-many"
        | "conflict"
        | "restore-gone"
        | "invalid"
        | "forbidden"
        | "failed"
        | "broken-reference"
        | "cancel-forbidden"
        | "not-found"
        | "not-queued"
        | "runner-refused"
        | "rerun-not-rerunnable"
        | "rerun-rule-off"
        | "rerun-rule-invalid"
        | "rerun-limit"
        | "rerun-in-progress";
      /** Present on a refused enable: every archived or deleted target the rule names. */
      brokenReferences?: readonly { kind: string; id: string; field: string }[];
      /** Present on an `invalid` write the server tied to one part of the form, so the form can say it there. */
      invalidArea?: WorkspaceRuleInvalidArea;
    };

/** The part of the rule form a server rejection belongs to; `secret` is a password, token or key written into the actions; the `-unavailable` areas are a trigger or action the product cannot run yet; `slack-message` is a channel or text the server did not accept and the other `slack-` areas are the four ways the chosen connection cannot post. */
export type WorkspaceRuleInvalidArea =
  | "name"
  | "trigger"
  | "trigger-unavailable"
  | "conditions"
  | "actions"
  | "action-unavailable"
  | "secret"
  | "slack-message"
  | "slack-not-found"
  | "slack-not-active"
  | "slack-expired"
  | "slack-not-granted";

/** The triggers a rule that belongs to no board can use: each fires on a fact from any board of the workspace. */
export type WorkspaceWideTrigger =
  "ItemCreated" | "ItemAssigned" | "ProviderEvent";

/** A linked GitHub repository and the event types its webhook delivers. */
export interface ProviderEventSource {
  readonly repositoryId: string;
  readonly repository: string;
  readonly events: readonly string[];
}

/** One rule on the workspace Automation page, which lists the rules of every board and the rules that have none. */
export interface WorkspaceWideRuleDto {
  readonly id: string;
  readonly name: string;
  readonly trigger: string;
  /** The type of each action, in the order they run. */
  readonly actionTypes: readonly string[];
  /** The n8n webhook path of a Webhook action, when the rule has one. */
  readonly webhookPath: string | null;
  /** The channel a Slack message action posts to, when the rule has one (never a token). */
  readonly slackChannel: string | null;
  /** The board the rule belongs to; null for a rule of the whole workspace. */
  readonly boardId: string | null;
  readonly enabled: boolean;
  readonly disabledReason: string | null;
  readonly version: number;
  readonly invalidCode: string | null;
}

export interface CreateWorkspaceWebhookRuleInput {
  readonly name: string;
  readonly trigger: WorkspaceWideTrigger;
  readonly webhookPath: string;
  /** For `ProviderEvent`: which repository and event. */
  readonly providerEvent?: {
    readonly repositoryId: string;
    readonly event: string;
  };
}

/** The most characters of a Slack message (the server refuses more). */
export const SLACK_MESSAGE_MAX_LENGTH = 3000;

/** A rule of the whole workspace that posts one Slack message through a connection of the workspace. */
export interface CreateWorkspaceSlackRuleInput {
  readonly name: string;
  readonly trigger: WorkspaceWideTrigger;
  readonly providerEvent?: {
    readonly repositoryId: string;
    readonly event: string;
  };
  readonly connectionId: string;
  /** A channel ID or name, a leading # allowed. */
  readonly channel: string;
  readonly text: string;
}

/** The pause-all switch of a workspace: while paused no rule starts a run. `version` is 0 until the first pause. */
export interface WorkspaceAutomationSwitchDto {
  readonly paused: boolean;
  readonly version: number;
  readonly pausedAt: string | null;
}

/** A Slack connection the editor may pick: its name only, never a token. */
export interface WorkspaceSlackConnectionDto {
  readonly id: string;
  readonly name: string;
}

/** A manual rule a person can run on an item of its board: its name only, never its actions or runner. */
export interface ManualAutomationRule {
  readonly id: string;
  readonly name: string;
}

/** What pressing Run kept: the run's status, and for a skipped run the stable code of why. */
export interface ManualAutomationRun {
  readonly executionId: string;
  readonly status: WorkspaceAutomationRunStatus;
  readonly reason: string | null;
}

/** The answer of a press on Run, by the server's refusal when there is one. */
export type ManualAutomationRunResult =
  | { readonly ok: true; readonly run: ManualAutomationRun }
  | {
      readonly ok: false;
      readonly reason:
        | "forbidden"
        | "not-found"
        | "rule-off"
        | "not-manual"
        | "not-started"
        | "failed";
    };
