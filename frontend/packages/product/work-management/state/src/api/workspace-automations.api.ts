import type { NotrelixClient, OperationResponse } from "@notrelix/contracts";
import type {
  AutomationActionInput,
  AutomationScheduleInput,
  AutomationFieldValueType,
  AutomationConditionInput,
  AutomationConditionMatch,
  AutomationConditionTest,
  CreateWorkspaceAutomationInput,
  CreateWorkspaceSlackRuleInput,
  CreateWorkspaceWebhookRuleInput,
  WorkspaceAutomationSwitchDto,
  WorkspaceSlackConnectionDto,
  WorkspaceWideRuleDto,
  WorkspaceAutomationCheckItem,
  WorkspaceAutomationDefinition,
  WorkspaceAutomationRuleDto,
  WorkspaceAutomationRunDto,
  WorkspaceAutomationRunStatus,
  ManualAutomationRule,
  ManualAutomationRun,
  WorkspaceAutomationTestStep,
} from "@notrelix/work-management-core";

type RuleRow = NonNullable<OperationResponse<"Automation.Rules.List">>[number];
type ActionRow = NonNullable<RuleRow["actions"]>[number];
type ConnectionsBody = NonNullable<
  OperationResponse<"Integrations.Connections.List">
>;
type SwitchBody = NonNullable<OperationResponse<"Automation.Switch.Get">>;
type CheckBody = NonNullable<OperationResponse<"Automation.Rules.Check">>;
type TestBody = NonNullable<OperationResponse<"Automation.Rules.Test">>;
type RunRow = NonNullable<
  OperationResponse<"Automation.Executions.List">
>[number];

const STATUS_BY_NAME: Readonly<
  Record<NonNullable<RunRow["status"]>, WorkspaceAutomationRunStatus>
> = {
  Queued: "queued",
  Running: "running",
  Succeeded: "succeeded",
  Failed: "failed",
  Cancelled: "cancelled",
  Skipped: "skipped",
};

/** The contract documents the status as its name, which is what the API sends. */
function runStatus(raw: RunRow["status"]): WorkspaceAutomationRunStatus {
  return (raw && STATUS_BY_NAME[raw]) || "queued";
}

function parse(json: string | null | undefined): unknown {
  if (!json) return null;
  try {
    return JSON.parse(json);
  } catch {
    return null;
  }
}

function text(value: unknown): string | null {
  return typeof value === "string" && value !== "" ? value : null;
}

/** The group a trigger filters on: the saved trigger's own JSON text. */
function triggerGroup(configuration: string | null | undefined): string | null {
  const root = parse(configuration) as {
    Trigger?: { Configuration?: string | null };
  } | null;
  const trigger = parse(root?.Trigger?.Configuration) as {
    groupId?: unknown;
  } | null;
  return text(trigger?.groupId);
}

/** The schedule of a ScheduleTrigger rule: the saved trigger's own JSON text, as the editor sent it. */
function triggerSchedule(
  triggerType: string | null | undefined,
  configuration: string | null | undefined,
): AutomationScheduleInput | null {
  if (triggerType !== "ScheduleTrigger") return null;
  const root = parse(configuration) as {
    Trigger?: { Configuration?: string | null };
  } | null;
  const saved = parse(root?.Trigger?.Configuration) as Record<
    string,
    unknown
  > | null;
  const time = text(saved?.time);
  const timeZone = text(saved?.timeZone);
  if (!time || !timeZone) return null;
  return {
    repeat: saved?.repeat === "weekly" ? "weekly" : "daily",
    time,
    timeZone,
    days: Array.isArray(saved?.days)
      ? saved.days.filter((day): day is number => typeof day === "number")
      : [],
    missed: saved?.missed === "skip" ? "skip" : "catch-up",
  };
}

