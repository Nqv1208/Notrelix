import { useId, useState, type FormEvent } from "react";
import { ArrowDown, ArrowUp, Plus, TriangleAlert, X } from "lucide-react";
import {
  MAX_AUTOMATION_ACTIONS,
  defaultSchedule,
  isScheduleReady,
  type AutomationActionInput,
  type AutomationScheduleInput,
  type AutomationActionType,
  type AutomationConditionInput,
  type AutomationConditionMatch,
  type AutomationConditionTest,
  type AutomationFieldValueType,
  type WorkspaceAutomationDefinition,
  type WorkspaceAutomationRuleDto,
  type WorkspaceAutomationTrigger,
  type WorkspaceAutomationWriteResult,
  type WorkspaceRuleInvalidArea,
} from "@notrelix/work-management-core";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@notrelix/ui-web";
import { fillCopy } from "./board-settings-format";
import {
  BUTTON_CLASS,
  Callout,
  FormGroup,
  INPUT_CLASS,
} from "./board-settings-parts";
import type {
  WorkspaceRuleChoice,
  WorkspaceRuleField,
  WorkspaceRulesPanelProps,
} from "./board-settings-types";
import { WorkspaceRuleSchedule } from "./workspace-rule-schedule";
import { WORKSPACE_RULE_TEMPLATES } from "./workspace-rule-templates";
import type { WorkspaceRulesCopy } from "./workspace-rules.copy";

const TRIGGERS: readonly WorkspaceAutomationTrigger[] = [
  "ItemMovedToGroup",
  "ItemCreated",
  "ItemAssigned",
  "ScheduleTrigger",
  "Manual",
];

/** The zone a new schedule starts in: the one this browser is in (the runtime names Hanoi by its old name). */
function startZone(): string {
  const zone = new Intl.DateTimeFormat().resolvedOptions().timeZone;
  return !zone || zone === "Asia/Saigon" ? "Asia/Ho_Chi_Minh" : zone;
}

const ACTION_TYPES: readonly AutomationActionType[] = [
  "MoveItem",
  "ChangeStatus",
  "AssignPerson",
  "UpdateField",
  "NotifyMember",
  "SendEmail",
];

const CONDITION_TYPES = [
  "group",
  "status",
  "field",
  "actor",
  "team",
  "elapsed",
] as const;

/** An action as the editor holds it while it is being filled in: ids may still be empty. */
function blankAction(type: AutomationActionType): AutomationActionInput {
  switch (type) {
    case "MoveItem":
      return { type, groupId: "" };
    case "ChangeStatus":
      return { type, optionId: "" };
    case "AssignPerson":
      return { type, userId: "" };
    case "UpdateField":
      return { type, fieldId: "", value: "", valueType: "text" };
    case "NotifyMember":
      return { type, userId: "", message: "" };
    case "SendEmail":
      return { type, userId: "", subject: "", body: "" };
  }
}

function blankCondition(
  type: (typeof CONDITION_TYPES)[number],
): AutomationConditionTest {
  switch (type) {
    case "group":
      return { type, groupId: "" };
    case "status":
      return { type, optionId: "" };
    case "field":
      return { type, fieldId: "", value: "", valueType: "text" };
    case "actor":
      return { type, userId: "" };
    case "team":
      return { type, teamId: "" };
    case "elapsed":
      return { type, since: "due", days: "1" };
  }
}

/** Whether a typed value is complete: a number parses, a checkbox is chosen, text and dates are not empty. */
function valueReady(value: string, valueType: AutomationFieldValueType) {
  if (valueType === "number")
    return value.trim() !== "" && Number.isFinite(Number(value));
  if (valueType === "checkbox") return value === "true" || value === "false";
  return value.trim() !== "";
}

