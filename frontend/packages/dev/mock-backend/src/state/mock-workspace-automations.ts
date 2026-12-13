/**
 * The automation rules of a workspace in the mock world, shaped like the
 * producer's `AutomationRuleDto` and `AutomationExecutionDto`: one trigger, one
 * action, no board. A rule starts off; the mock never runs one, so a rule made
 * here has an empty run history. The ERP board's own rules come with a fixed
 * run history (`mock-erp-automations.ts`).
 */

import { isoOfMs, wallClockMs } from "./clock";

export interface MockAutomationRule {
  id: string;
  workspaceId: string;
  boardId: string | null;
  name: string;
  triggerType: string;
  actionType: string;
  /** The producer's saved configuration, whose action carries its own JSON text. */
  configuration: string;
  isEnabled: boolean;
  createdAt: string;
  updatedAt: string | null;
  executorUserId: string | null;
  disabledReason: string | null;
  /** The trigger's own JSON text (the group filter). */
  triggerConfiguration: string | null;
  /** The rule's version: an edit raises it. */
  version: number;
  /** The actions in the order they run, each with its own JSON text. */
  actions: { type: string; configuration: string | null }[];
  /** The conditions' JSON text, `{"all":[…]}`. */
  conditions: string | null;
  /** A deleted rule is gone from the lists. */
  removed: boolean;
}

/** How long a deleted rule can be restored. */
export const RESTORE_WINDOW_MS = 90 * 24 * 60 * 60 * 1000;

/** One run of a rule, shaped like the producer's `AutomationExecutionDto`. */
export interface MockAutomationExecution {
  id: string;
  workspaceId: string;
  ruleId: string;
  status: "Queued" | "Running" | "Succeeded" | "Failed" | "Cancelled";
  attemptCount: number;
  payload: string | null;
  error: string | null;
  /** The stable class of a failure or retry ("target_gone", "transient", ...); null otherwise. */
  failureClass?: string | null;
  createdAt: string;
  ruleVersion: number | null;
  /** The failed run this one reran and the action it started from; null for a run a fact started. */
  rerunOfExecutionId?: string | null;
  rerunStepIndex?: number | null;
  steps: {
    index: number;
    type: string;
    status: "Succeeded" | "Failed" | "NotRun";
    error: string | null;
  }[];
}

export interface MockAutomationDefinition {
  name: string;
  triggerEvent: string;
  triggerConfiguration: string | null;
  actions: { type: string; configuration: string | null }[];
  conditions: string | null;
}

function savedConfiguration(
  input: MockAutomationDefinition,
  boardScoped: boolean,
): string {
  const [first] = input.actions;
  return JSON.stringify({
    Trigger: {
      Type: input.triggerEvent,
      Configuration: boardScoped
        ? input.triggerConfiguration
        : (first?.configuration ?? null),
      SchemaVersion: 1,
    },
    Action: {
      Type: first?.type ?? "",
      Configuration: first?.configuration ?? null,
      SchemaVersion: 1,
    },
    MoreActions: input.actions.slice(1).map((action) => ({
      Type: action.type,
      Configuration: action.configuration,
      SchemaVersion: 1,
    })),
    Condition: input.conditions
      ? { RawJson: input.conditions, SchemaVersion: 1 }
      : null,
    SchemaVersion: 1,
  });
}

export class MockWorkspaceAutomations {
  private rulesByWorkspace = new Map<string, MockAutomationRule[]>();
  private executionsByRule = new Map<string, MockAutomationExecution[]>();
  private sequence = 0;
  /** The pause-all switch per workspace: absent until the workspace was first paused (its version is then 0). */
  private switches = new Map<
    string,
    { paused: boolean; version: number; pausedAt: string | null }
  >();

  /** The pause-all switch of a workspace, as the producer reads it. */
  switchOf(workspaceId: string): {
    paused: boolean;
    version: number;
    pausedAt: string | null;
  } {
    return (
      this.switches.get(workspaceId) ?? {
        paused: false,
        version: 0,
        pausedAt: null,
      }
    );
  }

