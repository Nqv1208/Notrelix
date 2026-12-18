import type {
  WorkspaceAutomationRuleDto,
  WorkspaceAutomationRunDto,
} from "@notrelix/work-management-core";
import { automationCopy as t } from "./copy";

export type AutomationRunFilter = "all" | "failed" | "skipped";
export type ResultTone = "success" | "danger" | "neutral" | "info";
export interface RunResult {
  readonly label: string;
  readonly tone: ResultTone;
}

export function fill(
  template: string,
  values: Readonly<Record<string, string>>,
): string {
  return template.replace(
    /\{\{(\w+)\}\}/g,
    (_, key: string) => values[key] ?? "",
  );
}

/** The rules a Manager sees in two sections: those that run and those that are paused. */
export function splitRules(rules: readonly WorkspaceAutomationRuleDto[]): {
  readonly running: readonly WorkspaceAutomationRuleDto[];
  readonly paused: readonly WorkspaceAutomationRuleDto[];
} {
  return {
    running: rules.filter((rule) => rule.enabled),
    paused: rules.filter((rule) => !rule.enabled),
  };
}

/** The result of a run; a failed run that did some of its actions reads as a partial failure. */
export function runResult(run: WorkspaceAutomationRunDto): RunResult {
  switch (run.status) {
    case "succeeded":
      return { label: t.result.succeeded, tone: "success" };
    case "failed":
      return run.steps.some((step) => step.status === "succeeded")
        ? { label: t.result.partial, tone: "danger" }
        : { label: t.result.failed, tone: "danger" };
    case "skipped":
      return { label: t.result.skipped, tone: "neutral" };
    case "cancelled":
      return { label: t.result.cancelled, tone: "neutral" };
    default:
      return { label: t.result.running, tone: "info" };
  }
}

export function filterRuns(
  runs: readonly WorkspaceAutomationRunDto[],
  filter: AutomationRunFilter,
): readonly WorkspaceAutomationRunDto[] {
  if (filter === "failed") return runs.filter((run) => run.status === "failed");
  if (filter === "skipped")
    return runs.filter((run) => run.status === "skipped");
  return runs;
}

/** Newest first, as the log reads. */
export function newestFirst(
  runs: readonly WorkspaceAutomationRunDto[],
): readonly WorkspaceAutomationRunDto[] {
  return [...runs].sort((a, b) => b.createdAt.localeCompare(a.createdAt));
}

/** "Khi một việc được tạo" and the actions in the order they run. */
export function ruleSentence(rule: WorkspaceAutomationRuleDto): {
  readonly when: string;
  readonly then: readonly string[];
} {
  return {
    when: t.triggers[rule.trigger] ?? t.triggerOther,
    then: rule.actions.map((action) => t.actions[action.type] ?? t.actionOther),
  };
}

/** Why a run did not succeed, in words; never the raw error the backend stored. */
export function runExplanation(run: WorkspaceAutomationRunDto): string | null {
  if (run.status === "skipped")
    return (
      t.skipReason[run.skipReason ?? "conditions"] ?? t.skipReason.conditions!
    );
  if (run.status === "failed" || run.failureClass)
    return (
      (run.failureClass && t.failureClass[run.failureClass]) || t.failedGeneric
    );
  return null;
}

/** The backend's fixed English reason a rule was turned off, in Vietnamese when known. */
export function disabledReasonText(reason: string): string {
  const known = t.disabledReasons[reason];
  if (known) return known;
  const repeated =
    /^Disabled after (\d+) consecutive failed executions\.$/.exec(reason);
  return repeated
    ? fill(t.disabledRepeated, { count: repeated[1] ?? "" })
    : reason;
}

/** dd/MM HH:mm in the phone's time zone. */
export function runTime(iso: string): string {
  const date = new Date(iso);
  const two = (n: number) => String(n).padStart(2, "0");
  return `${two(date.getDate())}/${two(date.getMonth() + 1)} ${two(date.getHours())}:${two(date.getMinutes())}`;
}

export function writeFailureText(reason: string): string {
  switch (reason) {
    case "conflict":
      return t.writeConflict;
    case "invalid":
    case "broken-reference":
      return t.writeInvalid;
    case "limit":
    case "too-many":
      return t.writeLimit;
    case "forbidden":
      return t.writeForbidden;
    default:
      return t.writeFailed;
  }
}
