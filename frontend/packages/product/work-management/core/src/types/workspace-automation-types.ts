/**
 * The automation rules of a board, as the backend defines them: one trigger,
 * optional conditions that must all hold, and up to five actions that run in
 * order on the item that triggered the rule. No branching, no loops.
 */

/** The triggers the runtime evaluates and a rule may be created with. */
export type WorkspaceAutomationTrigger =
  "ItemCreated" | "ItemAssigned" | "ItemMovedToGroup";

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

/** An "equals" test on the item that triggered the rule. */
export type AutomationConditionInput =
  | { readonly type: "group"; readonly groupId: string }
  | { readonly type: "status"; readonly optionId: string }
  | {
      readonly type: "field";
      readonly fieldId: string;
      readonly value: string;
      readonly valueType: "text" | "number";
    };

export interface WorkspaceAutomationRuleDto {
  readonly id: string;
  readonly name: string;
  /** The backend's trigger type ("ItemCreated", "ItemAssigned", ...). */
  readonly trigger: string;
  /** The actions in the order they run (those the editor knows). */
  readonly actions: readonly AutomationActionInput[];
  /** The conditions; all must hold. */
  readonly conditions: readonly AutomationConditionInput[];
  /** The board the rule belongs to; null for a rule made before rules were board-scoped. */
  readonly boardId: string | null;
  /** The trigger's group filter ("an item is moved to this group"). */
  readonly triggerGroupId: string | null;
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
   * "automation.conditions-unevaluable", "automation.chain-stopped" or "automation.rate-limited"; null for a
   * condition not met or any run that was not skipped.
   */
  readonly skipReason?: string | null;
  readonly steps: readonly WorkspaceAutomationRunStepDto[];
  readonly createdAt: string;
}

export interface WorkspaceAutomationDefinition {
  readonly name: string;
  readonly trigger: WorkspaceAutomationTrigger;
  /** For "an item is moved to a group": the group it moves into. */
  readonly triggerGroupId?: string;
  readonly conditions: readonly AutomationConditionInput[];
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
        | "runner-refused";
      /** Present on a refused enable: every archived or deleted target the rule names. */
      brokenReferences?: readonly { kind: string; id: string; field: string }[];
      /** Present on an `invalid` write the server tied to one part of the form, so the form can say it there. */
      invalidArea?: WorkspaceRuleInvalidArea;
    };

/** The part of the rule form a server rejection belongs to; `secret` is a password, token or key written into the actions. */
export type WorkspaceRuleInvalidArea =
  "name" | "trigger" | "conditions" | "actions" | "secret";