  /** Pauses or resumes; the same state with the current version changes nothing. */
  setPaused(workspaceId: string, paused: boolean): void {
    const current = this.switchOf(workspaceId);
    if (current.paused === paused) return;
    this.switches.set(workspaceId, {
      paused,
      version: current.version + 1,
      pausedAt: paused ? isoOfMs(wallClockMs()) : null,
    });
  }

  /** Adds rules and runs that exist from the start (the ERP board's). */
  seed(
    rules: MockAutomationRule[],
    executions: MockAutomationExecution[],
  ): void {
    for (const rule of rules) {
      this.rulesByWorkspace.set(rule.workspaceId, [
        ...(this.rulesByWorkspace.get(rule.workspaceId) ?? []),
        rule,
      ]);
    }
    for (const execution of executions) {
      this.executionsByRule.set(execution.ruleId, [
        ...(this.executionsByRule.get(execution.ruleId) ?? []),
        execution,
      ]);
    }
  }

  /** One run of a rule, or undefined when the rule has no run with that id. */
  execution(
    ruleId: string,
    executionId: string,
  ): MockAutomationExecution | undefined {
    return (this.executionsByRule.get(ruleId) ?? []).find(
      (run) => run.id === executionId,
    );
  }

  /** Ends a Queued run as Cancelled: no step ran, so none is recorded. */
  cancel(execution: MockAutomationExecution): void {
    execution.status = "Cancelled";
  }

  /**
   * Why a rerun is refused, as the producer's stable code, or null when it may go: the run must have failed at that
   * step and not be a rerun itself, the rule must be on, only one rerun runs at a time and a step gets three.
   */
  rerunRefusal(
    rule: MockAutomationRule,
    execution: MockAutomationExecution,
    stepIndex: number,
  ): string | null {
    const failed = execution.steps.find((step) => step.status === "Failed");
    if (
      execution.status !== "Failed" ||
      execution.rerunOfExecutionId ||
      failed?.index !== stepIndex
    )
      return "Automation_Rerun_NotRerunnable";
    const reruns = (this.executionsByRule.get(rule.id) ?? []).filter(
      (run) => run.rerunOfExecutionId === execution.id,
    );
    if (reruns.some((run) => run.status === "Succeeded"))
      return "Automation_Rerun_NotRerunnable";
    if (!rule.isEnabled) return "Automation_Rerun_RuleNotActive";
    if (
      reruns.some((run) => run.status === "Queued" || run.status === "Running")
    )
      return "Automation_Rerun_InProgress";
    return reruns.length >= 3 ? "Automation_Rerun_LimitReached" : null;
  }

  /** A new Queued run linked to the failed one; the original is never changed. */
  rerun(
    execution: MockAutomationExecution,
    stepIndex: number,
  ): MockAutomationExecution {
    this.sequence += 1;
    const run: MockAutomationExecution = {
      id: `run-${String(this.sequence).padStart(5, "0")}`,
      workspaceId: execution.workspaceId,
      ruleId: execution.ruleId,
      status: "Queued",
      attemptCount: 0,
      payload: null,
      error: null,
      createdAt: isoOfMs(wallClockMs()),
      ruleVersion: execution.ruleVersion,
      rerunOfExecutionId: execution.id,
      rerunStepIndex: stepIndex,
      steps: execution.steps.filter((step) => step.index < stepIndex),
    };
    this.executionsByRule.set(execution.ruleId, [
      ...(this.executionsByRule.get(execution.ruleId) ?? []),
      run,
    ]);
    return run;
  }

  /** The active manual rules of a board (UC-AUT-B06). */
  manualRules(workspaceId: string, boardId: string): MockAutomationRule[] {
    return this.list(workspaceId, boardId).filter(
      (rule) => rule.isEnabled && rule.triggerType === "Manual",
    );
  }

  /** One press on Run: a new Queued run of the rule's current version; the mock never runs it further. */
  runManual(rule: MockAutomationRule): MockAutomationExecution {
    this.sequence += 1;
    const run: MockAutomationExecution = {
      id: `run-${String(this.sequence).padStart(5, "0")}`,
      workspaceId: rule.workspaceId,
      ruleId: rule.id,
      status: "Queued",
      attemptCount: 0,
      payload: null,
      error: null,
      createdAt: isoOfMs(wallClockMs()),
      ruleVersion: rule.version,
      steps: [],
    };
    this.executionsByRule.set(rule.id, [
      ...(this.executionsByRule.get(rule.id) ?? []),
      run,
    ]);
    return run;
  }

