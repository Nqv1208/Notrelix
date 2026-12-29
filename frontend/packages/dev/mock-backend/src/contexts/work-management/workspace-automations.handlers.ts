/**
 * Automation: the rules of a workspace and their run history, over the
 * producer's routes. Only a workspace owner or admin reads or changes them
 * (the producer asks for ManageWorkspaceSettings); anyone else gets 403.
 *
 * Operations:
 *   Automation.Rules.List         GET   /workspaces/:workspaceId/automations (deleted=true: the restore window)
 *   Automation.Rules.Create       POST  /workspaces/:workspaceId/automations
 *   Automation.Rules.Update       PUT   /workspaces/:workspaceId/automations/:automationId
 *   Automation.Rules.Delete       DELETE /workspaces/:workspaceId/automations/:automationId
 *   Automation.Rules.Restore      POST  /workspaces/:workspaceId/automations/:automationId/restore
 *   Automation.Rules.SetEnabled   PATCH /workspaces/:workspaceId/automations/:automationId/enabled
 *   Automation.Switch.Get         GET   /workspaces/:workspaceId/automations/switch
 *   Automation.Switch.Pause       POST  /workspaces/:workspaceId/automations/switch/pause
 *   Automation.Switch.Resume      POST  /workspaces/:workspaceId/automations/switch/resume
 *   Automation.Executions.List    GET   /automations/:automationId/executions
 *   Automation.Executions.Cancel  POST  /workspaces/:workspaceId/automations/:automationId/executions/:executionId/cancel
 *   Automation.Rules.Test         GET   /workspaces/:workspaceId/automations/:automationId/test?itemId=&boardId=
 *   Automation.Rules.ListManual   GET   /workspaces/:workspaceId/automations/manual/:itemId?boardId=
 *   Automation.Rules.RunManually  POST  /workspaces/:workspaceId/automations/:automationId/run/:itemId
 *   Automation.Executions.RerunStep POST /workspaces/:workspaceId/automations/:automationId/executions/:executionId/steps/:stepIndex/rerun
 */
import { defineMockOperation } from "../../operations/types";
import {
  conflict,
  created,
  forbidden,
  noContent,
  notFound,
  ok,
  validationError,
  type MockHttpResult,
} from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";
import { preconditionFailed } from "../workspace/space-target";

function mayManage(store: MockStore, workspaceId: string): boolean {
  const role = store.getCurrentMemberRole(workspaceId);
  return role === "owner" || role === "admin";
}

interface DefinitionBody {
  name?: string | null;
  triggerEvent?: string | null;
  triggerConfiguration?: string | null;
  actions?: { type?: string | null; configuration?: string | null }[] | null;
  conditions?: string | null;
  boardId?: string | null;
  expectedVersion?: number | null;
}

const MAX_ACTIONS = 5;
const SLACK_TEXT_MAX = 3000;
const SLACK_CHANNEL = /^#?([CGD][A-Z0-9]{8,}|[a-z0-9][a-z0-9._-]{0,79})$/;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** A domain rule the producer answers with its stable code, as a refused write. */
const ruleRefusal = (ruleCode: string, detail: string) => ({
  status: 422,
  body: {
    title: detail,
    status: 422,
    detail,
    errorCode: "business_rule.violation",
    ruleCode,
  },
});

/** The producer's save-time check of a Slack action: its own configuration, then its connection. */
function slackRefusal(
  store: MockStore,
  configuration: string | null,
): ReturnType<typeof ruleRefusal> | null {
  let config: Record<string, unknown> = {};
  try {
    config = JSON.parse(configuration ?? "") as Record<string, unknown>;
  } catch {
    // An unreadable configuration is refused below with the others.
  }
  const channel =
    typeof config.channel === "string" ? config.channel.trim() : "";
  const text = typeof config.text === "string" ? config.text : "";
  const connectionId =
    typeof config.connectionId === "string" ? config.connectionId : "";
  if (
    !GUID.test(connectionId) ||
    !SLACK_CHANNEL.test(channel) ||
    text.trim() === "" ||
    text.length > SLACK_TEXT_MAX
  )
    return ruleRefusal(
      "Automation_ActionValidator_InvalidSlackMessageJson",
      "SlackMessage action requires 'connectionId', 'channel' and 'text'.",
    );
  const connection = store.integrations.find(connectionId);
  if (!connection || connection.provider !== "slack")
    return ruleRefusal(
      "Automation_Action_SlackConnectionNotFound",
      "The Slack connection is not in this workspace.",
    );
  if (connection.status !== "active")
    return ruleRefusal(
      "Automation_Action_SlackConnectionNotActive",
      "The Slack connection is not active; reconnect it or choose another.",
    );
  if (!connection.scopes.includes("chat:write"))
    return ruleRefusal(
      "Automation_Action_SlackConnectionNotGranted",
      "The Slack connection was not granted chat:write; reconnect it to grant it.",
    );
  return null;
}
const RUNNABLE = new Set([
  "MoveItem",
  "ChangeStatus",
  "AssignPerson",
  "UpdateField",
  "NotifyMember",
  "SendEmail",
]);

