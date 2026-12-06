import { useId, useState } from "react";
import {
  History,
  Lock,
  Pencil,
  Plus,
  Trash2,
  TriangleAlert,
  Zap,
} from "lucide-react";
import { Skeleton } from "@notrelix/ui-web";
import type {
  AutomationActionInput,
  AutomationConditionInput,
  WorkspaceAutomationRuleDto,
  WorkspaceAutomationRunDto,
  WorkspaceAutomationRunStatus,
  WorkspaceAutomationWriteResult,
} from "@notrelix/work-management-core";
import { useSettings } from "./board-settings-context";
import { fillCopy } from "./board-settings-format";
import {
  BUTTON_CLASS,
  Callout,
  SectionHeader,
  SectionLine,
  SwitchControl,
  Tag_,
} from "./board-settings-parts";
import type {
  WorkspaceRuleChoice,
  WorkspaceRulesPanelProps,
} from "./board-settings-types";
import { disabledReasonText } from "./automation-disabled-reason";
import { WorkspaceRuleEditor } from "./workspace-rule-editor";
import { RuleCheck, RunnerForm } from "./workspace-rule-tools";
import type { WorkspaceRulesCopy } from "./workspace-rules.copy";

type Lookup = (
  list: readonly WorkspaceRuleChoice[],
  id: string,
  copy: WorkspaceRulesCopy,
) => string;

/** The name of a choice in quotes, or the words for something that is gone. */
const named: Lookup = (list, id, copy) => {
  const choice = list.find((candidate) => candidate.id === id);
  return choice ? `“${choice.name}”` : copy.unknown;
};

function actionText(
  action: AutomationActionInput,
  copy: WorkspaceRulesCopy,
  panel: WorkspaceRulesPanelProps,
): string {
  const t = copy.actionLabels;
  switch (action.type) {
    case "MoveItem":
      return fillCopy(t.MoveItem, {
        group: named(panel.groups, action.groupId, copy),
      });
    case "ChangeStatus":
      return fillCopy(t.ChangeStatus, {
        status: named(panel.statuses, action.optionId, copy),
      });
    case "AssignPerson":
      return fillCopy(t.AssignPerson, {
        person: named(panel.people, action.userId, copy),
      });
    case "UpdateField":
      return fillCopy(t.UpdateField, {
        field: named(panel.fields, action.fieldId, copy),
        value: `“${action.value}”`,
      });
    case "NotifyMember":
      return fillCopy(t.NotifyMember, {
        person: named(panel.people, action.userId, copy),
      });
    case "SendEmail":
      return fillCopy(t.SendEmail, {
        person: named(panel.people, action.userId, copy),
      });
  }
}

function conditionText(
  condition: AutomationConditionInput,
  copy: WorkspaceRulesCopy,
  panel: WorkspaceRulesPanelProps,
): string {
  const t = copy.conditionLabels;
  switch (condition.type) {
    case "group":
      return fillCopy(t.group, {
        group: named(panel.groups, condition.groupId, copy),
      });
    case "status":
      return fillCopy(t.status, {
        status: named(panel.statuses, condition.optionId, copy),
      });
    case "field":
      return fillCopy(t.field, {
        field: named(panel.fields, condition.fieldId, copy),
        value: `“${condition.value}”`,
      });
  }
}

/** "When an item is created and its status is X, set Y, then notify Z" in the words of the copy. */
function ruleSentence(
  rule: WorkspaceAutomationRuleDto,
  copy: WorkspaceRulesCopy,
  panel: WorkspaceRulesPanelProps,
): string {
  const triggers: Readonly<Record<string, string>> = copy.triggers;
  const trigger =
    rule.trigger === "ItemMovedToGroup" && rule.triggerGroupId
      ? fillCopy(copy.triggerMovedTo, {
          group: named(panel.groups, rule.triggerGroupId, copy),
        })
      : (triggers[rule.trigger] ?? rule.trigger);
  const conditions =
    rule.conditions.length > 0
      ? fillCopy(copy.ifPart, {
          conditions: rule.conditions
            .map((condition) => conditionText(condition, copy, panel))
            .join(copy.andJoin),
        })
      : "";
  const actions = rule.actions
    .map((action) => actionText(action, copy, panel))
    .join(copy.thenJoin);
  return fillCopy(copy.line, { trigger, conditions, actions });
}

