import { useState } from "react";
import type {
  WorkspaceAutomationRunDto,
  WorkspaceAutomationRunStatus,
  WorkspaceAutomationWriteResult,
} from "@notrelix/work-management-core";
import { Tag_, BUTTON_CLASS } from "./board-settings-parts";
import { fillCopy } from "./board-settings-format";
import type { WorkspaceRulesPanelProps } from "./board-settings-types";
import type { WorkspaceRulesCopy } from "./workspace-rules.copy";

const RUN_TONE: Readonly<
  Record<WorkspaceAutomationRunStatus, "brand" | "warning">
> = {
  queued: "brand",
  running: "brand",
  succeeded: "brand",
  failed: "warning",
  cancelled: "warning",
  skipped: "brand",
};

/** The name of an action type in the editor's words, or the type itself. */
function stepType(copy: WorkspaceRulesCopy, type: string): string {
  const types: Readonly<Record<string, string>> = copy.form.actionTypes;
  return types[type] ?? type;
}

/**
 * What a failed (or retried) run shows: the sentence of its stable class, never the stored text of an unknown
 * class beyond what the backend already made safe. A run that succeeded or is still waiting shows nothing.
 */
function runFailureText(
  t: WorkspaceRulesCopy["history"],
  run: WorkspaceAutomationRunDto,
): string | null {
  if (run.status !== "failed" && run.status !== "queued") return null;
  const byClass: Readonly<Record<string, string>> = t.failureClass;
  const text = run.failureClass ? byClass[run.failureClass] : undefined;
  return text ?? (run.status === "failed" ? run.error : null);
}

/**
 * Why a Skipped run did not run: its conditions, or the stable reason the system gave. A Slack step skipped because its
 * connection is paused, expired or gone carries the server's own sentence (never a token), which is shown as it is: that is
 * the held step, and it must not read as "the conditions were not met".
 */
function skipReasonText(
  t: WorkspaceRulesCopy["history"],
  run: WorkspaceAutomationRunDto,
): string {
  const reasons: Readonly<Record<string, string>> = t.skipReason;
  return (
    reasons[run.skipReason ?? "conditions"] ??
    run.skipReason ??
    t.skipReason.conditions
  );
}

/** What the run log needs of its page: the runs read for one rule and the two things a person can do to them. */
export type RuleRunsPanel = Pick<
  WorkspaceRulesPanelProps,
  "runs" | "onReloadRuns" | "onCancelRun" | "onRerunStep"
>;

/** The action a failed run stopped at: the first step that failed, if the run recorded one. */
function failedStepOf(run: WorkspaceAutomationRunDto): number | null {
  return run.steps.find((step) => step.status === "failed")?.index ?? null;
}

/**
 * UC-AUT-I03: what the button of a failed step can say. A step that was reran to the end shows none; a rerun
 * that is waiting or running, or the three reruns a step is allowed, or a rule that is off, disables it with the reason.
 */
function rerunState(
  run: WorkspaceAutomationRunDto,
  runs: readonly WorkspaceAutomationRunDto[],
  ruleEnabled: boolean,
): "hidden" | "ready" | "rule-off" | "running" | "limit" {
  if (run.status !== "failed" || run.rerunOfId || failedStepOf(run) === null)
    return "hidden";
  const reruns = runs.filter((other) => other.rerunOfId === run.id);
  if (reruns.some((other) => other.status === "succeeded")) return "hidden";
  if (
    reruns.some(
      (other) => other.status === "queued" || other.status === "running",
    )
  )
    return "running";
  if (reruns.length >= 3) return "limit";
  return ruleEnabled ? "ready" : "rule-off";
}