/** The producer's check of a ScheduleTrigger: daily or weekly, an HH:mm time, a known zone, ISO weekdays; cron, interval and one-time are refused. */
function scheduleRunnable(configuration: string | null | undefined): boolean {
  let schedule: Record<string, unknown>;
  try {
    schedule = JSON.parse(configuration ?? "") as Record<string, unknown>;
  } catch {
    return false;
  }
  if (!schedule || typeof schedule !== "object") return false;
  const { repeat, time, timeZone, days, missed } = schedule;
  if (repeat !== "daily" && repeat !== "weekly") return false;
  if (typeof time !== "string" || !/^([01]\d|2[0-3]):[0-5]\d$/.test(time))
    return false;
  try {
    new Intl.DateTimeFormat("en", { timeZone: String(timeZone) });
  } catch {
    return false;
  }
  if (missed !== undefined && missed !== "catch-up" && missed !== "skip")
    return false;
  return (
    repeat === "daily" ||
    (Array.isArray(days) &&
      days.length > 0 &&
      days.every((day) => Number.isInteger(day) && day >= 1 && day <= 7))
  );
}

/** The definition the body describes, or null when it is not a valid rule. */
function definitionOf(body: DefinitionBody | undefined) {
  const name = (body?.name ?? "").trim();
  const actions = (body?.actions ?? []).map((action) => ({
    type: action.type ?? "",
    configuration: action.configuration ?? null,
  }));
  if (
    !name ||
    !body?.triggerEvent ||
    actions.length === 0 ||
    actions.length > MAX_ACTIONS ||
    // UC-AUT-B06: a manual rule runs on an item a person picks, so it belongs to a board.
    (body.triggerEvent === "Manual" && !body.boardId) ||
    (body.triggerEvent === "ScheduleTrigger" &&
      !scheduleRunnable(body.triggerConfiguration)) ||
    // A rule without a board may also call an n8n webhook or post a Slack message (the producer's workspace path).
    actions.some(
      (action) =>
        !RUNNABLE.has(action.type) &&
        !(
          !body.boardId &&
          (action.type === "Webhook" || action.type === "SlackMessage")
        ),
    )
  ) {
    return null;
  }
  return {
    name,
    triggerEvent: body.triggerEvent,
    triggerConfiguration: body.triggerConfiguration ?? null,
    actions,
    conditions: body.conditions ?? null,
  };
}

/** A board Manager or a workspace Owner/Admin may manage the rules of a board. */
function mayManageBoard(
  store: MockStore,
  workspaceId: string,
  boardId: string | null | undefined,
): boolean {
  if (mayManage(store, workspaceId)) return true;
  // A board Manager is a member of the workspace who names the board they manage.
  const role = store.getCurrentMemberRole(workspaceId);
  return Boolean(boardId) && role === "member";
}

const switchDto = (store: MockStore, workspaceId: string) => {
  const state = store.workspaceAutomations.switchOf(workspaceId);
  return {
    paused: state.paused,
    version: state.version,
    pausedAt: state.pausedAt,
    pausedBy: state.paused ? store.getCurrentUser().id : null,
  };
};

const switchWrite = (verb: "pause" | "resume") =>
  defineMockOperation<
    { workspaceId: string },
    { expectedVersion?: number },
    unknown
  >({
    id: `automation.switch.${verb}`,
    contract: {
      kind: "openapi",
      operationId:
        verb === "pause"
          ? "Automation.Switch.Pause"
          : "Automation.Switch.Resume",
    },
    method: "POST",
    route: `/workspaces/:workspaceId/automations/switch/${verb}`,
    async handle({ params, body, store }) {
      if (!mayManage(store, params.workspaceId)) return forbidden();
      // Like the producer: the version the caller read must be the current one.
      if (
        body?.expectedVersion !==
        store.workspaceAutomations.switchOf(params.workspaceId).version
      )
        return preconditionFailed() as unknown as MockHttpResult<unknown>;
      store.workspaceAutomations.setPaused(
        params.workspaceId,
        verb === "pause",
      );
      return ok(switchDto(store, params.workspaceId));
    },
  });