  /** The runs of a rule, the latest first. */
  executions(ruleId: string): MockAutomationExecution[] {
    return [...(this.executionsByRule.get(ruleId) ?? [])].sort((a, b) =>
      b.createdAt.localeCompare(a.createdAt),
    );
  }

  list(workspaceId: string, boardId?: string | null): MockAutomationRule[] {
    return [...(this.rulesByWorkspace.get(workspaceId) ?? [])]
      .filter((rule) => !rule.removed && (!boardId || rule.boardId === boardId))
      .sort((a, b) => a.name.localeCompare(b.name));
  }

  /** The rules of a board deleted inside the restore window, the latest deletion first. */
  listDeleted(
    workspaceId: string,
    boardId?: string | null,
  ): MockAutomationRule[] {
    const since = wallClockMs() - RESTORE_WINDOW_MS;
    return [...(this.rulesByWorkspace.get(workspaceId) ?? [])]
      .filter(
        (rule) =>
          rule.removed &&
          (!boardId || rule.boardId === boardId) &&
          Date.parse(rule.updatedAt ?? rule.createdAt) >= since,
      )
      .sort((a, b) => (b.updatedAt ?? "").localeCompare(a.updatedAt ?? ""));
  }

  /** A deleted rule comes back off, never on. */
  restore(rule: MockAutomationRule): void {
    rule.removed = false;
    rule.isEnabled = false;
    rule.updatedAt = isoOfMs(wallClockMs());
  }

  find(ruleId: string): MockAutomationRule | undefined {
    for (const rules of this.rulesByWorkspace.values()) {
      const rule = rules.find((candidate) => candidate.id === ruleId);
      if (rule) return rule;
    }
    return undefined;
  }

  create(
    workspaceId: string,
    input: MockAutomationDefinition & { boardId?: string | null },
    userId: string,
  ): MockAutomationRule {
    this.sequence += 1;
    const [first] = input.actions;
    const rule: MockAutomationRule = {
      id: `auto-${String(this.sequence).padStart(5, "0")}`,
      workspaceId,
      boardId: input.boardId ?? null,
      name: input.name.trim(),
      triggerType: input.triggerEvent,
      actionType: first?.type ?? "",
      configuration: savedConfiguration(input, Boolean(input.boardId)),
      isEnabled: false,
      createdAt: isoOfMs(wallClockMs()),
      updatedAt: null,
      executorUserId: userId,
      disabledReason: null,
      triggerConfiguration: input.triggerConfiguration,
      version: 1,
      actions: input.actions,
      conditions: input.conditions,
      removed: false,
    };
    this.rulesByWorkspace.set(workspaceId, [
      ...(this.rulesByWorkspace.get(workspaceId) ?? []),
      rule,
    ]);
    return rule;
  }

  /** An edit is a new version; the editor becomes the executor. */
  update(
    rule: MockAutomationRule,
    input: MockAutomationDefinition,
    userId: string,
  ): void {
    const [first] = input.actions;
    rule.name = input.name.trim();
    rule.triggerType = input.triggerEvent;
    rule.actionType = first?.type ?? "";
    rule.configuration = savedConfiguration(input, Boolean(rule.boardId));
    rule.triggerConfiguration = input.triggerConfiguration;
    rule.actions = input.actions;
    rule.conditions = input.conditions;
    rule.executorUserId = userId;
    rule.version += 1;
    rule.updatedAt = isoOfMs(wallClockMs());
  }

  remove(rule: MockAutomationRule): void {
    rule.removed = true;
    rule.isEnabled = false;
    rule.updatedAt = isoOfMs(wallClockMs());
  }

  setEnabled(rule: MockAutomationRule, enabled: boolean): void {
    rule.isEnabled = enabled;
    rule.disabledReason = null;
    rule.updatedAt = isoOfMs(wallClockMs());
  }

  reset(): void {
    this.rulesByWorkspace.clear();
    this.executionsByRule.clear();
    this.switches.clear();
    this.sequence = 0;
  }
}