function toAction(row: ActionRow): AutomationActionInput | null {
  const config = (parse(row.configuration) ?? {}) as Record<string, unknown>;
  switch (row.type) {
    case "MoveItem":
      return text(config.targetGroupId)
        ? { type: "MoveItem", groupId: text(config.targetGroupId)! }
        : null;
    case "ChangeStatus":
      return text(config.optionId)
        ? { type: "ChangeStatus", optionId: text(config.optionId)! }
        : null;
    case "AssignPerson":
      return text(config.userId)
        ? { type: "AssignPerson", userId: text(config.userId)! }
        : null;
    case "UpdateField":
      return text(config.fieldId)
        ? {
            type: "UpdateField",
            fieldId: text(config.fieldId)!,
            ...storedValue(config.value),
          }
        : null;
    case "NotifyMember":
      return text(config.userId)
        ? {
            type: "NotifyMember",
            userId: text(config.userId)!,
            message: text(config.message) ?? "",
          }
        : null;
    case "SendEmail":
      return text(config.userId)
        ? {
            type: "SendEmail",
            userId: text(config.userId)!,
            subject: text(config.subject) ?? "",
            body: text(config.body) ?? "",
          }
        : null;
    default:
      return null;
  }
}

/** The editor's value and kind of a stored Set-field value: the JSON kind tells which field type wrote it. */
function storedValue(value: unknown): {
  value: string;
  valueType: AutomationFieldValueType;
} {
  if (typeof value === "number")
    return { value: String(value), valueType: "number" };
  if (typeof value === "boolean")
    return { value: String(value), valueType: "checkbox" };
  const textValue = value == null ? "" : String(value);
  if (/^\d{4}-\d{2}-\d{2}T/.test(textValue))
    return { value: textValue.slice(0, 10), valueType: "date" };
  return { value: textValue, valueType: "text" };
}

type ConditionRowWire = Record<string, unknown>;

function toTest(row: ConditionRowWire): AutomationConditionTest | null {
  if (row.type === "group" && text(row.groupId))
    return { type: "group", groupId: text(row.groupId)! };
  if (row.type === "status" && text(row.optionId))
    return { type: "status", optionId: text(row.optionId)! };
  if (row.type === "field" && text(row.fieldId))
    return {
      type: "field",
      fieldId: text(row.fieldId)!,
      value: row.value == null ? "" : String(row.value),
      valueType: typeof row.value === "number" ? "number" : "text",
    };
  if (row.type === "actor" && text(row.userId))
    return { type: "actor", userId: text(row.userId)! };
  if (row.type === "team" && text(row.teamId))
    return { type: "team", teamId: text(row.teamId)! };
  if (row.type === "elapsed")
    return {
      type: "elapsed",
      since: row.since === "due" ? "due" : "created",
      days: String(row.days ?? 0),
    };
  return null;
}

/** The stored tree: `{all: [...]}` or `{any: [...]}`, where an entry is a test or one nested group. */
function toConditions(json: string | null | undefined): {
  conditions: AutomationConditionInput[];
  conditionsMatch?: AutomationConditionMatch;
} {
  const root = (parse(json) ?? {}) as ConditionRowWire;
  const conditions: AutomationConditionInput[] = [];
  const match = Array.isArray(root.any) ? "any" : "all";
  for (const row of (root[match] ?? []) as ConditionRowWire[]) {
    const inner = Array.isArray(row.any) ? "any" : "all";
    if (Array.isArray(row[inner]))
      conditions.push({
        type: "set",
        match: inner,
        conditions: (row[inner] as ConditionRowWire[])
          .map(toTest)
          .filter((test): test is AutomationConditionTest => test !== null),
      });
    else {
      const test = toTest(row);
      if (test) conditions.push(test);
    }
  }
  return match === "any"
    ? { conditions, conditionsMatch: match }
    : { conditions };
}

function toRule(row: RuleRow): WorkspaceAutomationRuleDto {
  return {
    id: row.id ?? "",
    name: row.name ?? "",
    trigger: row.triggerType ?? "",
    actions: (row.actions ?? [])
      .map(toAction)
      .filter((action): action is AutomationActionInput => action !== null),
    ...toConditions(row.conditions),
    boardId: row.boardId ?? null,
    triggerGroupId: triggerGroup(row.configuration),
    schedule: triggerSchedule(row.triggerType, row.configuration),
    enabled: row.isEnabled === true,
    disabledReason: row.disabledReason ?? null,
    version: row.version ?? 1,
    createdAt: row.createdAt ?? "",
    changedAt: row.updatedAt ?? null,
    executorUserId: row.executorUserId ?? null,
    invalidCode: row.invalidCode ?? null,
  };
}

