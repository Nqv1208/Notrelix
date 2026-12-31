import { useId, useMemo, useState, type FormEvent } from "react";
import { TriangleAlert } from "lucide-react";
import { Skeleton } from "@notrelix/ui-web";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@notrelix/ui-web";
import {
  SLACK_MESSAGE_MAX_LENGTH,
  type CreateWorkspaceSlackRuleInput,
  type CreateWorkspaceWebhookRuleInput,
  type ProviderEventSource,
  type WorkspaceAutomationWriteResult,
  type WorkspaceSlackConnectionDto,
  type WorkspaceWideRuleDto,
  type WorkspaceWideTrigger,
} from "@notrelix/work-management-core";
import { fillCopy } from "../board-settings/board-settings-format";
import {
  BUTTON_CLASS,
  Callout,
  FormGroup,
  INPUT_CLASS,
  SwitchControl,
  TEXTAREA_CLASS,
  Tag_,
} from "../board-settings/board-settings-parts";
import { disabledReasonText } from "../board-settings/automation-disabled-reason";
import {
  RuleRuns,
  type RuleRunsPanel,
} from "../board-settings/workspace-rule-runs";
import { Feedback } from "../board-settings/workspace-rules-section";
import type { WorkspaceRulesCopy } from "../board-settings/workspace-rules.copy";

const TRIGGERS: readonly WorkspaceWideTrigger[] = [
  "ItemCreated",
  "ItemAssigned",
];

/** The webhook path the backend accepts: segments of letters, digits, `_` or `-`, joined by `/`. */
const WEBHOOK_PATH = /^[A-Za-z0-9_-]{1,64}(\/[A-Za-z0-9_-]{1,64})*$/;

/** The channel the server accepts: an ID or a lowercase name, an optional leading #. */
const SLACK_CHANNEL = /^#?([CGD][A-Z0-9]{8,}|[a-z0-9][a-z0-9._-]{0,79})$/;

type RuleAction = "webhook" | "slack";

/** The Slack connections the editor may pick, as the page read them. */
export interface SlackConnectionsPanel {
  readonly status: "loading" | "error" | "ready";
  readonly data: readonly WorkspaceSlackConnectionDto[];
}

const ALL = "all";
const WORKSPACE = "workspace";

export interface WorkspaceAutomationsPageProps {
  readonly copy: WorkspaceRulesCopy;
  readonly state: "loading" | "error" | "forbidden" | "ready";
  readonly rules: readonly WorkspaceWideRuleDto[];
  readonly boards: readonly { id: string; name: string }[];
  readonly onReload: () => void;
  readonly onCreate: (
    input: CreateWorkspaceWebhookRuleInput,
  ) => Promise<WorkspaceAutomationWriteResult>;
  /** Linked repositories whose events can start a rule; none means the choice is not offered. */
  readonly providerEvents?: readonly ProviderEventSource[];
  readonly onCreateSlack: (
    input: CreateWorkspaceSlackRuleInput,
  ) => Promise<WorkspaceAutomationWriteResult>;
  readonly slackConnections: SlackConnectionsPanel;
  readonly integrationsHref?: string;
  readonly onSetEnabled: (
    rule: WorkspaceWideRuleDto,
    enabled: boolean,
  ) => Promise<WorkspaceAutomationWriteResult>;
  readonly openRuleId: string | null;
  readonly onOpenRuns: (ruleId: string | null) => void;
  readonly runs: RuleRunsPanel;
  readonly billingHref?: string;
  /** How many rules hold a place in the plan and how many it allows (UC-AUT-M03); absent while unknown or unlimited. */
  readonly planLimit?: { readonly used: number; readonly limit: number };
  /** The pause-all switch (UC-AUT-N06): absent where the host does not offer it. */
  readonly pause?: PausePanel;
}

/** The pause-all switch as the page reads it, and the call that changes it. */
export interface PausePanel {
  readonly status: "loading" | "error" | "ready";
  readonly paused: boolean;
  readonly pausedAt: string | null;
  readonly onSetPaused: (
    paused: boolean,
  ) => Promise<WorkspaceAutomationWriteResult>;
}

/**
 * The workspace Automation page (Owner and Admin): the rules of every board and the rules of no board, filtered by board
 * and status, a rule of the whole workspace that calls an n8n webhook, each rule's switch and its run history.
 */
