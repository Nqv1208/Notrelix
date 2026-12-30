import { useEffect, useState } from "react";
import { Skeleton } from "@notrelix/ui-web";
import type {
  WorkspaceAutomationCheckItem,
  WorkspaceAutomationCheckResult,
  WorkspaceAutomationRuleDto,
  WorkspaceAutomationTestResult,
  WorkspaceAutomationWriteResult,
} from "@notrelix/work-management-core";
import { fillCopy } from "./board-settings-format";
import { BUTTON_CLASS } from "./board-settings-parts";
import type { WorkspaceRulesPanelProps } from "./board-settings-types";
import { ChoiceSelect } from "./workspace-rule-editor";
import type { WorkspaceRulesCopy } from "./workspace-rules.copy";

const PANEL_CLASS =
  "mt-2 flex flex-col gap-2 rounded-lg border border-line bg-popover px-3 py-2.5";

/** Where a broken target sits in the rule, in the words of the rules section. */
function whereText(field: string | null, copy: WorkspaceRulesCopy): string {
  if (field === "trigger.groupId") return copy.broken.whereTrigger;
  const step = /^actions\[(\d+)\]$/.exec(field ?? "");
  if (step) return fillCopy(copy.broken.whereStep, { n: Number(step[1]) + 1 });
  const condition = /^conditions\[(\d+)\]$/.exec(field ?? "");
  if (condition)
    return fillCopy(copy.broken.whereCondition, {
      n: Number(condition[1]) + 1,
    });
  return field ?? "";
}

function itemText(
  item: WorkspaceAutomationCheckItem,
  copy: WorkspaceRulesCopy,
): string {
  if (item.code === "broken-reference") {
    const kinds: Readonly<Record<string, string>> = copy.broken.kinds;
    return fillCopy(copy.broken.item, {
      where: whereText(item.field, copy),
      kind: kinds[item.kind ?? ""] ?? item.kind ?? "",
    });
  }
  const items: Readonly<Record<string, string>> = copy.check.items;
  return items[item.code] ?? item.code;
}

type Read =
  | { readonly status: "loading" }
  | {
      readonly status: "ready";
      readonly items: readonly WorkspaceAutomationCheckItem[];
    }
  | {
      readonly status: "error";
      readonly reason: "forbidden" | "not-found" | "failed";
    };

/**
 * UC-AUT-E07: what would refuse turning the rule on, read when the panel opens and changing nothing. The server
 * check on turn-on stays the authority; this lists the same findings first.
 */