/** Where a refused rule names its broken target: the trigger, an action or a condition. */
function brokenWhere(field: string, copy: WorkspaceRulesCopy): string {
  if (field === "trigger.groupId") return copy.broken.whereTrigger;
  const step = /^actions\[(\d+)\]$/.exec(field);
  if (step) return fillCopy(copy.broken.whereStep, { n: Number(step[1]) + 1 });
  const condition = /^conditions\[(\d+)\]$/.exec(field);
  if (condition)
    return fillCopy(copy.broken.whereCondition, {
      n: Number(condition[1]) + 1,
    });
  return field;
}

/** What a refused write says: a refused enable lists every archived or deleted target it names. */
function Feedback({
  result,
  copy,
  billingHref,
  className = "mb-3",
}: {
  result: WorkspaceAutomationWriteResult;
  copy: WorkspaceRulesCopy;
  billingHref?: string;
  className?: string;
}) {
  if (result.ok) return null;
  // UC-AUT-M01: the plan's limit says what to do next and where to upgrade.
  if (result.reason === "limit") {
    return (
      <Callout
        icon={TriangleAlert}
        tone="warning"
        role="alert"
        className={`${className} items-start`}
      >
        <span className="flex flex-col gap-1.5">
          <span>{copy.feedback.limit}</span>
          {billingHref ? (
            <a href={billingHref} className="font-semibold underline">
              {copy.feedback.upgrade}
            </a>
          ) : null}
        </span>
      </Callout>
    );
  }
  if (result.reason === "broken-reference") {
    const kinds: Readonly<Record<string, string>> = copy.broken.kinds;
    return (
      <Callout
        icon={TriangleAlert}
        tone="warning"
        role="alert"
        className="mb-3 items-start"
      >
        <span className="flex flex-col gap-1">
          <b className="font-semibold">{copy.broken.title}</b>
          <ul className="m-0 list-disc pl-5" data-testid="broken-references">
            {(result.brokenReferences ?? []).map((reference) => (
              <li key={`${reference.field}:${reference.id}`}>
                {fillCopy(copy.broken.item, {
                  where: brokenWhere(reference.field, copy),
                  kind: kinds[reference.kind] ?? reference.kind,
                })}
              </li>
            ))}
          </ul>
          <span>{copy.broken.fix}</span>
        </span>
      </Callout>
    );
  }
  return (
    <Callout
      icon={TriangleAlert}
      tone="warning"
      role="alert"
      className={className}
    >
      {copy.feedback[result.reason]}
    </Callout>
  );
}

/** The "Tự động hoá" section when the backend's workspace rules are shown. */
export function WorkspaceRulesSection({
  panel,
}: {
  panel: WorkspaceRulesPanelProps;
}) {
  const { copy: board } = useSettings();
  const copy = board.automations.rules;
  const [creating, setCreating] = useState(false);
  const [feedback, setFeedback] =
    useState<WorkspaceAutomationWriteResult | null>(null);
  const show = (result: WorkspaceAutomationWriteResult) =>
    setFeedback(result.ok ? null : result);

  const running = panel.rules.filter((rule) => rule.enabled);
  const off = panel.rules.filter((rule) => !rule.enabled);

  return (
    <section
      aria-labelledby="bs-rules-h"
      className="min-w-0 flex-1 overflow-auto px-6 pt-5 pb-6"
    >
      <div className="max-w-[780px]">
        <SectionHeader
          id="bs-rules-h"
          title={copy.title}
          intro={copy.intro}
          actions={
            panel.status === "ready" ? (
              <button
                type="button"
                aria-expanded={creating}
                onClick={() => setCreating((open) => !open)}
                className={BUTTON_CLASS.primary}
              >
                <Plus aria-hidden="true" />
                {copy.create}
              </button>
            ) : null
          }
        />
        {panel.status === "loading" ? (
          <div
            role="status"
            aria-label={copy.loading}
            className="flex flex-col gap-2.5"
          >
            <Skeleton className="h-16 rounded-[10px]" />
            <Skeleton className="h-16 rounded-[10px]" />
          </div>
        ) : null}
        {panel.status === "error" ? (
          <div role="alert" className="flex flex-col items-start gap-2.5">
            <Callout icon={TriangleAlert} tone="warning">
              {copy.error}
            </Callout>
            <button
              type="button"
              onClick={panel.onReload}
              className={BUTTON_CLASS.outline}
            >
              {copy.retry}
            </button>
          </div>
        ) : null}
        {panel.status === "forbidden" ? (
          <Callout icon={Lock} role="status">
            <span>
              <strong>{copy.forbidden.title}.</strong> {copy.forbidden.body}
            </span>
          </Callout>
        ) : null}
        {panel.status === "ready" ? (
          <>
            {feedback ? (
              <Feedback
                result={feedback}
                copy={copy}
                billingHref={panel.billingHref}
              />
            ) : null}
            {creating ? (
              <WorkspaceRuleEditor
                panel={panel}
                copy={copy}
                onDone={(result) => {
                  show(result);
                  if (result.ok) setCreating(false);
                }}
                onCancel={() => setCreating(false)}
              />
            ) : null}
            {panel.rules.length === 0 ? (
              <p className="m-0 text-item-small text-meta-foreground">
                {copy.empty}
              </p>
            ) : null}
            {running.length > 0 ? (
              <>
                <SectionLine
                  title={copy.running}
                  count={running.length}
                  note={copy.scope}
                />
                <RuleList
                  rules={running}
                  panel={panel}
                  copy={copy}
                  onResult={show}
                />
              </>
            ) : null}
            {off.length > 0 ? (
              <>
                <SectionLine
                  title={copy.off}
                  count={off.length}
                  note={running.length === 0 ? copy.scope : undefined}
                />
                <RuleList
                  rules={off}
                  panel={panel}
                  copy={copy}
                  onResult={show}
                />
              </>
            ) : null}
            <DeletedRules panel={panel} copy={copy} onResult={show} />
          </>
        ) : null}
      </div>
    </section>
  );
}