function toWideRule(row: RuleRow): WorkspaceWideRuleDto {
  const actions = row.actions ?? [];
  const webhook = actions.find((action) => action.type === "Webhook");
  const config = (parse(webhook?.configuration) ?? {}) as Record<
    string,
    unknown
  >;
  const slack = actions.find((action) => action.type === "SlackMessage");
  const slackConfig = (parse(slack?.configuration) ?? {}) as Record<
    string,
    unknown
  >;
  return {
    id: row.id ?? "",
    name: row.name ?? "",
    trigger: row.triggerType ?? "",
    actionTypes: actions.map((action) => action.type ?? ""),
    webhookPath: text(config.webhookPath),
    slackChannel: text(slackConfig.channel),
    boardId: row.boardId ?? null,
    enabled: row.isEnabled === true,
    disabledReason: row.disabledReason ?? null,
    version: row.version ?? 1,
    invalidCode: row.invalidCode ?? null,
  };
}

/** The value a field's type stores (see `AutomationFieldValueType`): a typed value, never a guess from its look. */
export function fieldValue(
  value: string,
  valueType: AutomationFieldValueType,
): unknown {
  switch (valueType) {
    case "number":
      return Number(value.trim());
    case "checkbox":
      return value === "true";
    case "date":
      return `${value.slice(0, 10)}T00:00:00Z`;
    case "text":
      return value;
  }
}

function actionBody(action: AutomationActionInput) {
  switch (action.type) {
    case "MoveItem":
      return {
        type: action.type,
        configuration: json({ targetGroupId: action.groupId }),
      };
    case "ChangeStatus":
      return {
        type: action.type,
        configuration: json({ optionId: action.optionId }),
      };
    case "AssignPerson":
      return {
        type: action.type,
        configuration: json({ userId: action.userId }),
      };
    case "UpdateField":
      return {
        type: action.type,
        configuration: json({
          fieldId: action.fieldId,
          value: fieldValue(action.value, action.valueType),
        }),
      };
    case "NotifyMember":
      return {
        type: action.type,
        configuration: json({
          userId: action.userId,
          ...(action.message.trim() ? { message: action.message.trim() } : {}),
        }),
      };
    case "SendEmail":
      return {
        type: action.type,
        configuration: json({
          userId: action.userId,
          subject: action.subject.trim(),
          ...(action.body.trim() ? { body: action.body.trim() } : {}),
        }),
      };
  }
}

const json = (value: unknown) => JSON.stringify(value);

function testBody(condition: AutomationConditionTest): object {
  switch (condition.type) {
    case "group":
      return { type: "group", groupId: condition.groupId };
    case "status":
      return { type: "status", optionId: condition.optionId };
    case "field":
      return {
        type: "field",
        fieldId: condition.fieldId,
        value: fieldValue(condition.value, condition.valueType),
      };
    case "actor":
      return { type: "actor", userId: condition.userId };
    case "team":
      return { type: "team", teamId: condition.teamId };
    case "elapsed":
      return {
        type: "elapsed",
        since: condition.since,
        days: Number(condition.days),
      };
  }
}

function conditionsBody(
  conditions: readonly AutomationConditionInput[],
  match: AutomationConditionMatch = "all",
): string | undefined {
  if (conditions.length === 0) return undefined;
  return json({
    [match]: conditions.map((condition) =>
      condition.type === "set"
        ? { [condition.match]: condition.conditions.map(testBody) }
        : testBody(condition),
    ),
  });
}

/** The trigger's own configuration: a schedule (a weekly one names its days), a group filter, or none. */
function triggerBody(definition: WorkspaceAutomationDefinition): unknown {
  const { schedule } = definition;
  if (definition.trigger === "ScheduleTrigger" && schedule)
    return {
      repeat: schedule.repeat,
      time: schedule.time,
      timeZone: schedule.timeZone,
      ...(schedule.repeat === "weekly" ? { days: schedule.days } : {}),
      missed: schedule.missed,
    };
  return definition.triggerGroupId
    ? { groupId: definition.triggerGroupId }
    : {};
}

function definitionBody(definition: WorkspaceAutomationDefinition) {
  return {
    name: definition.name,
    triggerEvent: definition.trigger,
    triggerConfiguration: json(triggerBody(definition)),
    conditions: conditionsBody(
      definition.conditions,
      definition.conditionsMatch,
    ),
    actions: definition.actions.map(actionBody),
  };
}