function actionReady(action: AutomationActionInput): boolean {
  switch (action.type) {
    case "MoveItem":
      return action.groupId !== "";
    case "ChangeStatus":
      return action.optionId !== "";
    case "AssignPerson":
    case "NotifyMember":
      return action.userId !== "";
    case "UpdateField":
      return (
        action.fieldId !== "" && valueReady(action.value, action.valueType)
      );
    case "SendEmail":
      return action.userId !== "" && action.subject.trim() !== "";
  }
}

function conditionReady(condition: AutomationConditionInput): boolean {
  switch (condition.type) {
    case "group":
      return condition.groupId !== "";
    case "status":
      return condition.optionId !== "";
    case "field":
      return (
        condition.fieldId !== "" &&
        valueReady(condition.value, condition.valueType)
      );
    case "actor":
      return condition.userId !== "";
    case "team":
      return condition.teamId !== "";
    case "elapsed":
      return /^\d{1,4}$/.test(condition.days) && Number(condition.days) <= 3650;
    case "set":
      return (
        condition.conditions.length > 0 &&
        condition.conditions.every(conditionReady)
      );
  }
}

/** Whether a condition asks who caused the trigger: a person or team test, also inside a group. */
function asksWhoDidIt(condition: AutomationConditionInput): boolean {
  return condition.type === "set"
    ? condition.conditions.some(asksWhoDidIt)
    : condition.type === "actor" || condition.type === "team";
}

let draftKey = 0;
interface Keyed<T> {
  readonly key: number;
  readonly value: T;
}
const keyed = <T,>(value: T): Keyed<T> => ({ key: (draftKey += 1), value });