export function RuleCheck({
  rule,
  panel,
  copy,
  onClose,
}: {
  rule: WorkspaceAutomationRuleDto;
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onClose: () => void;
}) {
  const t = copy.check;
  const [read, setRead] = useState<Read>({ status: "loading" });
  const [attempt, setAttempt] = useState(0);
  const { onCheck } = panel;
  useEffect(() => {
    let current = true;
    setRead({ status: "loading" });
    void onCheck(rule.id).then((result: WorkspaceAutomationCheckResult) => {
      if (!current) return;
      setRead(
        result.ok
          ? { status: "ready", items: result.items }
          : { status: "error", reason: result.reason },
      );
    });
    return () => {
      current = false;
    };
  }, [onCheck, rule.id, rule.version, attempt]);

  const blocking =
    read.status === "ready"
      ? read.items.filter((item) => item.severity === "blocking")
      : [];
  const warnings =
    read.status === "ready"
      ? read.items.filter((item) => item.severity === "warning")
      : [];
  return (
    <div
      className={PANEL_CLASS}
      role="group"
      aria-label={t.runName.replace("{{name}}", rule.name)}
    >
      {read.status === "loading" ? (
        <div
          role="status"
          aria-label={t.loading}
          className="flex flex-col gap-1.5"
        >
          <Skeleton className="h-4 w-2/3" />
          <Skeleton className="h-4 w-1/2" />
        </div>
      ) : null}
      {read.status === "error" ? (
        <p role="alert" className="m-0 text-item-small text-danger-text">
          {read.reason === "forbidden"
            ? t.forbidden
            : read.reason === "not-found"
              ? t.gone
              : t.error}
        </p>
      ) : null}
      {read.status === "ready" && read.items.length === 0 ? (
        <p role="status" className="m-0 text-item-small">
          {t.clear}
        </p>
      ) : null}
      {blocking.length > 0 ? (
        <div role="status" className="flex flex-col gap-1">
          <p className="m-0 text-item-small font-semibold">{t.blocking}</p>
          <ul
            className="m-0 list-disc pl-5 text-item-small"
            data-testid="check-blocking"
          >
            {blocking.map((item) => (
              <li key={`${item.code}:${item.id ?? ""}:${item.field ?? ""}`}>
                {itemText(item, copy)}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      {warnings.length > 0 ? (
        <div role="status" className="flex flex-col gap-1">
          <p className="m-0 text-item-small font-semibold">{t.warning}</p>
          <ul
            className="m-0 list-disc pl-5 text-item-small"
            data-testid="check-warnings"
          >
            {warnings.map((item) => (
              <li key={`${item.code}:${item.id ?? ""}:${item.field ?? ""}`}>
                {itemText(item, copy)}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      <div className="flex items-center gap-2">
        {read.status === "error" && read.reason === "failed" ? (
          <button
            type="button"
            onClick={() => setAttempt((count) => count + 1)}
            className={BUTTON_CLASS.outline}
          >
            {t.retry}
          </button>
        ) : null}
        <button
          type="button"
          onClick={onClose}
          className={BUTTON_CLASS.outline}
        >
          {t.close}
        </button>
      </div>
    </div>
  );
}

type Test =
  | { readonly status: "idle" }
  | { readonly status: "loading" }
  | { readonly status: "done"; readonly result: WorkspaceAutomationTestResult };

/**
 * UC-AUT-G06: a dry run for a sample card. The person picks a card of the board and reads which steps would run; nothing
 * runs, nothing is written and the rule keeps its version, so the rule may be off.
 */
export function RuleTestRun({
  rule,
  panel,
  copy,
  onClose,
}: {
  rule: WorkspaceAutomationRuleDto;
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onClose: () => void;
}) {
  const t = copy.testRun;
  const [itemId, setItemId] = useState("");
  const [test, setTest] = useState<Test>({ status: "idle" });
  const { onTestRun } = panel;
  const run = () => {
    setTest({ status: "loading" });
    void onTestRun(rule.id, itemId || null).then((result) =>
      setTest({ status: "done", result }),
    );
  };
  const result = test.status === "done" ? test.result : null;
  const stepTypes: Readonly<Record<string, string>> = copy.form.actionTypes;
  const problems: Readonly<Record<string, string>> = copy.check.items;
  return (
    <div
      className={PANEL_CLASS}
      role="group"
      aria-label={fillCopy(t.name, { name: rule.name })}
    >
      <p className="m-0 text-crumb text-meta-foreground">{t.intro}</p>
      <ChoiceSelect
        id={`test-${rule.id}-item`}
        label={t.item}
        value={itemId}
        choices={panel.items}
        choose={t.choose}
        onChange={(value) => {
          setItemId(value);
          setTest({ status: "idle" });
        }}
      />
      {test.status === "loading" ? (
        <div
          role="status"
          aria-label={t.loading}
          className="flex flex-col gap-1.5"
        >
          <Skeleton className="h-4 w-2/3" />
          <Skeleton className="h-4 w-1/2" />
        </div>
      ) : null}
      {result && !result.ok ? (
        <p role="alert" className="m-0 text-item-small text-danger-text">
          {t.errors[result.reason]}
        </p>
      ) : null}
      {result?.ok ? (
        <div role="status" className="flex flex-col gap-1.5">
          <p className="m-0 text-item-small font-semibold">
            {t.outcomes[result.outcome]}
          </p>
          {result.problems.length > 0 ? (
            <ul
              className="m-0 list-disc pl-5 text-item-small"
              data-testid="test-problems"
            >
              {result.problems.map((item) => (
                <li key={`${item.code}:${item.id ?? ""}:${item.field ?? ""}`}>
                  {item.code === "broken-reference"
                    ? copy.broken.title
                    : (problems[item.code] ?? item.code)}
                </li>
              ))}
            </ul>
          ) : null}
          <ol
            className="m-0 list-decimal pl-5 text-item-small"
            data-testid="test-steps"
          >
            {result.steps.map((step) => (
              <li key={step.index}>
                {fillCopy(t.step, {
                  type: stepTypes[step.type] ?? step.type,
                  outcome: t.stepOutcomes[step.outcome],
                })}
              </li>
            ))}
          </ol>
          <p className="m-0 text-crumb text-meta-foreground">
            {t.nothingChanged}
          </p>
        </div>
      ) : null}
      <div className="flex items-center gap-2">
        <button
          type="button"
          onClick={run}
          disabled={test.status === "loading" || itemId === ""}
          className={BUTTON_CLASS.outline}
        >
          {t.run}
        </button>
        <button
          type="button"
          onClick={onClose}
          className={BUTTON_CLASS.outline}
        >
          {t.close}
        </button>
      </div>
    </div>
  );
}

/**
 * UC-AUT-E04: names the person the rule runs as. The page lists the board's people; the server refuses a person
 * who cannot edit the board or touch what an action points at, and a rule that changed since it was read.
 */
export function RunnerForm({
  rule,
  panel,
  copy,
  onSaved,
  onCancel,
}: {
  rule: WorkspaceAutomationRuleDto;
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onSaved: (result: WorkspaceAutomationWriteResult) => void;
  onCancel: () => void;
}) {
  const t = copy.runner;
  const [person, setPerson] = useState(rule.executorUserId ?? "");
  const [busy, setBusy] = useState(false);
  const [refusal, setRefusal] = useState<string | null>(null);
  const unchanged = person === "" || person === (rule.executorUserId ?? "");
  const messages: Readonly<Record<string, string>> = {
    "runner-refused": t.refused,
    conflict: t.conflict,
    "not-found": t.gone,
  };
  return (
    <div
      className={PANEL_CLASS}
      role="group"
      aria-label={fillCopy(t.changeName, { name: rule.name })}
    >
      <p className="m-0 text-item-small font-semibold">{t.title}</p>
      <p className="m-0 text-crumb text-meta-foreground">{t.intro}</p>
      <ChoiceSelect
        id={`runner-${rule.id}`}
        label={t.label}
        value={person}
        choices={panel.people}
        choose={t.choose}
        onChange={(next) => {
          setPerson(next);
          setRefusal(null);
        }}
      />
      {refusal ? (
        <p role="alert" className="m-0 text-item-small text-danger-text">
          {refusal}
        </p>
      ) : null}
      <div className="flex items-center gap-2">
        <button
          type="button"
          disabled={busy || unchanged}
          onClick={() => {
            setBusy(true);
            setRefusal(null);
            void panel
              .onSetRunner(rule.id, person)
              .then((result) => {
                if (result.ok) onSaved(result);
                else setRefusal(messages[result.reason] ?? t.failed);
              })
              .finally(() => setBusy(false));
          }}
          className={BUTTON_CLASS.primary}
        >
          {t.save}
        </button>
        <button
          type="button"
          onClick={onCancel}
          className={BUTTON_CLASS.outline}
        >
          {t.cancel}
        </button>
      </div>
    </div>
  );
}