/** UC-AUT-A07: the rules deleted in the last 90 days, read when the list is opened, restored one at a time. */
function DeletedRules({
  panel,
  copy,
  onResult,
}: {
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onResult: (result: WorkspaceAutomationWriteResult) => void;
}) {
  const t = copy.deleted;
  const [open, setOpen] = useState(false);
  const [busyId, setBusyId] = useState<string | null>(null);
  const listId = useId();
  const { deleted } = panel;
  return (
    <div className="mt-5">
      <button
        type="button"
        aria-expanded={open}
        aria-controls={listId}
        onClick={() => {
          panel.onOpenDeleted(!open);
          setOpen(!open);
        }}
        className={BUTTON_CLASS.ghostBrand}
      >
        <Trash2 aria-hidden="true" />
        {open ? t.hide : t.show}
      </button>
      <div id={listId} hidden={!open} className="mt-2">
        {open ? (
          <>
            <p className="m-0 mb-2 text-crumb text-meta-foreground">
              {t.intro}
            </p>
            {deleted.status === "loading" ? (
              <p role="status" className="m-0 text-crumb text-meta-foreground">
                {t.loading}
              </p>
            ) : null}
            {deleted.status === "error" ? (
              <div role="alert" className="flex flex-col items-start gap-2">
                <p className="m-0 text-crumb text-danger-text">{t.error}</p>
                <button
                  type="button"
                  onClick={() => panel.onOpenDeleted(true)}
                  className={BUTTON_CLASS.outline}
                >
                  {copy.retry}
                </button>
              </div>
            ) : null}
            {deleted.status === "ready" && deleted.data.length === 0 ? (
              <p className="m-0 text-crumb text-meta-foreground">{t.empty}</p>
            ) : null}
            {deleted.status === "ready" && deleted.data.length > 0 ? (
              <ul className="m-0 flex list-none flex-col gap-2 p-0">
                {deleted.data.map((rule) => (
                  <li
                    key={rule.id}
                    className="flex items-center gap-3 rounded-[10px] border border-line bg-popover px-3.5 py-2.5"
                  >
                    <span className="min-w-0 flex-1">
                      <span className="block text-item-ui font-semibold break-words text-muted-foreground">
                        {rule.name}
                      </span>
                      {rule.changedAt ? (
                        <time
                          dateTime={rule.changedAt}
                          className="block text-crumb text-meta-foreground"
                        >
                          {fillCopy(t.deletedOn, {
                            date: new Date(rule.changedAt).toLocaleDateString(),
                          })}
                        </time>
                      ) : null}
                    </span>
                    <button
                      type="button"
                      disabled={busyId !== null}
                      aria-label={fillCopy(t.restoreName, { name: rule.name })}
                      onClick={() => {
                        setBusyId(rule.id);
                        void panel
                          .onRestore(rule.id)
                          .then(onResult)
                          .finally(() => setBusyId(null));
                      }}
                      className={BUTTON_CLASS.outline}
                    >
                      {t.restore}
                    </button>
                  </li>
                ))}
              </ul>
            ) : null}
          </>
        ) : null}
      </div>
    </div>
  );
}

function RuleList({
  rules,
  panel,
  copy,
  onResult,
}: {
  rules: readonly WorkspaceAutomationRuleDto[];
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onResult: (result: WorkspaceAutomationWriteResult) => void;
}) {
  return (
    <ul className="m-0 flex list-none flex-col gap-2.5 p-0">
      {rules.map((rule) => (
        <RuleCard
          key={rule.id}
          rule={rule}
          panel={panel}
          copy={copy}
          onResult={onResult}
        />
      ))}
    </ul>
  );
}