export function WorkspaceAutomationsPage(props: WorkspaceAutomationsPageProps) {
  const { copy, state } = props;
  const t = copy.page;
  const [creating, setCreating] = useState(false);
  const [board, setBoard] = useState(ALL);
  const [status, setStatus] = useState(ALL);
  const [feedback, setFeedback] =
    useState<WorkspaceAutomationWriteResult | null>(null);
  const [created, setCreated] = useState(false);
  const [confirmingPause, setConfirmingPause] = useState(false);
  const [switching, setSwitching] = useState(false);
  const [pauseFailure, setPauseFailure] = useState<
    "conflict" | "failed" | "forbidden" | null
  >(null);

  const setPaused = async (paused: boolean) => {
    if (!props.pause) return;
    setSwitching(true);
    const result = await props.pause.onSetPaused(paused);
    setSwitching(false);
    if (result.ok) {
      setConfirmingPause(false);
      setPauseFailure(null);
      return;
    }
    setPauseFailure(
      result.reason === "conflict"
        ? "conflict"
        : result.reason === "forbidden"
          ? "forbidden"
          : "failed",
    );
  };

  const boardNames = useMemo(
    () => new Map(props.boards.map((entry) => [entry.id, entry.name])),
    [props.boards],
  );
  const visible = props.rules.filter(
    (rule) =>
      (board === ALL ||
        (board === WORKSPACE
          ? rule.boardId === null
          : rule.boardId === board)) &&
      (status === ALL || (status === "on" ? rule.enabled : !rule.enabled)),
  );
  const show = (result: WorkspaceAutomationWriteResult) => {
    setCreated(false);
    setFeedback(result.ok ? null : result);
  };

  if (state === "forbidden")
    return (
      <section aria-labelledby="wsa-title" className="flex flex-col gap-3">
        <h2 id="wsa-title" className="m-0 text-list-title">
          {t.title}
        </h2>
        <Callout icon={TriangleAlert} role="alert" tone="warning">
          <span className="flex flex-col gap-1">
            <b className="font-semibold">{t.forbidden.title}</b>
            <span>{t.forbidden.body}</span>
          </span>
        </Callout>
      </section>
    );

  return (
    <section aria-labelledby="wsa-title" className="flex flex-col gap-3.5">
      <header className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex max-w-[640px] flex-col gap-1">
          <h2 id="wsa-title" className="m-0 text-list-title">
            {t.title}
          </h2>
          <p className="m-0 text-item-small text-meta-foreground">{t.intro}</p>
        </div>
        {state === "ready" ? (
          <div className="flex flex-wrap items-center gap-2">
            {props.pause?.status === "ready" && !props.pause.paused ? (
              <button
                type="button"
                aria-expanded={confirmingPause}
                onClick={() => setConfirmingPause((open) => !open)}
                className={BUTTON_CLASS.outline}
              >
                {t.pause.open}
              </button>
            ) : null}
            <button
              type="button"
              aria-expanded={creating}
              onClick={() => {
                setCreating((open) => !open);
                setCreated(false);
              }}
              className={BUTTON_CLASS.primary}
            >
              {t.create}
            </button>
          </div>
        ) : null}
      </header>
      {state === "ready" && props.pause?.status === "ready" ? (
        props.pause.paused ? (
          <Callout
            icon={TriangleAlert}
            tone="warning"
            role="status"
            className="items-start"
          >
            <span className="flex min-w-0 flex-1 flex-col gap-1.5">
              <b className="font-semibold">{t.pause.bannerTitle}</b>
              <span>{t.pause.bannerBody}</span>
              {props.pause.pausedAt ? (
                <span>
                  {fillCopy(t.pause.since, {
                    since: new Date(props.pause.pausedAt).toLocaleString(),
                  })}
                </span>
              ) : null}
              <span>
                <button
                  type="button"
                  disabled={switching}
                  onClick={() => void setPaused(false)}
                  className={BUTTON_CLASS.primary}
                >
                  {switching ? t.pause.resuming : t.pause.resume}
                </button>
              </span>
            </span>
          </Callout>
        ) : confirmingPause ? (
          <Callout icon={TriangleAlert} tone="warning" className="items-start">
            <span className="flex min-w-0 flex-1 flex-col gap-1.5">
              <b className="font-semibold">{t.pause.confirmTitle}</b>
              <span>{t.pause.confirmBody}</span>
              <span className="flex items-center gap-2">
                <button
                  type="button"
                  disabled={switching}
                  onClick={() => void setPaused(true)}
                  className={BUTTON_CLASS.primary}
                >
                  {switching ? t.pause.pausing : t.pause.confirm}
                </button>
                <button
                  type="button"
                  disabled={switching}
                  onClick={() => setConfirmingPause(false)}
                  className={BUTTON_CLASS.outline}
                >
                  {t.pause.cancel}
                </button>
              </span>
            </span>
          </Callout>
        ) : null
      ) : null}
      {state === "ready" &&
      props.planLimit &&
      props.planLimit.used > props.planLimit.limit ? (
        <Callout
          icon={TriangleAlert}
          tone="warning"
          role="status"
          className="items-start"
        >
          <span className="flex min-w-0 flex-1 flex-col gap-1">
            <b className="font-semibold">
              {fillCopy(t.overLimit.title, {
                used: String(props.planLimit.used),
                limit: String(props.planLimit.limit),
              })}
            </b>
            <span>
              {fillCopy(t.overLimit.body, {
                limit: String(props.planLimit.limit),
              })}
            </span>
            {props.billingHref ? (
              <a
                href={props.billingHref}
                className="w-fit font-semibold underline max-md:inline-flex max-md:min-h-touch max-md:items-center"
              >
                {copy.feedback.upgrade}
              </a>
            ) : null}
          </span>
        </Callout>
      ) : null}
      {pauseFailure ? (
        <p role="alert" className="m-0 text-item-small text-danger-text">
          {t.pause[pauseFailure]}
        </p>
      ) : null}
      {creating ? (
        <NewRuleForm
          copy={copy}
          onCancel={() => setCreating(false)}
          onCreate={props.onCreate}
          onCreateSlack={props.onCreateSlack}
          providerEvents={props.providerEvents ?? []}
          slackConnections={props.slackConnections}
          {...(props.integrationsHref
            ? { integrationsHref: props.integrationsHref }
            : {})}
          onCreated={() => {
            setCreating(false);
            setFeedback(null);
            setCreated(true);
          }}
        />
      ) : null}
      {created ? (
        <p role="status" className="m-0 text-item-small text-meta-foreground">
          {t.form.created}
        </p>
      ) : null}
      {feedback ? (
        <Feedback
          result={feedback}
          copy={copy}
          {...(props.billingHref ? { billingHref: props.billingHref } : {})}
          className="m-0"
        />
      ) : null}
      {state === "loading" ? (
        <div
          role="status"
          aria-label={t.loading}
          className="flex flex-col gap-2"
        >
          <Skeleton className="h-16 rounded-[10px]" />
          <Skeleton className="h-16 rounded-[10px]" />
        </div>
      ) : state === "error" ? (
        <div role="alert" className="flex flex-col items-start gap-2">
          <p className="m-0 text-item-small text-danger-text">{t.error}</p>
          <button
            type="button"
            onClick={props.onReload}
            className={BUTTON_CLASS.outline}
          >
            {t.retry}
          </button>
        </div>
      ) : (
        <>
          <div className="flex flex-wrap items-end gap-3">
            <Filter
              label={t.boardFilter}
              value={board}
              onChange={setBoard}
              options={[
                [ALL, t.allBoards],
                [WORKSPACE, t.wholeWorkspace],
                ...props.boards.map((entry): [string, string] => [
                  entry.id,
                  entry.name,
                ]),
              ]}
            />
            <Filter
              label={t.statusFilter}
              value={status}
              onChange={setStatus}
              options={[
                [ALL, t.anyStatus],
                ["on", t.on],
                ["off", t.off],
              ]}
            />
          </div>
          {props.rules.length === 0 ? (
            <p className="m-0 text-item-small text-meta-foreground">
              {t.empty}
            </p>
          ) : visible.length === 0 ? (
            <p className="m-0 text-item-small text-meta-foreground">
              {t.noMatch}
            </p>
          ) : (
            <ul
              aria-label={t.title}
              className="m-0 flex list-none flex-col gap-2 p-0"
            >
              {visible.map((rule) => (
                <RuleRow
                  key={rule.id}
                  rule={rule}
                  copy={copy}
                  scope={
                    rule.boardId
                      ? (boardNames.get(rule.boardId) ?? rule.boardId)
                      : t.scopeWorkspace
                  }
                  open={props.openRuleId === rule.id}
                  onOpenRuns={props.onOpenRuns}
                  onSetEnabled={props.onSetEnabled}
                  runs={props.runs}
                  onResult={show}
                />
              ))}
            </ul>
          )}
        </>
      )}
    </section>
  );
}

