import type {
  AutomationActionInput,
  AutomationConditionInput,
  WorkspaceAutomationTrigger,
} from "@notrelix/work-management-core";

export interface WorkspaceRuleTemplate {
  readonly id:
    | "assignedNotify"
    | "createdMove"
    | "createdAssign"
    | "movedStatus"
    | "movedEmail"
    | "overdueNotify";
  readonly trigger: WorkspaceAutomationTrigger;
  readonly conditions: readonly AutomationConditionInput[];
  /** Targets are left empty: the person picks them from this board before the rule can be saved. */
  readonly actions: readonly AutomationActionInput[];
}

/**
 * The built-in rules a new rule can start from (UC-AUT-A08). One only fills the form; what is saved is an ordinary
 * rule that keeps no link to it, so changing a template changes no rule.
 */
export const WORKSPACE_RULE_TEMPLATES: readonly WorkspaceRuleTemplate[] = [
  {
    id: "assignedNotify",
    trigger: "ItemAssigned",
    conditions: [],
    actions: [{ type: "NotifyMember", userId: "", message: "" }],
  },
  {
    id: "createdMove",
    trigger: "ItemCreated",
    conditions: [],
    actions: [{ type: "MoveItem", groupId: "" }],
  },
  {
    id: "createdAssign",
    trigger: "ItemCreated",
    conditions: [],
    actions: [{ type: "AssignPerson", userId: "" }],
  },
  {
    id: "movedStatus",
    trigger: "ItemMovedToGroup",
    conditions: [],
    actions: [{ type: "ChangeStatus", optionId: "" }],
  },
  {
    id: "movedEmail",
    trigger: "ItemMovedToGroup",
    conditions: [],
    actions: [{ type: "SendEmail", userId: "", subject: "", body: "" }],
  },
  {
    id: "overdueNotify",
    trigger: "ScheduleTrigger",
    conditions: [{ type: "elapsed", since: "due", days: "1" }],
    actions: [{ type: "NotifyMember", userId: "", message: "" }],
  },
];