/** Anyone who can edit an item may press Run on it: not a guest or a viewer. */
function mayEditItems(store: MockStore, workspaceId: string): boolean {
  const role = store.getCurrentMemberRole(workspaceId);
  return role === "owner" || role === "admin" || role === "member";
}

export const workspaceAutomationsOperations = [
  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "automation.switch.get",
    contract: { kind: "openapi", operationId: "Automation.Switch.Get" },
    method: "GET",
    route: "/workspaces/:workspaceId/automations/switch",
    async handle({ params, store }) {
      if (!mayManage(store, params.workspaceId)) return forbidden();
      return ok(switchDto(store, params.workspaceId));
    },
  }),
  switchWrite("pause"),
  switchWrite("resume"),
  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "automation.rules.list",
    contract: { kind: "openapi", operationId: "Automation.Rules.List" },
    method: "GET",
    route: "/workspaces/:workspaceId/automations",
    async handle({ params, query, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      const boardId = query.boardId ?? null;
      if (!mayManageBoard(store, params.workspaceId, boardId))
        return forbidden();
      return ok(
        query.deleted === "true"
          ? store.workspaceAutomations.listDeleted(params.workspaceId, boardId)
          : store.workspaceAutomations.list(params.workspaceId, boardId),
      );
    },
  }),
  defineMockOperation<{ workspaceId: string }, DefinitionBody, unknown>({
    id: "automation.rules.create",
    contract: { kind: "openapi", operationId: "Automation.Rules.Create" },
    method: "POST",
    route: "/workspaces/:workspaceId/automations",
    async handle({ params, body, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (!mayManageBoard(store, params.workspaceId, body?.boardId))
        return forbidden();
      const definition = definitionOf(body);
      if (!definition) {
        return validationError({
          _errors: ["Invalid automation trigger and/or action configuration."],
        });
      }
      for (const action of definition.actions) {
        const refusal =
          action.type === "SlackMessage"
            ? slackRefusal(store, action.configuration)
            : null;
        if (refusal) return refusal;
      }
      const rule = store.workspaceAutomations.create(
        params.workspaceId,
        { ...definition, boardId: body?.boardId ?? null },
        store.getCurrentUser().id,
      );
      return created<string>(rule.id);
    },
  }),
  defineMockOperation<
    { workspaceId: string; automationId: string },
    DefinitionBody,
    void
  >({
    id: "automation.rules.update",
    contract: { kind: "openapi", operationId: "Automation.Rules.Update" },
    method: "PUT",
    route: "/workspaces/:workspaceId/automations/:automationId",
    async handle({ params, body, store }) {
      if (!mayManageBoard(store, params.workspaceId, body?.boardId))
        return forbidden() as MockHttpResult<void>;
      const rule = store.workspaceAutomations.find(params.automationId);
      if (
        !rule ||
        rule.removed ||
        rule.workspaceId !== params.workspaceId ||
        (body?.boardId && rule.boardId !== body.boardId)
      )
        return notFound("Automation rule not found");
      if (typeof body?.expectedVersion !== "number")
        return {
          status: 400,
          body: {
            message: "expectedVersion is required.",
            code: "BAD_REQUEST",
          },
        } as unknown as MockHttpResult<void>;
      // The producer's 412: someone saved first, so nothing changes and the editor says so.
      if (body.expectedVersion !== rule.version)
        return {
          status: 412,
          body: {
            message: "The rule was changed by someone else.",
            code: "automation.rule.version-conflict",
          },
        } as unknown as MockHttpResult<void>;
      const definition = definitionOf(body);
      if (!definition) {
        return validationError({
          _errors: ["Invalid automation trigger and/or action configuration."],
        }) as MockHttpResult<void>;
      }
      for (const action of definition.actions) {
        const refusal =
          action.type === "SlackMessage"
            ? (slackRefusal(
                store,
                action.configuration,
              ) as MockHttpResult<void> | null)
            : null;
        if (refusal) return refusal;
      }
      store.workspaceAutomations.update(
        rule,
        definition,
        store.getCurrentUser().id,
      );
      return noContent();
    },
  }),
  defineMockOperation<
    { workspaceId: string; automationId: string },
    never,
    void
  >({
    id: "automation.rules.delete",
    contract: { kind: "openapi", operationId: "Automation.Rules.Delete" },
    method: "DELETE",
    route: "/workspaces/:workspaceId/automations/:automationId",
    async handle({ params, query, store }) {
      const boardId = query.boardId ?? null;
      if (!mayManageBoard(store, params.workspaceId, boardId))
        return forbidden() as MockHttpResult<void>;
      const rule = store.workspaceAutomations.find(params.automationId);
      if (
        !rule ||
        rule.removed ||
        rule.workspaceId !== params.workspaceId ||
        (boardId && rule.boardId !== boardId)
      )
        return notFound("Automation rule not found");
      store.workspaceAutomations.remove(rule);
      return noContent();
    },
  }),
  defineMockOperation<
    { workspaceId: string; automationId: string },
    never,
    void
  >({
    id: "automation.rules.restore",
    contract: { kind: "openapi", operationId: "Automation.Rules.Restore" },
    method: "POST",
    route: "/workspaces/:workspaceId/automations/:automationId/restore",
    async handle({ params, query, store }) {
      const boardId = query.boardId ?? null;
      if (!mayManageBoard(store, params.workspaceId, boardId))
        return forbidden() as MockHttpResult<void>;
      const rule = store.workspaceAutomations.find(params.automationId);
      if (
        !rule ||
        rule.workspaceId !== params.workspaceId ||
        (boardId && rule.boardId !== boardId)
      )
        return notFound("Automation rule not found");
      // A live rule has nothing to restore; one deleted past the window is gone.
      if (!rule.removed) return noContent();
      if (
        !store.workspaceAutomations
          .listDeleted(params.workspaceId, boardId)
          .includes(rule)
      )
        return notFound("Automation rule not found");
      store.workspaceAutomations.restore(rule);
      return noContent();
    },
  }),
  defineMockOperation<
    { workspaceId: string; automationId: string },
    {
      isEnabled?: boolean;
      boardId?: string | null;
      expectedVersion?: number | null;
    },
    void
  >({
    id: "automation.rules.setEnabled",
    contract: { kind: "openapi", operationId: "Automation.Rules.SetEnabled" },
    method: "PATCH",
    route: "/workspaces/:workspaceId/automations/:automationId/enabled",
    async handle({ params, body, store }) {
      if (!mayManageBoard(store, params.workspaceId, body?.boardId))
        return forbidden() as MockHttpResult<void>;
      const rule = store.workspaceAutomations.find(params.automationId);
      if (
        !rule ||
        rule.removed ||
        rule.workspaceId !== params.workspaceId ||
        (body?.boardId && rule.boardId !== body.boardId)
      )
        return notFound("Automation rule not found");
      // Like the producer: the version the caller read is required, and a stale one changes nothing.
      if (typeof body?.expectedVersion !== "number")
        return validationError({
          expectedVersion: ["expectedVersion is required."],
        }) as MockHttpResult<void>;
      if (body.expectedVersion !== rule.version)
        return preconditionFailed() as unknown as MockHttpResult<void>;
      store.workspaceAutomations.setEnabled(rule, body?.isEnabled === true);
      return noContent();
    },
  }),
  defineMockOperation<{ automationId: string }, never, unknown>({
    id: "automation.executions.list",
    contract: { kind: "openapi", operationId: "Automation.Executions.List" },
    method: "GET",
    route: "/automations/:automationId/executions",
    async handle({ params, query, store }) {
      const rule = store.workspaceAutomations.find(params.automationId);
      if (!rule) return notFound("Automation rule not found");
      if (!mayManageBoard(store, rule.workspaceId, query.boardId ?? null))
        return forbidden();
      return ok(store.workspaceAutomations.executions(rule.id));
    },
  }),
  defineMockOperation<
    { workspaceId: string; automationId: string; executionId: string },
    never,
    void
  >({
    id: "automation.executions.cancel",
    contract: { kind: "openapi", operationId: "Automation.Executions.Cancel" },
    method: "POST",
    route:
      "/workspaces/:workspaceId/automations/:automationId/executions/:executionId/cancel",
    async handle({ params, query, store }) {
      const boardId = query.boardId ?? null;
      if (!mayManageBoard(store, params.workspaceId, boardId))
        return forbidden() as MockHttpResult<void>;
      const rule = store.workspaceAutomations.find(params.automationId);
      if (
        !rule ||
        rule.removed ||
        rule.workspaceId !== params.workspaceId ||
        (boardId && rule.boardId !== boardId)
      )
        return notFound("Automation rule not found");
      const execution = store.workspaceAutomations.execution(
        rule.id,
        params.executionId,
      );
      if (!execution) return notFound("Automation execution not found");
      if (execution.status !== "Queued")
        return conflict(
          "Only a queued execution can be cancelled",
        ) as MockHttpResult<void>;
      store.workspaceAutomations.cancel(execution);
      return noContent();
    },
  }),
  defineMockOperation<
    {
      workspaceId: string;
      automationId: string;
      executionId: string;
      stepIndex: string;
    },
    never,
    unknown
  >({
    id: "automation.executions.rerunStep",
    contract: {
      kind: "openapi",
      operationId: "Automation.Executions.RerunStep",
    },
    method: "POST",
    route:
      "/workspaces/:workspaceId/automations/:automationId/executions/:executionId/steps/:stepIndex/rerun",
    async handle({ params, query, store }) {
      const boardId = query.boardId ?? null;
      if (!mayManageBoard(store, params.workspaceId, boardId))
        return forbidden();
      const rule = store.workspaceAutomations.find(params.automationId);
      if (
        !rule ||
        rule.removed ||
        rule.workspaceId !== params.workspaceId ||
        (boardId && rule.boardId !== boardId)
      )
        return notFound("Automation rule not found");
      const execution = store.workspaceAutomations.execution(
        rule.id,
        params.executionId,
      );
      if (!execution) return notFound("Automation execution not found");
      const refusal = store.workspaceAutomations.rerunRefusal(
        rule,
        execution,
        Number(params.stepIndex),
      );
      if (refusal)
        return {
          status: 422,
          body: { message: refusal, errorCode: refusal, ruleCode: refusal },
        } as never;
      return created<string>(
        store.workspaceAutomations.rerun(execution, Number(params.stepIndex))
          .id,
      );
    },
  }),
  defineMockOperation<
    { workspaceId: string; automationId: string },
    never,
    unknown
  >({
    id: "automation.rules.test",
    contract: { kind: "openapi", operationId: "Automation.Rules.Test" },
    method: "GET",
    route: "/workspaces/:workspaceId/automations/:automationId/test",
    async handle({ params, query, store }) {
      const boardId = query.boardId ?? null;
      if (!mayManageBoard(store, params.workspaceId, boardId))
        return forbidden();
      const rule = store.workspaceAutomations.find(params.automationId);
      if (
        !rule ||
        rule.removed ||
        rule.workspaceId !== params.workspaceId ||
        (boardId && rule.boardId !== boardId)
      )
        return notFound("Automation rule not found");
      // UC-AUT-G06: a board rule needs the sample card; nothing is created, run or written.
      if (rule.boardId && !query.itemId) {
        const refusal = "Automation_Test_ItemRequired";
        return {
          status: 422,
          body: { message: refusal, errorCode: refusal, ruleCode: refusal },
        } as never;
      }
      const hasRunner = Boolean(rule.executorUserId);
      return ok({
        outcome: hasRunner ? "would-run" : "blocked",
        problems: hasRunner
          ? []
          : [{ code: "no-runner", severity: "blocking" }],
        steps: rule.actions.map((action, index) => ({
          index,
          type: action.type,
          outcome: hasRunner ? "would-run" : "not-run",
        })),
      });
    },
  }),
  defineMockOperation<{ workspaceId: string; itemId: string }, never, unknown>({
    id: "automation.rules.listManual",
    contract: { kind: "openapi", operationId: "Automation.Rules.ListManual" },
    method: "GET",
    route: "/workspaces/:workspaceId/automations/manual/:itemId",
    async handle({ params, query, store }) {
      if (!mayEditItems(store, params.workspaceId)) return forbidden();
      const boardId = query.boardId ?? "";
      return ok(
        store.workspaceAutomations
          .manualRules(params.workspaceId, boardId)
          .map((rule) => ({ id: rule.id, name: rule.name })),
      );
    },
  }),
  defineMockOperation<
    { workspaceId: string; automationId: string; itemId: string },
    never,
    unknown
  >({
    id: "automation.rules.runManually",
    contract: { kind: "openapi", operationId: "Automation.Rules.RunManually" },
    method: "POST",
    route: "/workspaces/:workspaceId/automations/:automationId/run/:itemId",
    async handle({ params, store }) {
      if (!mayEditItems(store, params.workspaceId)) return forbidden();
      const rule = store.workspaceAutomations.find(params.automationId);
      if (!rule || rule.removed || rule.workspaceId !== params.workspaceId)
        return notFound("Automation rule not found");
      const refusal =
        rule.triggerType !== "Manual"
          ? "Automation_Manual_NotManual"
          : rule.isEnabled
            ? null
            : "Automation_Manual_RuleNotActive";
      if (refusal)
        return {
          status: 422,
          body: { message: refusal, errorCode: refusal, ruleCode: refusal },
        } as never;
      const run = store.workspaceAutomations.runManual(rule);
      return created({
        executionId: run.id,
        status: run.status,
        reason: null,
      });
    },
  }),
];