export function ChoiceSelect({
  id,
  label,
  value,
  choices,
  choose,
  onChange,
}: {
  id: string;
  label: string;
  value: string;
  choices: readonly WorkspaceRuleChoice[];
  choose: string;
  onChange: (value: string) => void;
}) {
  return (
    <FormGroup label={label} htmlFor={id}>
      <Select value={value} onValueChange={onChange}>
        <SelectTrigger id={id} className="w-full">
          <SelectValue placeholder={choose} />
        </SelectTrigger>
        <SelectContent>
          {choices.map((choice) => (
            <SelectItem key={choice.id} value={choice.id}>
              {choice.name}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </FormGroup>
  );
}

function TextInput({
  id,
  label,
  value,
  maxLength = 200,
  onChange,
}: {
  id: string;
  label: string;
  value: string;
  maxLength?: number;
  onChange: (value: string) => void;
}) {
  return (
    <FormGroup label={label} htmlFor={id}>
      <input
        id={id}
        value={value}
        maxLength={maxLength}
        onChange={(event) => onChange(event.target.value)}
        className={INPUT_CLASS}
      />
    </FormGroup>
  );
}

/** A condition compares text and numbers; a date or a checkbox is only written by an action. */
const testableFields = (fields: readonly WorkspaceRuleField[]) =>
  fields.filter((field) => field.type === "text" || field.type === "number");

/** The value of a Set-field action or a field condition, entered the way its field type stores it. */
function ValueInput({
  id,
  label,
  value,
  valueType,
  copy,
  onChange,
}: {
  id: string;
  label: string;
  value: string;
  valueType: AutomationFieldValueType;
  copy: WorkspaceRulesCopy;
  onChange: (value: string) => void;
}) {
  if (valueType === "checkbox")
    return (
      <ChoiceSelect
        id={id}
        label={label}
        value={value}
        choices={[
          { id: "true", name: copy.form.checked },
          { id: "false", name: copy.form.unchecked },
        ]}
        choose={copy.form.choose}
        onChange={onChange}
      />
    );
  if (valueType === "number" || valueType === "date")
    return (
      <FormGroup label={label} htmlFor={id}>
        <input
          id={id}
          type={valueType}
          value={value}
          step={valueType === "number" ? "any" : undefined}
          onChange={(event) => onChange(event.target.value)}
          className={INPUT_CLASS}
        />
      </FormGroup>
    );
  return <TextInput id={id} label={label} value={value} onChange={onChange} />;
}

/** The field of a choice list and the kind of value it stores. */
function fieldType(
  fields: readonly WorkspaceRuleField[],
  fieldId: string,
): AutomationFieldValueType {
  return fields.find((field) => field.id === fieldId)?.type ?? "text";
}

/** The fields one action asks for. */
function ActionParams({
  id,
  action,
  panel,
  copy,
  onChange,
}: {
  id: string;
  action: AutomationActionInput;
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onChange: (next: AutomationActionInput) => void;
}) {
  const t = copy.form;
  switch (action.type) {
    case "MoveItem":
      return (
        <ChoiceSelect
          id={`${id}-group`}
          label={t.group}
          value={action.groupId}
          choices={panel.groups}
          choose={t.choose}
          onChange={(groupId) => onChange({ ...action, groupId })}
        />
      );
    case "ChangeStatus":
      return (
        <ChoiceSelect
          id={`${id}-status`}
          label={t.status}
          value={action.optionId}
          choices={panel.statuses}
          choose={t.choose}
          onChange={(optionId) => onChange({ ...action, optionId })}
        />
      );
    case "AssignPerson":
      return (
        <ChoiceSelect
          id={`${id}-person`}
          label={t.person}
          value={action.userId}
          choices={panel.people}
          choose={t.choose}
          onChange={(userId) => onChange({ ...action, userId })}
        />
      );
    case "UpdateField":
      return (
        <>
          <ChoiceSelect
            id={`${id}-field`}
            label={t.field}
            value={action.fieldId}
            choices={panel.fields}
            choose={t.choose}
            onChange={(fieldId) => {
              const valueType = fieldType(panel.fields, fieldId);
              // A new field starts with an empty value of its own kind (a checkbox starts unchecked).
              onChange({
                ...action,
                fieldId,
                valueType,
                value: valueType === "checkbox" ? "false" : "",
              });
            }}
          />
          <ValueInput
            id={`${id}-value`}
            label={t.value}
            value={action.value}
            valueType={action.valueType}
            copy={copy}
            onChange={(value) => onChange({ ...action, value })}
          />
        </>
      );
    case "NotifyMember":
      return (
        <>
          <ChoiceSelect
            id={`${id}-person`}
            label={t.person}
            value={action.userId}
            choices={panel.people}
            choose={t.choose}
            onChange={(userId) => onChange({ ...action, userId })}
          />
          <TextInput
            id={`${id}-message`}
            label={t.message}
            value={action.message}
            onChange={(message) => onChange({ ...action, message })}
          />
        </>
      );
    case "SendEmail":
      return (
        <>
          <ChoiceSelect
            id={`${id}-person`}
            label={t.person}
            value={action.userId}
            choices={panel.people}
            choose={t.choose}
            onChange={(userId) => onChange({ ...action, userId })}
          />
          <TextInput
            id={`${id}-subject`}
            label={t.subject}
            value={action.subject}
            onChange={(subject) => onChange({ ...action, subject })}
          />
          <TextInput
            id={`${id}-body`}
            label={t.body}
            value={action.body}
            maxLength={1000}
            onChange={(body) => onChange({ ...action, body })}
          />
        </>
      );
  }
}

function ConditionParams({
  id,
  condition,
  panel,
  copy,
  onChange,
}: {
  id: string;
  condition: AutomationConditionTest;
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onChange: (next: AutomationConditionTest) => void;
}) {
  const t = copy.form;
  switch (condition.type) {
    case "group":
      return (
        <ChoiceSelect
          id={`${id}-group`}
          label={t.group}
          value={condition.groupId}
          choices={panel.groups}
          choose={t.choose}
          onChange={(groupId) => onChange({ ...condition, groupId })}
        />
      );
    case "status":
      return (
        <ChoiceSelect
          id={`${id}-status`}
          label={t.status}
          value={condition.optionId}
          choices={panel.statuses}
          choose={t.choose}
          onChange={(optionId) => onChange({ ...condition, optionId })}
        />
      );
    case "field":
      return (
        <>
          <ChoiceSelect
            id={`${id}-field`}
            label={t.field}
            value={condition.fieldId}
            choices={testableFields(panel.fields)}
            choose={t.choose}
            onChange={(fieldId) =>
              onChange({
                ...condition,
                fieldId,
                value: "",
                valueType:
                  fieldType(panel.fields, fieldId) === "number"
                    ? "number"
                    : "text",
              })
            }
          />
          <ValueInput
            id={`${id}-value`}
            label={t.value}
            value={condition.value}
            valueType={condition.valueType}
            copy={copy}
            onChange={(value) => onChange({ ...condition, value })}
          />
        </>
      );
    case "actor":
      return (
        <ChoiceSelect
          id={`${id}-actor`}
          label={t.person}
          value={condition.userId}
          choices={panel.people}
          choose={t.choose}
          onChange={(userId) => onChange({ ...condition, userId })}
        />
      );
    case "team":
      return (
        <ChoiceSelect
          id={`${id}-team`}
          label={t.team}
          value={condition.teamId}
          choices={panel.teams ?? []}
          choose={t.choose}
          onChange={(teamId) => onChange({ ...condition, teamId })}
        />
      );
    case "elapsed":
      return (
        <>
          <ValueInput
            id={`${id}-days`}
            label={t.days}
            value={condition.days}
            valueType="number"
            copy={copy}
            onChange={(days) => onChange({ ...condition, days })}
          />
          <ChoiceSelect
            id={`${id}-since`}
            label={t.since}
            value={condition.since}
            choices={[
              { id: "created", name: t.sinceCreated },
              { id: "due", name: t.sinceDue },
            ]}
            choose={t.choose}
            onChange={(since) =>
              onChange({
                ...condition,
                since: since === "created" ? "created" : "due",
              })
            }
          />
        </>
      );
  }
}

/** A list of conditions with its own "all / any"; at the top level it can also hold groups. */
function ConditionList({
  id,
  entries,
  match,
  types,
  nested = false,
  scheduled,
  panel,
  copy,
  onChange,
  onMatch,
}: {
  id: string;
  entries: readonly AutomationConditionInput[];
  match: AutomationConditionMatch;
  types: readonly (typeof CONDITION_TYPES)[number][];
  nested?: boolean;
  /** A scheduled rule has no person who caused it, so it takes no person or team test. */
  scheduled: boolean;
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  onChange: (next: AutomationConditionInput[]) => void;
  onMatch: (next: AutomationConditionMatch) => void;
}) {
  const t = copy.form;
  // A key per entry that follows it through removals, so a field never shows its neighbour's text.
  const [keys, setKeys] = useState(() => entries.map(() => (draftKey += 1)));
  const add = (entry: AutomationConditionInput) => {
    setKeys((list) => [...list, (draftKey += 1)]);
    onChange([...entries, entry]);
  };
  const replace = (index: number, next: AutomationConditionInput) =>
    onChange(entries.map((entry, at) => (at === index ? next : entry)));

  return (
    <>
      {entries.length > 1 ? (
        <ChoiceSelect
          id={`${id}-match`}
          label={t.match}
          value={match}
          choices={[
            { id: "all", name: t.matchAll },
            { id: "any", name: t.matchAny },
          ]}
          choose={t.choose}
          onChange={(value) => onMatch(value === "any" ? "any" : "all")}
        />
      ) : null}
      {entries.map((entry, index) => (
        <div
          key={keys[index]}
          className="flex flex-wrap items-end gap-2.5 rounded-lg border border-line px-3 py-2.5"
        >
          {entry.type === "set" ? (
            <div
              role="group"
              aria-label={fillCopy(t.groupTitle, { index: index + 1 })}
              className="flex min-w-0 flex-1 flex-col gap-2.5"
            >
              <span className="text-item-small font-semibold">
                {fillCopy(t.groupTitle, { index: index + 1 })}
              </span>
              <ConditionList
                id={`${id}-${keys[index]}`}
                entries={entry.conditions}
                match={entry.match}
                types={types}
                nested
                scheduled={scheduled}
                panel={panel}
                copy={copy}
                onChange={(conditions) =>
                  replace(index, {
                    ...entry,
                    conditions: conditions as AutomationConditionTest[],
                  })
                }
                onMatch={(next) => replace(index, { ...entry, match: next })}
              />
            </div>
          ) : (
            <>
              <span className="pb-2 text-item-small font-semibold">
                {t.conditionTypes[entry.type]}
              </span>
              <ConditionParams
                id={`${id}-c${keys[index]}`}
                condition={entry}
                panel={panel}
                copy={copy}
                onChange={(next) => replace(index, next)}
              />
            </>
          )}
          {scheduled && entry.type !== "set" && asksWhoDidIt(entry) ? (
            <p
              role="alert"
              className="m-0 basis-full text-crumb text-danger-text"
            >
              {t.noPersonOnSchedule}
            </p>
          ) : null}
          <button
            type="button"
            aria-label={fillCopy(t.removeCondition, { index: index + 1 })}
            onClick={() => {
              setKeys((list) => list.filter((_, at) => at !== index));
              onChange(entries.filter((_, at) => at !== index));
            }}
            className={BUTTON_CLASS.ghost}
          >
            <X aria-hidden="true" />
          </button>
        </div>
      ))}
      <div className="flex flex-wrap gap-2">
        {types.map((type) => (
          <button
            key={type}
            type="button"
            onClick={() => add(blankCondition(type))}
            className={BUTTON_CLASS.outline}
          >
            <Plus aria-hidden="true" />
            {t.conditionTypes[type]}
          </button>
        ))}
        {nested ? null : (
          <button
            type="button"
            onClick={() => add({ type: "set", match: "any", conditions: [] })}
            className={BUTTON_CLASS.outline}
          >
            <Plus aria-hidden="true" />
            {t.addGroup}
          </button>
        )}
      </div>
    </>
  );
}

/** The editor of a rule: new, or an edit of `rule` (which saves a new version). */
export function WorkspaceRuleEditor({
  panel,
  copy,
  rule,
  onDone,
  onCancel,
  onReload,
}: {
  panel: WorkspaceRulesPanelProps;
  copy: WorkspaceRulesCopy;
  rule?: WorkspaceAutomationRuleDto;
  onDone: (result: WorkspaceAutomationWriteResult) => void;
  onCancel: () => void;
  /** Starts the editor again from the rule as it is now (after someone else saved first). */
  onReload?: () => void;
}) {
  const t = copy.form;
  const id = useId();
  const [name, setName] = useState(rule?.name ?? "");
  const [trigger, setTrigger] = useState<WorkspaceAutomationTrigger>(
    (rule?.trigger as WorkspaceAutomationTrigger | undefined) ??
      "ItemMovedToGroup",
  );
  const [triggerGroupId, setTriggerGroupId] = useState(
    rule?.triggerGroupId ?? "",
  );
  const [schedule, setSchedule] = useState<AutomationScheduleInput>(
    () => rule?.schedule ?? defaultSchedule(startZone()),
  );
  const [conditions, setConditions] = useState<
    readonly AutomationConditionInput[]
  >(rule?.conditions ?? []);
  const [conditionsMatch, setConditionsMatch] =
    useState<AutomationConditionMatch>(rule?.conditionsMatch ?? "all");
  const [actions, setActions] = useState<
    readonly Keyed<AutomationActionInput>[]
  >((rule?.actions ?? [blankAction("MoveItem")]).map(keyed));
  const [busy, setBusy] = useState(false);
  // The version this editor was opened on: a retry after a conflict stays stale until the editor is reloaded.
  const [baseVersion] = useState(rule?.version ?? 0);
  const [conflict, setConflict] = useState(false);
  // UC-AUT-K02: the part of the form the server refused, told beside that part until the next save.
  const [invalidArea, setInvalidArea] =
    useState<WorkspaceRuleInvalidArea | null>(null);

  // UC-AUT-A08: a template fills a new rule's form; choosing again (or a blank rule) starts it over.
  const [templateId, setTemplateId] = useState("blank");
  function startFrom(next: string) {
    const template = WORKSPACE_RULE_TEMPLATES.find((item) => item.id === next);
    const words = template ? t.templates[template.id] : undefined;
    const message = words && "message" in words ? words.message : "";
    setTemplateId(next);
    setName(words?.name ?? "");
    setTrigger(template?.trigger ?? "ItemMovedToGroup");
    setTriggerGroupId("");
    setSchedule(defaultSchedule(startZone()));
    setConditions(template?.conditions ?? []);
    setConditionsMatch("all");
    setActions(
      (template?.actions ?? [blankAction("MoveItem")]).map((action) =>
        keyed(
          action.type === "NotifyMember"
            ? { ...action, message }
            : action.type === "SendEmail"
              ? { ...action, subject: words?.name ?? "" }
              : action,
        ),
      ),
    );
    setInvalidArea(null);
  }

  const needsTriggerGroup = trigger === "ItemMovedToGroup";
  const scheduled = trigger === "ScheduleTrigger";
  const ready =
    name.trim() !== "" &&
    (!needsTriggerGroup || triggerGroupId !== "") &&
    (!scheduled || isScheduleReady(schedule)) &&
    actions.length > 0 &&
    actions.every((entry) => actionReady(entry.value)) &&
    conditions.every(conditionReady) &&
    !(scheduled && conditions.some(asksWhoDidIt));

  const patchAction = (key: number, next: AutomationActionInput) =>
    setActions((list) =>
      list.map((entry) => (entry.key === key ? { key, value: next } : entry)),
    );
  const moveAction = (index: number, by: -1 | 1) =>
    setActions((list) => {
      const target = index + by;
      if (target < 0 || target >= list.length) return list;
      const next = [...list];
      [next[index], next[target]] = [next[target]!, next[index]!];
      return next;
    });

  function submit(event: FormEvent) {
    event.preventDefault();
    if (!ready || busy) return;
    setBusy(true);
    setInvalidArea(null);
    const definition: WorkspaceAutomationDefinition = {
      name: name.trim(),
      trigger,
      ...(needsTriggerGroup ? { triggerGroupId } : {}),
      ...(scheduled ? { schedule } : {}),
      conditions,
      ...(conditionsMatch === "any" ? { conditionsMatch } : {}),
      actions: actions.map((entry) => entry.value),
    };
    const write = rule
      ? panel.onUpdate(rule.id, definition, baseVersion)
      : panel.onCreate({ ...definition, boardId: panel.boardId });
    void write
      .then((result) => {
        if (!result.ok && result.reason === "conflict") setConflict(true);
        else if (
          !result.ok &&
          result.reason === "invalid" &&
          result.invalidArea
        )
          setInvalidArea(result.invalidArea);
        else onDone(result);
      })
      .finally(() => setBusy(false));
  }

  return (
    <form
      onSubmit={submit}
      aria-label={rule ? t.editTitle : t.title}
      className="mb-3.5 flex flex-col gap-3.5 rounded-[10px] border border-line bg-popover p-3.5"
    >
      {rule ? null : (
        <ChoiceSelect
          id={`${id}-template`}
          label={t.startFrom}
          value={templateId}
          choices={[
            { id: "blank", name: t.startBlank },
            ...WORKSPACE_RULE_TEMPLATES.map((template) => ({
              id: template.id,
              name: t.templates[template.id].name,
            })),
          ]}
          choose={t.choose}
          onChange={startFrom}
        />
      )}
      <FormGroup
        label={t.name}
        htmlFor={`${id}-name`}
        error={invalidArea === "name" ? t.errors.name : undefined}
        errorId={`${id}-name-error`}
      >
        <input
          id={`${id}-name`}
          value={name}
          maxLength={160}
          placeholder={t.namePlaceholder}
          aria-invalid={invalidArea === "name" ? true : undefined}
          aria-describedby={
            invalidArea === "name" ? `${id}-name-error` : undefined
          }
          onChange={(event) => {
            setName(event.target.value);
            if (invalidArea === "name") setInvalidArea(null);
          }}
          className={INPUT_CLASS}
        />
      </FormGroup>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <FormGroup
          label={t.trigger}
          htmlFor={`${id}-trigger`}
          error={
            // A refused schedule is told inside the schedule group, not on the trigger choice.
            scheduled
              ? undefined
              : invalidArea === "trigger"
                ? t.errors.trigger
                : invalidArea === "trigger-unavailable"
                  ? t.errors.triggerUnavailable
                  : undefined
          }
        >
          <Select
            value={trigger}
            onValueChange={(value) =>
              setTrigger(value as WorkspaceAutomationTrigger)
            }
          >
            <SelectTrigger id={`${id}-trigger`} className="w-full">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {TRIGGERS.map((key) => (
                <SelectItem key={key} value={key}>
                  {copy.triggers[key]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </FormGroup>
        {needsTriggerGroup ? (
          <ChoiceSelect
            id={`${id}-trigger-group`}
            label={t.triggerGroup}
            value={triggerGroupId}
            choices={panel.groups}
            choose={t.choose}
            onChange={setTriggerGroupId}
          />
        ) : null}
      </div>
      {scheduled ? (
        <WorkspaceRuleSchedule
          schedule={schedule}
          copy={copy}
          now={panel.now ?? new Date()}
          error={
            invalidArea === "trigger" || invalidArea === "trigger-unavailable"
              ? t.errors.schedule
              : undefined
          }
          onChange={setSchedule}
        />
      ) : null}

      <fieldset className="m-0 flex flex-col gap-2.5 border-0 p-0">
        <legend className="mb-1.5 p-0 text-item-small font-semibold">
          {t.conditionsTitle}
        </legend>
        {invalidArea === "conditions" ? (
          <p role="alert" className="m-0 text-crumb text-danger-text">
            {t.errors.conditions}
          </p>
        ) : null}
        {conditions.length === 0 ? (
          <p className="m-0 text-crumb text-meta-foreground">
            {t.conditionsNone}
          </p>
        ) : null}
        <ConditionList
          key={templateId}
          id={`${id}-conditions`}
          entries={conditions}
          match={conditionsMatch}
          scheduled={scheduled}
          // A scheduled rule has no person who caused it.
          types={CONDITION_TYPES.filter(
            (type) => !scheduled || (type !== "actor" && type !== "team"),
          )}
          panel={panel}
          copy={copy}
          onChange={setConditions}
          onMatch={setConditionsMatch}
        />
      </fieldset>

      <fieldset className="m-0 flex flex-col gap-2.5 border-0 p-0">
        <legend className="mb-1.5 p-0 text-item-small font-semibold">
          {t.actionsTitle}
        </legend>
        {invalidArea === "actions" ||
        invalidArea === "action-unavailable" ||
        invalidArea === "secret" ? (
          <p role="alert" className="m-0 text-crumb text-danger-text">
            {invalidArea === "secret"
              ? t.errors.secret
              : invalidArea === "action-unavailable"
                ? t.errors.actionUnavailable
                : t.errors.actions}
          </p>
        ) : null}
        {actions.map((entry, index) => (
          <div
            key={entry.key}
            role="group"
            aria-label={fillCopy(t.action, { index: index + 1 })}
            className="flex flex-col gap-2.5 rounded-lg border border-line px-3 py-2.5"
          >
            <div className="flex flex-wrap items-end gap-2.5">
              <FormGroup
                label={fillCopy(t.action, { index: index + 1 })}
                htmlFor={`${id}-a${entry.key}-type`}
              >
                <Select
                  value={entry.value.type}
                  onValueChange={(value) =>
                    patchAction(
                      entry.key,
                      blankAction(value as AutomationActionType),
                    )
                  }
                >
                  <SelectTrigger
                    id={`${id}-a${entry.key}-type`}
                    className="w-full"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {ACTION_TYPES.map((type) => (
                      <SelectItem key={type} value={type}>
                        {t.actionTypes[type]}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FormGroup>
              <ActionParams
                id={`${id}-a${entry.key}`}
                action={entry.value}
                panel={panel}
                copy={copy}
                onChange={(next) => patchAction(entry.key, next)}
              />
              <span className="ml-auto flex gap-1">
                <button
                  type="button"
                  disabled={index === 0}
                  aria-label={fillCopy(t.moveUp, { index: index + 1 })}
                  onClick={() => moveAction(index, -1)}
                  className={BUTTON_CLASS.ghost}
                >
                  <ArrowUp aria-hidden="true" />
                </button>
                <button
                  type="button"
                  disabled={index === actions.length - 1}
                  aria-label={fillCopy(t.moveDown, { index: index + 1 })}
                  onClick={() => moveAction(index, 1)}
                  className={BUTTON_CLASS.ghost}
                >
                  <ArrowDown aria-hidden="true" />
                </button>
                <button
                  type="button"
                  disabled={actions.length === 1}
                  aria-label={fillCopy(t.remove, { index: index + 1 })}
                  onClick={() =>
                    setActions((list) =>
                      list.filter((candidate) => candidate.key !== entry.key),
                    )
                  }
                  className={BUTTON_CLASS.ghost}
                >
                  <X aria-hidden="true" />
                </button>
              </span>
            </div>
          </div>
        ))}
        <div className="flex items-center gap-3">
          <button
            type="button"
            disabled={actions.length >= MAX_AUTOMATION_ACTIONS}
            onClick={() =>
              setActions((list) => [
                ...list,
                keyed(blankAction("ChangeStatus")),
              ])
            }
            className={BUTTON_CLASS.outline}
          >
            <Plus aria-hidden="true" />
            {t.addAction}
          </button>
          {actions.length >= MAX_AUTOMATION_ACTIONS ? (
            <span className="text-crumb text-meta-foreground">
              {t.actionLimit}
            </span>
          ) : null}
        </div>
      </fieldset>

      {conflict && rule ? (
        <Callout icon={TriangleAlert} tone="warning" role="alert">
          <span className="flex flex-1 flex-col gap-2">
            <span>
              <b className="font-semibold">{t.conflict.title}</b>{" "}
              {fillCopy(t.conflict.body, { version: rule.version })}
            </span>
            {onReload ? (
              <span>
                <button
                  type="button"
                  onClick={onReload}
                  className={BUTTON_CLASS.outline}
                >
                  {t.conflict.reload}
                </button>
              </span>
            ) : null}
          </span>
        </Callout>
      ) : null}
      <p className="m-0 text-crumb text-meta-foreground">{t.hint}</p>
      <div className="flex items-center gap-2">
        <button
          type="submit"
          disabled={!ready || busy}
          className={BUTTON_CLASS.primary}
        >
          {rule ? t.save : t.submit}
        </button>
        <button
          type="button"
          onClick={onCancel}
          className={BUTTON_CLASS.outline}
        >
          {t.cancel}
        </button>
      </div>
    </form>
  );
}