function Filter({
  label,
  value,
  onChange,
  options,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: readonly (readonly [string, string])[];
}) {
  const id = useId();
  return (
    <div className="flex w-[220px] flex-col gap-1">
      <label htmlFor={id} className="text-crumb text-meta-foreground">
        {label}
      </label>
      <Select value={value} onValueChange={onChange}>
        <SelectTrigger id={id} className="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          {options.map(([key, name]) => (
            <SelectItem key={key} value={key}>
              {name}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </div>
  );
}

function ruleSentence(rule: WorkspaceWideRuleDto, copy: WorkspaceRulesCopy) {
  const t = copy.page;
  const triggers: Readonly<Record<string, string>> = t.triggers;
  const types: Readonly<Record<string, string>> = copy.form.actionTypes;
  const action = rule.webhookPath
    ? fillCopy(t.actionWebhook, { path: rule.webhookPath })
    : rule.slackChannel
      ? fillCopy(t.actionSlack, { channel: rule.slackChannel })
      : rule.actionTypes.map((type) => types[type] ?? type).join(", ");
  return fillCopy(t.sentence, {
    trigger: triggers[rule.trigger] ?? t.otherTrigger,
    action,
  });
}

function RuleRow({
  rule,
  copy,
  scope,
  open,
  onOpenRuns,
  onSetEnabled,
  runs,
  onResult,
}: {
  rule: WorkspaceWideRuleDto;
  copy: WorkspaceRulesCopy;
  scope: string;
  open: boolean;
  onOpenRuns: (ruleId: string | null) => void;
  onSetEnabled: WorkspaceAutomationsPageProps["onSetEnabled"];
  runs: RuleRunsPanel;
  onResult: (result: WorkspaceAutomationWriteResult) => void;
}) {
  const [busy, setBusy] = useState(false);
  const sentenceId = useId();
  return (
    <li
      aria-labelledby={`${sentenceId}-n`}
      className="rounded-[10px] border border-line bg-popover px-3.5 py-3"
    >
      <div className="flex items-start gap-3">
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
            {ruleSentence(rule, copy)}
          </p>
          <p className="mt-1 mb-0 flex flex-wrap items-center gap-1.5 text-crumb text-meta-foreground">
            <Tag_ tone="neutral">{scope}</Tag_>
            <span>{fillCopy(copy.version, { version: rule.version })}</span>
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
            setBusy(true);
            void onSetEnabled(rule, next)
              .then(onResult)
              .finally(() => setBusy(false));
          }}
        />
      </div>
      <div className="mt-2 flex flex-wrap items-center gap-1">
        <button
          type="button"
          aria-expanded={open}
          onClick={() => onOpenRuns(open ? null : rule.id)}
          className={BUTTON_CLASS.ghostBrand}
        >
          {open ? copy.history.hide : copy.history.show}
        </button>
      </div>
      {open ? (
        <RuleRuns
          panel={runs}
          copy={copy}
          ruleId={rule.id}
          ruleEnabled={rule.enabled}
          onResult={onResult}
        />
      ) : null}
    </li>
  );
}