function RuleCard({
  rule,
  panel,
  copy,
  onResult,
}: {
  rule: WorkspaceAutomationRuleDto;
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onResult: (result: WorkspaceAutomationWriteResult) => void;
}) {
  const [busy, setBusy] = useState(false);
  const open = panel.openRuleId === rule.id;
  const sentenceId = useId();
  const [editing, setEditing] = useState(false);
  const [editorKey, setEditorKey] = useState(0);
  const [confirming, setConfirming] = useState(false);
  const [confirmingOff, setConfirmingOff] = useState(false);
  // UC-AUT-E07, E04: the check and the runner form grow under the card, one at a time.
  const [tool, setTool] = useState<"check" | "runner" | null>(null);
  // UC-AUT-M04: a refused turn-on says so under its own switch, not only above the list.
  const [limitHit, setLimitHit] = useState(false);
  const runner = panel.people.find(
    (person) => person.id === rule.executorUserId,
  );
  if (editing)
    return (
      <li>
        <WorkspaceRuleEditor
          key={editorKey}
          onReload={() => setEditorKey((key) => key + 1)}
          panel={panel}
          copy={copy}
          rule={rule}
          onDone={(result) => {
            onResult(result);
            if (result.ok) setEditing(false);
          }}
          onCancel={() => setEditing(false)}
        />
      </li>
    );
  return (
    <li
      aria-labelledby={`${sentenceId}-n`}
      className="rounded-[10px] border border-line bg-popover px-3.5 py-3"
    >
      <div className="flex items-start gap-3">
        <span
          aria-hidden="true"
          className="mt-0.5 grid size-7 shrink-0 place-items-center rounded-lg bg-brand-subtle text-brand-subtle-foreground"
        >
          <Zap className="size-3.5" />
        </span>
        <div className="min-w-0 flex-1">
          <p
            id={`${sentenceId}-n`}
            className="m-0 text-item-ui font-semibold break-words"
          >
            {rule.name}
          </p>
          <p
            id={sentenceId}
            className="mt-0.5 mb-0 text-item-small text-meta-foreground"
          >
            {ruleSentence(rule, copy, panel)}
          </p>
          <p className="mt-1 mb-0 text-crumb text-meta-foreground">
            {fillCopy(copy.version, { version: rule.version })}
            {runner ? (
              <span> · {fillCopy(copy.runsAs, { person: runner.name })}</span>
            ) : null}
          </p>
          {rule.invalidCode ? (
            <p className="mt-1.5 mb-0" data-testid="rule-invalid">
              <Tag_ tone="warning">{copy.invalid}</Tag_>
            </p>
          ) : null}
          {rule.disabledReason ? (
            <p className="mt-1.5 mb-0">
              <Tag_ tone="warning">
                {fillCopy(copy.disabledBy, {
                  reason: disabledReasonText(copy, rule.disabledReason),
                })}
              </Tag_>
            </p>
          ) : null}
        </div>
        <SwitchControl
          checked={rule.enabled}
          disabled={busy || (Boolean(rule.invalidCode) && !rule.enabled)}
          label={fillCopy(copy.toggle, { name: rule.name })}
          describedBy={sentenceId}
          onChange={(next) => {
            // Turning a rule off asks first: it is the kill switch and it stops the rule now.
            if (!next) {
              setConfirmingOff(true);
              return;
            }
            setBusy(true);
            setLimitHit(false);
            void panel
              .onSetEnabled(rule.id, next)
              .then((result) => {
                if (!result.ok && result.reason === "limit") setLimitHit(true);
                else onResult(result);
              })
              .finally(() => setBusy(false));
          }}
        />
      </div>
      {limitHit ? (
        <Feedback
          result={{ ok: false, reason: "limit" }}
          copy={copy}
          billingHref={panel.billingHref}
          className="mt-2"
        />
      ) : null}
      <div className="mt-2 flex flex-wrap items-center gap-1">
        <button
          type="button"
          aria-expanded={open}
          onClick={() => panel.onOpenRuns(open ? null : rule.id)}
          className={BUTTON_CLASS.ghostBrand}
        >
          <History aria-hidden="true" />
          {open ? copy.history.hide : copy.history.show}
        </button>
        <button
          type="button"
          aria-label={fillCopy(copy.editName, { name: rule.name })}
          onClick={() => setEditing(true)}
          className={BUTTON_CLASS.ghost}
        >
          <Pencil aria-hidden="true" />
          {copy.edit}
        </button>
        <button
          type="button"
          aria-label={fillCopy(copy.check.runName, { name: rule.name })}
          aria-expanded={tool === "check"}
          onClick={() => setTool(tool === "check" ? null : "check")}
          className={BUTTON_CLASS.ghost}
        >
          {copy.check.run}
        </button>
        <button
          type="button"
          aria-label={fillCopy(copy.runner.changeName, { name: rule.name })}
          aria-expanded={tool === "runner"}
          onClick={() => setTool(tool === "runner" ? null : "runner")}
          className={BUTTON_CLASS.ghost}
        >
          {copy.runner.change}
        </button>
        <button
          type="button"
          aria-label={fillCopy(copy.deleteName, { name: rule.name })}
          aria-expanded={confirming}
          onClick={() => setConfirming((value) => !value)}
          className={BUTTON_CLASS.ghost}
        >
          <Trash2 aria-hidden="true" />
          {copy.delete}
        </button>
      </div>
      {tool === "check" ? (
        <RuleCheck
          rule={rule}
          panel={panel}
          copy={copy}
          onClose={() => setTool(null)}
        />
      ) : null}
      {tool === "runner" ? (
        <RunnerForm
          rule={rule}
          panel={panel}
          copy={copy}
          onSaved={(result) => {
            onResult(result);
            setTool(null);
          }}
          onCancel={() => setTool(null)}
        />
      ) : null}
      {confirmingOff && rule.enabled ? (
        <div
          role="alertdialog"
          aria-label={copy.confirmOff.title}
          className="mt-2 flex flex-col gap-2 rounded-lg border border-line bg-popover px-3 py-2.5"
        >
          <p className="m-0 text-item-small font-semibold">
            {copy.confirmOff.title}
          </p>
          <p className="m-0 text-crumb text-meta-foreground">
            {copy.confirmOff.body}
          </p>
          <div className="flex items-center gap-2">
            <button
              type="button"
              disabled={busy}
              onClick={() => {
                setBusy(true);
                void panel
                  .onSetEnabled(rule.id, false)
                  .then((result) => {
                    onResult(result);
                    setConfirmingOff(false);
                  })
                  .finally(() => setBusy(false));
              }}
              className={BUTTON_CLASS.danger}
            >
              {copy.confirmOff.confirm}
            </button>
            <button
              type="button"
              onClick={() => setConfirmingOff(false)}
              className={BUTTON_CLASS.outline}
            >
              {copy.confirmOff.cancel}
            </button>
          </div>
        </div>
      ) : null}
      {confirming ? (
        <div
          role="alertdialog"
          aria-label={copy.confirmDelete.title}
          className="mt-2 flex flex-col gap-2 rounded-lg border border-line bg-popover px-3 py-2.5"
        >
          <p className="m-0 text-item-small font-semibold">
            {copy.confirmDelete.title}
          </p>
          <p className="m-0 text-crumb text-meta-foreground">
            {copy.confirmDelete.body}
          </p>
          <div className="flex items-center gap-2">
            <button
              type="button"
              disabled={busy}
              onClick={() => {
                setBusy(true);
                void panel
                  .onDelete(rule.id)
                  .then((result) => {
                    onResult(result);
                    if (!result.ok) setConfirming(false);
                  })
                  .finally(() => setBusy(false));
              }}
              className={BUTTON_CLASS.danger}
            >
              {copy.confirmDelete.confirm}
            </button>
            <button
              type="button"
              onClick={() => setConfirming(false)}
              className={BUTTON_CLASS.outline}
            >
              {copy.confirmDelete.cancel}
            </button>
          </div>
        </div>
      ) : null}
      {open ? (
        <RuleRuns
          panel={panel}
          copy={copy}
          ruleId={rule.id}
          onResult={onResult}
        />
      ) : null}
    </li>
  );
}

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

/** Why a Skipped run did not run: its conditions, or the stable reason the system gave. */
function skipReasonText(
  t: WorkspaceRulesCopy["history"],
  run: WorkspaceAutomationRunDto,
): string {
  const reasons: Readonly<Record<string, string>> = t.skipReason;
  return reasons[run.skipReason ?? "conditions"] ?? t.skipReason.conditions;
}

function RuleRuns({
  panel,
  copy,
  ruleId,
  onResult,
}: {
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  ruleId: string;
  onResult: (result: WorkspaceAutomationWriteResult) => void;
}) {
  const t = copy.history;
  const { runs } = panel;
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [busyRunId, setBusyRunId] = useState<string | null>(null);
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