export function RuleRuns({
  panel,
  copy,
  ruleId,
  ruleEnabled,
  onResult,
}: {
  panel: RuleRunsPanel;
  copy: WorkspaceRulesCopy;
  ruleId: string;
  ruleEnabled: boolean;
  onResult: (result: WorkspaceAutomationWriteResult) => void;
}) {
  const t = copy.history;
  const { runs } = panel;
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [busyRunId, setBusyRunId] = useState<string | null>(null);
  const [rerunningId, setRerunningId] = useState<string | null>(null);
  if (runs.status === "loading")
    return (
      <p role="status" className="mt-2 mb-0 text-crumb text-meta-foreground">
        {t.loading}
      </p>
    );
  if (runs.status === "error")
    return (
      <div role="alert" className="mt-2 flex flex-col items-start gap-2">
        <p className="m-0 text-crumb text-danger-text">{t.error}</p>
        <button
          type="button"
          onClick={panel.onReloadRuns}
          className={BUTTON_CLASS.outline}
        >
          {copy.retry}
        </button>
      </div>
    );
  if (runs.data.length === 0)
    return (
      <p className="mt-2 mb-0 text-crumb text-meta-foreground">{t.empty}</p>
    );
  return (
    <div className="mt-2 border-t border-line pt-2">
      <p className="m-0 mb-1.5 text-crumb text-meta-foreground">{t.note}</p>
      <ul
        aria-label={t.show}
        className="m-0 flex list-none flex-col gap-1.5 p-0"
      >
        {runs.data.map((run) => (
          <li
            key={run.id}
            className="flex flex-wrap items-center gap-2 text-crumb text-muted-foreground"
          >
            <Tag_ tone={RUN_TONE[run.status]}>{t.status[run.status]}</Tag_>
            <time dateTime={run.createdAt}>
              {new Date(run.createdAt).toLocaleString()}
            </time>
            {run.ruleVersion ? (
              <span>{fillCopy(t.version, { version: run.ruleVersion })}</span>
            ) : null}
            {run.status === "queued" && run.attempts > 0 ? (
              <span role="status">
                {fillCopy(t.retrying, { count: run.attempts + 1 })}
              </span>
            ) : run.attempts > 1 ? (
              <span>{fillCopy(t.attempts, { count: run.attempts })}</span>
            ) : null}
            {runFailureText(t, run) ? (
              <span className="text-danger-text">{runFailureText(t, run)}</span>
            ) : null}
            {run.status === "skipped" ? (
              <span>{skipReasonText(t, run)}</span>
            ) : null}
            {run.steps.length > 0 ? (
              <ol className="m-0 flex basis-full list-none flex-col gap-1 p-0 pl-2">
                {run.steps.map((step) => (
                  <li key={step.index} className="flex flex-wrap gap-2">
                    <Tag_
                      tone={
                        step.status === "failed"
                          ? "warning"
                          : step.status === "not-run"
                            ? "neutral"
                            : "brand"
                      }
                    >
                      {t.stepStatus[step.status]}
                    </Tag_>
                    <span>
                      {fillCopy(t.step, {
                        index: step.index + 1,
                        type: stepType(copy, step.type),
                      })}
                    </span>
                    {step.error ? (
                      <span className="text-danger-text">{step.error}</span>
                    ) : null}
                  </li>
                ))}
              </ol>
            ) : null}
            {run.rerunOfId ? (
              <span>
                {fillCopy(t.rerunOf, {
                  step: (run.rerunStep ?? 0) + 1,
                })}
              </span>
            ) : null}
            {(() => {
              const state = rerunState(run, runs.data, ruleEnabled);
              const step = failedStepOf(run);
              if (state === "hidden" || step === null) return null;
              return (
                <div className="flex basis-full flex-col items-start gap-1">
                  <button
                    type="button"
                    disabled={state !== "ready" || rerunningId === run.id}
                    aria-describedby={
                      state === "ready" ? undefined : `rerun-${run.id}-why`
                    }
                    onClick={() => {
                      setRerunningId(run.id);
                      void panel
                        .onRerunStep(ruleId, run.id, step)
                        .then(onResult)
                        .finally(() => setRerunningId(null));
                    }}
                    className={BUTTON_CLASS.outline}
                  >
                    {rerunningId === run.id ? t.rerunning : t.rerun}
                  </button>
                  {state === "ready" ? null : (
                    <span
                      id={`rerun-${run.id}-why`}
                      className="text-crumb text-meta-foreground"
                    >
                      {t.rerunWhy[state]}
                    </span>
                  )}
                </div>
              );
            })()}
            {run.status === "queued" ? (
              <div className="basis-full">
                <button
                  type="button"
                  aria-expanded={confirmingId === run.id}
                  aria-label={fillCopy(t.cancelName, {
                    time: new Date(run.createdAt).toLocaleString(),
                  })}
                  onClick={() =>
                    setConfirmingId((id) => (id === run.id ? null : run.id))
                  }
                  className={BUTTON_CLASS.ghost}
                >
                  {t.cancel}
                </button>
                {confirmingId === run.id ? (
                  <div
                    role="alertdialog"
                    aria-label={t.confirmCancel.title}
                    className="mt-2 flex flex-col gap-2 rounded-lg border border-line bg-popover px-3 py-2.5"
                  >
                    <p className="m-0 text-item-small font-semibold">
                      {t.confirmCancel.title}
                    </p>
                    <p className="m-0 text-crumb text-meta-foreground">
                      {t.confirmCancel.body}
                    </p>
                    <div className="flex items-center gap-2">
                      <button
                        type="button"
                        disabled={busyRunId === run.id}
                        onClick={() => {
                          setBusyRunId(run.id);
                          void panel
                            .onCancelRun(ruleId, run.id)
                            .then((result) => {
                              onResult(result);
                              setConfirmingId(null);
                            })
                            .finally(() => setBusyRunId(null));
                        }}
                        className={BUTTON_CLASS.danger}
                      >
                        {t.confirmCancel.confirm}
                      </button>
                      <button
                        type="button"
                        onClick={() => setConfirmingId(null)}
                        className={BUTTON_CLASS.outline}
                      >
                        {t.confirmCancel.cancel}
                      </button>
                    </div>
                  </div>
                ) : null}
              </div>
            ) : null}
          </li>
        ))}
      </ul>
    </div>
  );
}