/** The rules of a workspace and their runs, over the Automation routes. */
function toSwitch(body: SwitchBody): WorkspaceAutomationSwitchDto {
  return {
    paused: body.paused === true,
    version: body.version ?? 0,
    pausedAt: body.pausedAt ?? null,
  };
}

export function createWorkspaceAutomationsApi(client: NotrelixClient) {
  const { api } = client;
  const quiet = { skipGlobalErrorToast: true } as const;
  const base = (workspaceId: string) =>
    `/workspaces/${encodeURIComponent(workspaceId)}/automations`;
  const claim = (boardId: string) => `boardId=${encodeURIComponent(boardId)}`;
  return {
    /** The workspace's active teams, for the "person is in a team" condition. */
    async listTeams(
      workspaceId: string,
    ): Promise<{ id: string; name: string }[]> {
      const page = await api.get<{
        items?: { id?: string; name?: string; status?: string }[];
      }>(
        `/workspaces/${encodeURIComponent(workspaceId)}/teams?limit=200`,
        quiet,
      );
      return (page?.items ?? [])
        .filter((team) => team.id && team.status !== "Archived")
        .map((team) => ({ id: team.id!, name: team.name ?? "" }));
    },
    /** The rules of one board (the caller manages that board). */
    async list(
      workspaceId: string,
      boardId: string,
    ): Promise<WorkspaceAutomationRuleDto[]> {
      const rows = await api.get<RuleRow[]>(
        `${base(workspaceId)}?${claim(boardId)}`,
        quiet,
      );
      return rows.map(toRule);
    },
    /** The rules of every board and the rules of no board, for the workspace Automation page (Owner and Admin). */
    async listAll(workspaceId: string): Promise<WorkspaceWideRuleDto[]> {
      const rows = await api.get<RuleRow[]>(base(workspaceId), quiet);
      return rows.map(toWideRule);
    },
    /**
     * A rule of the whole workspace that calls an n8n webhook: no board, so the path is the one configuration its trigger
     * and its action read. It is made off; turning it on needs the same two permissions.
     */
    createWebhookRule(
      workspaceId: string,
      input: CreateWorkspaceWebhookRuleInput,
    ): Promise<string> {
      return api.post<string>(
        base(workspaceId),
        {
          name: input.name,
          triggerEvent: input.trigger,
          ...(input.providerEvent
            ? { triggerConfiguration: json(input.providerEvent) }
            : {}),
          actions: [
            {
              type: "Webhook",
              configuration: json({ webhookPath: input.webhookPath }),
            },
          ],
        },
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    /**
     * A rule of the whole workspace that posts one Slack message: the connection's identity (never a token), the
     * channel and the text. It is made off; the server refuses a connection that is not Slack, not Active or not granted.
     */
    createSlackRule(
      workspaceId: string,
      input: CreateWorkspaceSlackRuleInput,
    ): Promise<string> {
      return api.post<string>(
        base(workspaceId),
        {
          name: input.name,
          triggerEvent: input.trigger,
          ...(input.providerEvent
            ? { triggerConfiguration: json(input.providerEvent) }
            : {}),
          actions: [
            {
              type: "SlackMessage",
              configuration: json({
                connectionId: input.connectionId,
                channel: input.channel,
                text: input.text,
              }),
            },
          ],
        },
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    /** Whether all automation of the workspace is paused, with the version to quote when changing it. */
    async getSwitch(
      workspaceId: string,
    ): Promise<WorkspaceAutomationSwitchDto> {
      return toSwitch(
        await api.get<SwitchBody>(`${base(workspaceId)}/switch`, quiet),
      );
    },
    /** Pauses or resumes all automation; the version is the one the caller read, and a stale one is a 412. */
    async setSwitch(
      workspaceId: string,
      paused: boolean,
      expectedVersion: number,
    ): Promise<WorkspaceAutomationSwitchDto> {
      return toSwitch(
        await api.post<SwitchBody>(
          `${base(workspaceId)}/switch/${paused ? "pause" : "resume"}`,
          { expectedVersion },
          quiet,
        ),
      );
    },
    /** The Slack connections of the workspace that can post now (Owner and Admin read them). */
    async slackConnections(
      workspaceId: string,
    ): Promise<WorkspaceSlackConnectionDto[]> {
      const body = await api.get<ConnectionsBody>(
        `/workspaces/${encodeURIComponent(workspaceId)}/integrations`,
        quiet,
      );
      return (body.connections ?? [])
        .filter(
          (connection) =>
            connection.provider === "slack" && connection.status === "active",
        )
        .map((connection) => ({
          id: connection.id ?? "",
          name: connection.providerAccountName ?? "Slack",
        }));
    },
    /** The rules of one board deleted within the restore window (90 days), newest first. */
    async listDeleted(
      workspaceId: string,
      boardId: string,
    ): Promise<WorkspaceAutomationRuleDto[]> {
      const rows = await api.get<RuleRow[]>(
        `${base(workspaceId)}?${claim(boardId)}&deleted=true`,
        quiet,
      );
      return rows.map(toRule);
    },
    /** Brings a deleted rule back off: it never turns itself on. */
    restore(
      workspaceId: string,
      boardId: string,
      ruleId: string,
    ): Promise<void> {
      return api.post<void>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/restore?${claim(boardId)}`,
        undefined,
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    create(
      workspaceId: string,
      input: CreateWorkspaceAutomationInput,
    ): Promise<string> {
      return api.post<string>(
        base(workspaceId),
        { ...definitionBody(input), boardId: input.boardId },
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    /**
     * Edits the rule: the backend keeps the old version for runs already started. `expectedVersion` is the version
     * the editor was opened on; a rule that changed since answers 412 and nothing is saved.
     */
    update(
      workspaceId: string,
      boardId: string,
      ruleId: string,
      definition: WorkspaceAutomationDefinition,
      expectedVersion: number,
    ): Promise<void> {
      return api.put<void>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}`,
        { ...definitionBody(definition), boardId, expectedVersion },
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    remove(
      workspaceId: string,
      boardId: string,
      ruleId: string,
    ): Promise<void> {
      return api.delete<void>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}?${claim(boardId)}`,
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    setEnabled(
      workspaceId: string,
      boardId: string | null,
      ruleId: string,
      enabled: boolean,
      expectedVersion: number,
    ): Promise<void> {
      // The version the screen read: a rule edited since is refused (412) instead of switched.
      return api.patch<void>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/enabled`,
        { isEnabled: enabled, boardId, expectedVersion },
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    /**
     * Names the person the rule runs as: a new rule version. `expectedVersion` is the version the screen read; a rule
     * that changed since answers 412. The person must hold the permission every action needs, or the call is refused.
     */
    setRunner(
      workspaceId: string,
      boardId: string,
      ruleId: string,
      runnerUserId: string,
      expectedVersion: number,
    ): Promise<void> {
      return api.put<void>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/runner`,
        { runnerUserId, boardId, expectedVersion },
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    /** What would refuse turning the rule on, read without changing anything. */
    async check(
      workspaceId: string,
      boardId: string,
      ruleId: string,
    ): Promise<WorkspaceAutomationCheckItem[]> {
      const body = await api.get<CheckBody>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/check?${claim(boardId)}`,
        quiet,
      );
      return (body.items ?? []).map((item) => ({
        code: item.code ?? "",
        severity: item.severity === "warning" ? "warning" : "blocking",
        kind: item.kind ?? null,
        id: item.id ?? null,
        field: item.field ?? null,
      }));
    },
    /**
     * UC-AUT-G06: what the rule would do for a sample item, with nothing run and nothing written. A rule of no board
     * (`boardId` null) goes the workspace way and takes no item.
     */
    async testRun(
      workspaceId: string,
      boardId: string | null,
      ruleId: string,
      itemId: string | null,
    ): Promise<{
      outcome:
        | "would-run"
        | "conditions-not-met"
        | "conditions-unevaluable"
        | "blocked";
      problems: WorkspaceAutomationCheckItem[];
      steps: WorkspaceAutomationTestStep[];
    }> {
      const query = [
        itemId ? `itemId=${encodeURIComponent(itemId)}` : "",
        boardId ? claim(boardId) : "",
      ]
        .filter(Boolean)
        .join("&");
      const body = await api.get<TestBody>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/test${query ? `?${query}` : ""}`,
        quiet,
      );
      return {
        outcome:
          body.outcome === "would-run" ||
          body.outcome === "conditions-not-met" ||
          body.outcome === "conditions-unevaluable"
            ? body.outcome
            : "blocked",
        problems: (body.problems ?? []).map((item) => ({
          code: item.code ?? "",
          severity: item.severity === "warning" ? "warning" : "blocking",
          kind: item.kind ?? null,
          id: item.id ?? null,
          field: item.field ?? null,
        })),
        steps: (body.steps ?? []).map((step) => ({
          index: step.index ?? 0,
          type: step.type ?? "",
          outcome: step.outcome === "would-run" ? "would-run" : "not-run",
        })),
      };
    },
    /** Cancels a Queued run: it ends Cancelled and no action runs. A run that started or finished is refused (409). */
    cancelRun(
      workspaceId: string,
      boardId: string | null,
      ruleId: string,
      runId: string,
    ): Promise<void> {
      return api.post<void>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/executions/${encodeURIComponent(runId)}/cancel${boardId ? `?${claim(boardId)}` : ""}`,
        undefined,
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    /**
     * Reruns the failed step of a failed run as a new run linked to it (the original is never changed); answers the
     * new run's id. A rule without a board (`boardId` null) goes the workspace way.
     */
    rerunStep(
      workspaceId: string,
      boardId: string | null,
      ruleId: string,
      runId: string,
      stepIndex: number,
    ): Promise<string> {
      return api.post<string>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/executions/${encodeURIComponent(runId)}/steps/${stepIndex}/rerun${boardId ? `?${claim(boardId)}` : ""}`,
        undefined,
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
    },
    /** The active manual rules a person can run on one item (anyone who can edit the item may read them). */
    async listManual(
      workspaceId: string,
      boardId: string,
      itemId: string,
    ): Promise<ManualAutomationRule[]> {
      const rows = await api.get<
        NonNullable<OperationResponse<"Automation.Rules.ListManual">>
      >(
        `${base(workspaceId)}/manual/${encodeURIComponent(itemId)}?${claim(boardId)}`,
        quiet,
      );
      return rows.map((row) => ({ id: row.id ?? "", name: row.name ?? "" }));
    },
    /** Runs a manual rule on an item as the person who presses it; one press is one run (the key makes a retry one run). */
    async runManual(
      workspaceId: string,
      ruleId: string,
      itemId: string,
    ): Promise<ManualAutomationRun> {
      const row = await api.post<{
        executionId?: string;
        status?: string;
        reason?: string | null;
      }>(
        `${base(workspaceId)}/${encodeURIComponent(ruleId)}/run/${encodeURIComponent(itemId)}`,
        undefined,
        { idempotencyKey: crypto.randomUUID(), ...quiet },
      );
      return {
        executionId: row.executionId ?? "",
        status: runStatus(row.status as RunRow["status"]),
        reason: row.reason ?? null,
      };
    },
    async runs(
      boardId: string | null,
      ruleId: string,
    ): Promise<WorkspaceAutomationRunDto[]> {
      const rows = await api.get<RunRow[]>(
        `/automations/${encodeURIComponent(ruleId)}/executions?page=1&pageSize=20${boardId ? `&${claim(boardId)}` : ""}`,
        quiet,
      );
      return rows.map((row) => ({
        id: row.id ?? "",
        status: runStatus(row.status),
        attempts: row.attemptCount ?? 0,
        error: row.error ?? null,
        failureClass: row.failureClass ?? null,
        ruleVersion: row.ruleVersion ?? null,
        // A Skipped run keeps the stable code of why in `error`; a condition not met has none.
        skipReason:
          runStatus(row.status) === "skipped" ? (row.error ?? null) : null,
        steps: (row.steps ?? []).map((step) => ({
          index: step.index ?? 0,
          type: step.type ?? "",
          status:
            step.status === "Succeeded"
              ? "succeeded"
              : step.status === "NotRun"
                ? "not-run"
                : "failed",
          error: step.error ?? null,
        })),
        createdAt: row.createdAt ?? "",
        rerunOfId: row.rerunOfExecutionId ?? null,
        rerunStep: row.rerunStepIndex ?? null,
      }));
    },
  };
}

export type WorkspaceAutomationsApi = ReturnType<
  typeof createWorkspaceAutomationsApi
>;