function NewRuleForm({
  copy,
  onCancel,
  onCreate,
  onCreateSlack,
  slackConnections,
  integrationsHref,
  providerEvents,
  onCreated,
}: {
  providerEvents: readonly ProviderEventSource[];
  copy: WorkspaceRulesCopy;
  onCancel: () => void;
  onCreate: WorkspaceAutomationsPageProps["onCreate"];
  onCreateSlack: WorkspaceAutomationsPageProps["onCreateSlack"];
  slackConnections: SlackConnectionsPanel;
  integrationsHref?: string;
  onCreated: () => void;
}) {
  const t = copy.page;
  const providerEventLabels: Readonly<Record<string, string>> =
    t.providerEvents;
  const id = useId();
  const [name, setName] = useState("");
  // "ItemCreated", "ItemAssigned", or "<repository id> <event>" for a provider event.
  const [choice, setChoice] = useState("ItemCreated");
  const [kind, setKind] = useState<RuleAction>("webhook");
  const [path, setPath] = useState("");
  const [connectionId, setConnectionId] = useState("");
  const [channel, setChannel] = useState("");
  const [text, setText] = useState("");
  const [tried, setTried] = useState(false);
  const [busy, setBusy] = useState(false);
  const [refused, setRefused] = useState<WorkspaceAutomationWriteResult | null>(
    null,
  );
  const nameMissing = name.trim() === "";
  const pathBad = !WEBHOOK_PATH.test(path.trim());
  const connectionMissing = connectionId === "";
  const channelBad = !SLACK_CHANNEL.test(channel.trim());
  const textMissing = text.trim() === "";
  const textTooLong = text.length > SLACK_MESSAGE_MAX_LENGTH;
  // A server rejection tied to one part of the form is told beside it, keeping what was typed.
  const invalidArea =
    refused && !refused.ok && refused.reason === "invalid"
      ? refused.invalidArea
      : undefined;
  const connectionRefusal =
    invalidArea === "slack-not-found"
      ? t.form.slackNotFound
      : invalidArea === "slack-not-active"
        ? t.form.slackNotActive
        : invalidArea === "slack-expired"
          ? t.form.slackExpired
          : invalidArea === "slack-not-granted"
            ? t.form.slackNotGranted
            : undefined;
  const submit = (event: FormEvent) => {
    event.preventDefault();
    setTried(true);
    if (nameMissing) return;
    const [first = "", chosenEvent] = choice.split(" ");
    const trigger: WorkspaceWideTrigger = chosenEvent
      ? "ProviderEvent"
      : (first as WorkspaceWideTrigger);
    const provider = chosenEvent
      ? { providerEvent: { repositoryId: first, event: chosenEvent } }
      : {};
    const write =
      kind === "webhook"
        ? pathBad
          ? null
          : onCreate({
              name: name.trim(),
              trigger,
              ...provider,
              webhookPath: path.trim(),
            })
        : connectionMissing || channelBad || textMissing || textTooLong
          ? null
          : onCreateSlack({
              name: name.trim(),
              trigger,
              ...provider,
              connectionId,
              channel: channel.trim(),
              text,
            });
    if (!write) return;
    setBusy(true);
    setRefused(null);
    void write
      .then((result) => {
        if (result.ok) onCreated();
        else setRefused(result);
      })
      .finally(() => setBusy(false));
  };
  return (
    <form
      aria-label={t.form.title}
      noValidate
      onSubmit={submit}
      className="flex flex-col gap-3 rounded-[10px] border border-line bg-popover px-3.5 py-3"
    >
      <h3 className="m-0 text-item-ui font-semibold">{t.form.title}</h3>
      <FormGroup
        label={t.form.name}
        htmlFor={`${id}-name`}
        error={
          (tried && nameMissing) || invalidArea === "name"
            ? t.form.nameRequired
            : undefined
        }
      >
        <input
          id={`${id}-name`}
          value={name}
          maxLength={160}
          aria-invalid={(tried && nameMissing) || invalidArea === "name"}
          onChange={(event) => setName(event.target.value)}
          className={INPUT_CLASS}
        />
      </FormGroup>
      <FormGroup label={t.form.trigger} htmlFor={`${id}-trigger`}>
        <Select value={choice} onValueChange={setChoice}>
          <SelectTrigger id={`${id}-trigger`} className="w-full">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {TRIGGERS.map((key) => (
              <SelectItem key={key} value={key}>
                {t.triggers[key]}
              </SelectItem>
            ))}
            {providerEvents.flatMap((source) =>
              source.events.map((event) => (
                <SelectItem
                  key={`${source.repositoryId} ${event}`}
                  value={`${source.repositoryId} ${event}`}
                >
                  {fillCopy(t.providerEvent, {
                    repository: source.repository,
                    event: providerEventLabels[event] ?? event,
                  })}
                </SelectItem>
              )),
            )}
          </SelectContent>
        </Select>
      </FormGroup>
      <FormGroup label={t.form.action} htmlFor={`${id}-action`}>
        <Select
          value={kind}
          onValueChange={(value) => {
            setKind(value as RuleAction);
            setRefused(null);
          }}
        >
          <SelectTrigger id={`${id}-action`} className="w-full">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="webhook">{t.form.actionWebhook}</SelectItem>
            <SelectItem value="slack">{t.form.actionSlack}</SelectItem>
          </SelectContent>
        </Select>
      </FormGroup>
      {kind === "webhook" ? (
        <FormGroup
          label={t.form.webhookPath}
          htmlFor={`${id}-path`}
          hint={t.form.webhookHint}
          error={
            (tried && pathBad) ||
            invalidArea === "actions" ||
            invalidArea === "secret"
              ? invalidArea === "secret"
                ? copy.form.errors.secret
                : t.form.pathInvalid
              : undefined
          }
        >
          <input
            id={`${id}-path`}
            value={path}
            autoComplete="off"
            aria-invalid={(tried && pathBad) || invalidArea === "actions"}
            onChange={(event) => setPath(event.target.value)}
            className={INPUT_CLASS}
          />
        </FormGroup>
      ) : (
        <>
          <FormGroup
            label={t.form.slackConnection}
            htmlFor={`${id}-connection`}
            error={
              connectionRefusal ??
              (tried && connectionMissing && slackConnections.data.length > 0
                ? t.form.connectionRequired
                : undefined)
            }
          >
            {slackConnections.status === "loading" ? (
              <p
                role="status"
                className="m-0 text-item-small text-meta-foreground"
              >
                {t.form.connectionsLoading}
              </p>
            ) : slackConnections.status === "error" ? (
              <p role="alert" className="m-0 text-item-small text-danger-text">
                {t.form.connectionsError}
              </p>
            ) : slackConnections.data.length === 0 ? (
              <p className="m-0 flex flex-wrap items-center gap-x-2 text-item-small text-meta-foreground">
                <span>{t.form.noConnection}</span>
                {integrationsHref ? (
                  <a
                    href={integrationsHref}
                    className="font-semibold underline"
                  >
                    {t.form.openIntegrations}
                  </a>
                ) : null}
              </p>
            ) : (
              <Select value={connectionId} onValueChange={setConnectionId}>
                <SelectTrigger
                  id={`${id}-connection`}
                  className="w-full"
                  aria-invalid={Boolean(connectionRefusal)}
                >
                  <SelectValue placeholder={t.form.chooseConnection} />
                </SelectTrigger>
                <SelectContent>
                  {slackConnections.data.map((connection) => (
                    <SelectItem key={connection.id} value={connection.id}>
                      {connection.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          </FormGroup>
          <FormGroup
            label={t.form.slackChannel}
            htmlFor={`${id}-channel`}
            hint={t.form.slackChannelHint}
            error={
              tried && channelBad
                ? t.form.slackChannelInvalid
                : invalidArea === "slack-message"
                  ? t.form.slackMessageRefused
                  : undefined
            }
          >
            <input
              id={`${id}-channel`}
              value={channel}
              autoComplete="off"
              aria-invalid={
                (tried && channelBad) || invalidArea === "slack-message"
              }
              onChange={(event) => setChannel(event.target.value)}
              className={INPUT_CLASS}
            />
          </FormGroup>
          <FormGroup
            label={t.form.slackText}
            htmlFor={`${id}-text`}
            hint={t.form.slackTextHint}
            error={
              tried && textMissing
                ? t.form.slackTextRequired
                : textTooLong
                  ? fillCopy(t.form.slackTextTooLong, {
                      max: SLACK_MESSAGE_MAX_LENGTH,
                    })
                  : invalidArea === "secret"
                    ? copy.form.errors.secret
                    : undefined
            }
          >
            <textarea
              id={`${id}-text`}
              value={text}
              rows={3}
              aria-invalid={(tried && textMissing) || textTooLong}
              onChange={(event) => setText(event.target.value)}
              className={TEXTAREA_CLASS}
            />
          </FormGroup>
        </>
      )}
      {refused && !refused.ok && !invalidArea ? (
        <Feedback result={refused} copy={copy} className="m-0" />
      ) : null}
      <div className="flex items-center gap-2">
        <button type="submit" disabled={busy} className={BUTTON_CLASS.primary}>
          {busy ? t.form.saving : t.form.submit}
        </button>
        <button
          type="button"
          onClick={onCancel}
          className={BUTTON_CLASS.outline}
        >
          {t.form.cancel}
        </button>
      </div>
    </form>
  );
}
