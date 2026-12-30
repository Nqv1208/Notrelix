import { describe, expect, it, vi } from "vitest";
import type { NotrelixClient } from "@notrelix/contracts";
import { createWorkspaceAutomationsApi } from "../api/workspace-automations.api";

function apiOver(overrides: Record<string, unknown> = {}) {
  const post = vi.fn(async () => "r-new");
  const put = vi.fn(async () => undefined);
  const get = vi.fn(async () => []);
  const api = createWorkspaceAutomationsApi({
    api: { post, put, get, ...overrides },
  } as unknown as NotrelixClient);
  return { api, post, put, get };
}

const updateField = (
  valueType: "text" | "number" | "date" | "checkbox",
  value: string,
) => ({ type: "UpdateField" as const, fieldId: "f-1", value, valueType });

describe("What the rules API sends and reads", () => {
  it("stores a Set-field value as its field's type says, never by how it looks", async () => {
    const { api, post } = apiOver();
    await api.create("ws-1", {
      name: "Typed",
      trigger: "ItemCreated",
      boardId: "b-1",
      conditions: [
        { type: "field", fieldId: "f-2", value: "007", valueType: "text" },
        { type: "field", fieldId: "f-3", value: "7", valueType: "number" },
      ],
      actions: [
        updateField("text", "007"),
        updateField("number", "12.5"),
        updateField("date", "2026-10-12"),
        updateField("checkbox", "true"),
        updateField("checkbox", "false"),
      ],
    });
    const body = (post.mock.calls[0] as unknown[])[1] as {
      actions: { configuration: string }[];
      conditions: string;
    };
    expect(
      body.actions.map((action) => JSON.parse(action.configuration).value),
    ).toEqual(["007", 12.5, "2026-10-12T00:00:00Z", true, false]);
    expect(
      JSON.parse(body.conditions).all.map((c: { value: unknown }) => c.value),
    ).toEqual(["007", 7]);
  });

  it("sends any-of conditions with a nested group as the server's tree", async () => {
    const { api, post } = apiOver();
    await api.create("ws-1", {
      name: "Tree",
      trigger: "ItemCreated",
      boardId: "b-1",
      conditionsMatch: "any",
      conditions: [
        { type: "actor", userId: "u-1" },
        {
          type: "set",
          match: "all",
          conditions: [
            { type: "team", teamId: "t-1" },
            { type: "elapsed", since: "due", days: "2" },
          ],
        },
      ],
      actions: [{ type: "ChangeStatus", optionId: "o-1" }],
    });
    const body = (post.mock.calls[0] as unknown[])[1] as { conditions: string };
    expect(JSON.parse(body.conditions)).toEqual({
      any: [
        { type: "actor", userId: "u-1" },
        {
          all: [
            { type: "team", teamId: "t-1" },
            { type: "elapsed", since: "due", days: 2 },
          ],
        },
      ],
    });
  });

  it("sends a schedule the way the server's contract reads it, and reads a saved one back", async () => {
    const { api, post } = apiOver();
    await api.create("ws-1", {
      name: "Morning",
      trigger: "ScheduleTrigger",
      boardId: "b-1",
      schedule: {
        repeat: "weekly",
        time: "09:00",
        timeZone: "Asia/Ho_Chi_Minh",
        days: [1, 3],
        missed: "skip",
      },
      conditions: [],
      actions: [{ type: "ChangeStatus", optionId: "o-1" }],
    });
    await api.create("ws-1", {
      name: "Daily",
      trigger: "ScheduleTrigger",
      boardId: "b-1",
      schedule: {
        repeat: "daily",
        time: "18:30",
        timeZone: "UTC",
        days: [4],
        missed: "catch-up",
      },
      conditions: [],
      actions: [{ type: "ChangeStatus", optionId: "o-1" }],
    });
    const bodies = post.mock.calls.map(
      (call) =>
        (call as unknown[])[1] as {
          triggerEvent: string;
          triggerConfiguration: string;
        },
    );
    expect(bodies[0]!.triggerEvent).toBe("ScheduleTrigger");
    expect(JSON.parse(bodies[0]!.triggerConfiguration)).toEqual({
      repeat: "weekly",
      time: "09:00",
      timeZone: "Asia/Ho_Chi_Minh",
      days: [1, 3],
      missed: "skip",
    });
    // A daily schedule carries no days, whatever was ticked before it was switched.
    expect(JSON.parse(bodies[1]!.triggerConfiguration)).toEqual({
      repeat: "daily",
      time: "18:30",
      timeZone: "UTC",
      missed: "catch-up",
    });

    const saved = JSON.stringify({
      Trigger: {
        Type: "ScheduleTrigger",
        Configuration: bodies[0]!.triggerConfiguration,
      },
    });
    const { api: reader } = apiOver({
      get: vi.fn(async () => [
        {
          id: "r-1",
          name: "Morning",
          triggerType: "ScheduleTrigger",
          configuration: saved,
          actions: [],
        },
        { id: "r-2", name: "Other", triggerType: "ItemCreated", actions: [] },
      ]),
    });
    const rules = await reader.list("ws-1", "b-1");
    expect(rules[0]!.schedule).toEqual({
      repeat: "weekly",
      time: "09:00",
      timeZone: "Asia/Ho_Chi_Minh",
      days: [1, 3],
      missed: "skip",
    });
    expect(rules[1]!.schedule).toBeNull();
  });

  it("reads a stored value back with the kind its JSON type tells", async () => {
    const row = (value: unknown) => ({
      type: "UpdateField",
      configuration: JSON.stringify({ fieldId: "f-1", value }),
    });
    const { api } = apiOver({
      get: vi.fn(async () => [
        {
          id: "r-1",
          name: "Stored",
          triggerType: "ItemCreated",
          isEnabled: false,
          version: 4,
          updatedAt: "2026-10-12T03:40:00Z",
          actions: [row("007"), row(7), row("2026-10-12T00:00:00Z"), row(true)],
          conditions: JSON.stringify({
            all: [{ type: "field", fieldId: "f-2", value: 7 }],
          }),
        },
      ]),
    });
    const [rule] = await api.list("ws-1", "b-1");
    expect(rule?.actions).toEqual([
      updateField("text", "007"),
      updateField("number", "7"),
      updateField("date", "2026-10-12"),
      updateField("checkbox", "true"),
    ]);
    expect(rule?.conditions).toEqual([
      { type: "field", fieldId: "f-2", value: "7", valueType: "number" },
    ]);
    expect(rule?.changedAt).toBe("2026-10-12T03:40:00Z");
  });

  it("names the version the editor was opened on when it saves an edit", async () => {
    const { api, put } = apiOver();
    await api.update(
      "ws-1",
      "b-1",
      "r-1",
      {
        name: "Edited",
        trigger: "ItemCreated",
        conditions: [],
        actions: [{ type: "ChangeStatus", optionId: "o-1" }],
      },
      4,
    );
    const [url, body] = (
      put.mock.calls as unknown as unknown[][]
    )[0] as unknown as [string, { expectedVersion: number; boardId: string }];
    expect(url).toBe("/workspaces/ws-1/automations/r-1");
    expect(body).toMatchObject({ expectedVersion: 4, boardId: "b-1" });
  });

  it("asks for the deleted rules of the board and restores one under its board claim", async () => {
    const { api, get, post } = apiOver();
    await api.listDeleted("ws-1", "b-1");
    expect((get.mock.calls as unknown as string[][])[0]?.[0]).toBe(
      "/workspaces/ws-1/automations?boardId=b-1&deleted=true",
    );
    await api.restore("ws-1", "b-1", "r-1");
    expect((post.mock.calls as unknown as string[][])[0]?.[0]).toBe(
      "/workspaces/ws-1/automations/r-1/restore?boardId=b-1",
    );
  });

  it("reads a step the run never reached as not run", async () => {
    const { api } = apiOver({
      get: vi.fn(async () => [
        {
          id: "x-1",
          status: "Failed",
          attemptCount: 1,
          createdAt: "2026-10-12T04:10:00Z",
          steps: [
            { index: 0, type: "ChangeStatus", status: "Succeeded" },
            { index: 1, type: "AssignPerson", status: "Failed", error: "Left" },
            { index: 2, type: "NotifyMember", status: "NotRun" },
          ],
        },
      ]),
    });
    const [run] = await api.runs("b-1", "r-1");
    expect(run?.steps.map((step) => step.status)).toEqual([
      "succeeded",
      "failed",
      "not-run",
    ]);
  });
});

describe("What the run history reads", () => {
  it("keeps the stable reason of a Skipped run and the runner of a rule, and no reason for any other run", async () => {
    const { api } = apiOver({
      get: vi.fn(async () => [
        {
          id: "x-1",
          status: "Skipped",
          error: "automation.chain-stopped",
          ruleVersion: 4,
          attemptCount: 0,
        },
        { id: "x-2", status: "Skipped", error: null, ruleVersion: 4 },
        { id: "x-3", status: "Failed", error: "boom", ruleVersion: 4 },
      ]),
    });
    const runs = await api.runs("b-1", "r-1");
    expect(runs.map((run) => [run.status, run.skipReason])).toEqual([
      ["skipped", "automation.chain-stopped"],
      ["skipped", null],
      ["failed", null],
    ]);
    expect(runs[0]?.ruleVersion).toBe(4);
  });

  it("reads the person a rule runs as", async () => {
    const { api } = apiOver({
      get: vi.fn(async () => [{ id: "r-1", name: "A", executorUserId: "u-1" }]),
    });
    expect((await api.list("ws-1", "b-1"))[0]?.executorUserId).toBe("u-1");
  });
  it("names the runner of a rule at the version it read, and reads the findings of a check", async () => {
    const { api, put, get } = apiOver();
    get.mockResolvedValueOnce({
      items: [
        {
          code: "broken-reference",
          severity: "blocking",
          kind: "group",
          id: "g-1",
          field: "trigger.groupId",
        },
        { code: "no-runner", severity: "warning" },
      ],
    } as never);
    await api.setRunner("ws-1", "b-1", "r-1", "u-2", 4);
    expect(put.mock.calls[0]).toEqual([
      "/workspaces/ws-1/automations/r-1/runner",
      { runnerUserId: "u-2", boardId: "b-1", expectedVersion: 4 },
      expect.objectContaining({ idempotencyKey: expect.any(String) }),
    ]);
    expect(await api.check("ws-1", "b-1", "r-1")).toEqual([
      {
        code: "broken-reference",
        severity: "blocking",
        kind: "group",
        id: "g-1",
        field: "trigger.groupId",
      },
      {
        code: "no-runner",
        severity: "warning",
        kind: null,
        id: null,
        field: null,
      },
    ]);
    expect((get.mock.calls as unknown[][])[0]?.[0]).toBe(
      "/workspaces/ws-1/automations/r-1/check?boardId=b-1",
    );
  });

  it("carries the reason a stored rule is invalid", async () => {
    const { api, get } = apiOver();
    get.mockResolvedValueOnce([
      {
        id: "r-1",
        name: "Old",
        triggerType: "Gone",
        invalidCode: "Automation_TriggerValidator_UnknownTriggerType",
        actions: [],
      },
      { id: "r-2", name: "Fine", triggerType: "ItemCreated", actions: [] },
    ] as never);
    const rules = await api.list("ws-1", "b-1");
    expect(rules.map((rule) => rule.invalidCode)).toEqual([
      "Automation_TriggerValidator_UnknownTriggerType",
      null,
    ]);
  });

  it("reruns a failed step by its run and index, on the board's claim or the workspace's", async () => {
    const { api, post } = apiOver();
    expect(await api.rerunStep("ws-1", "b-1", "r-1", "run-1", 1)).toBe("r-new");
    await api.rerunStep("ws-1", null, "r-1", "run-1", 0);
    expect(post.mock.calls.map((call) => (call as unknown[])[0])).toEqual([
      "/workspaces/ws-1/automations/r-1/executions/run-1/steps/1/rerun?boardId=b-1",
      "/workspaces/ws-1/automations/r-1/executions/run-1/steps/0/rerun",
    ]);
    expect((post.mock.calls[0] as unknown[])[2]).toEqual(
      expect.objectContaining({ idempotencyKey: expect.any(String) }),
    );
  });

  it("reads which run a rerun belongs to", async () => {
    const { api } = apiOver({
      get: vi.fn(async () => [
        {
          id: "run-2",
          status: "Queued",
          rerunOfExecutionId: "run-1",
          rerunStepIndex: 1,
          steps: [],
        },
        { id: "run-1", status: "Failed", steps: [] },
      ]),
    });
    const runs = await api.runs(null, "r-1");
    expect(runs.map((run) => [run.rerunOfId, run.rerunStep])).toEqual([
      ["run-1", 1],
      [null, null],
    ]);
  });

  it("lists every rule of the workspace, and makes a rule of no board that calls a webhook", async () => {
    const get = vi.fn(async (..._args: unknown[]) => [
      {
        id: "r-1",
        name: "Hook",
        triggerType: "ItemCreated",
        boardId: null,
        isEnabled: true,
        version: 2,
        actions: [
          {
            type: "Webhook",
            configuration: JSON.stringify({ webhookPath: "sales/new" }),
          },
        ],
      },
    ]);
    const { api, post } = apiOver({ get });
    expect(await api.listAll("ws-1")).toEqual([
      expect.objectContaining({
        id: "r-1",
        boardId: null,
        enabled: true,
        webhookPath: "sales/new",
        actionTypes: ["Webhook"],
      }),
    ]);
    expect((get.mock.calls[0] as unknown[])[0]).toBe(
      "/workspaces/ws-1/automations",
    );
    await api.createWebhookRule("ws-1", {
      name: "Hook",
      trigger: "ItemCreated",
      webhookPath: "sales/new",
    });
    const body = (post.mock.calls[0] as unknown[])[1] as Record<
      string,
      unknown
    >;
    expect(body).not.toHaveProperty("boardId");
    expect(body.actions).toEqual([
      { type: "Webhook", configuration: '{"webhookPath":"sales/new"}' },
    ]);
  });

  it("creates a Slack rule of no board with the connection's identity, channel and text, and no token", async () => {
    const { api, post } = apiOver();
    await api.createSlackRule("ws-1", {
      name: "Tell the team",
      trigger: "ItemCreated",
      connectionId: "c-1",
      channel: "#general",
      text: "Hello",
    });
    const body = (post.mock.calls[0] as unknown[])[1] as Record<
      string,
      unknown
    >;
    expect(body).not.toHaveProperty("boardId");
    expect(body.actions).toEqual([
      {
        type: "SlackMessage",
        configuration:
          '{"connectionId":"c-1","channel":"#general","text":"Hello"}',
      },
    ]);
  });

  it("offers only the Slack connections that are active, by name", async () => {
    const listed = vi.fn(async () => ({
      catalog: [],
      connections: [
        {
          id: "c-1",
          provider: "slack",
          status: "active",
          providerAccountName: "Acme",
        },
        {
          id: "c-2",
          provider: "slack",
          status: "paused",
          providerAccountName: "Paused",
        },
        {
          id: "c-3",
          provider: "slack",
          status: "error",
          providerAccountName: "Broken",
        },
        {
          id: "c-4",
          provider: "google-calendar",
          status: "active",
          providerAccountName: "Cal",
        },
        {
          id: "c-5",
          provider: "webhook",
          status: "active",
          providerAccountName: null,
        },
      ],
    }));
    const { api } = apiOver({ get: listed });
    expect(await api.slackConnections("ws-1")).toEqual([
      { id: "c-1", name: "Acme" },
    ]);
    expect((listed.mock.calls[0] as unknown[])[0]).toBe(
      "/workspaces/ws-1/integrations",
    );
  });

  it("reads the channel of a Slack rule on the workspace list", async () => {
    const { api } = apiOver({
      get: vi.fn(async () => [
        {
          id: "r-9",
          name: "Tell",
          triggerType: "ItemCreated",
          actions: [
            {
              type: "SlackMessage",
              configuration:
                '{"connectionId":"c-1","channel":"#general","text":"Hi"}',
            },
          ],
        },
      ]),
    });
    expect((await api.listAll("ws-1"))[0]).toMatchObject({
      slackChannel: "#general",
      webhookPath: null,
      actionTypes: ["SlackMessage"],
    });
  });

  it("reads the pause-all switch and sends the version it read when pausing or resuming", async () => {
    const get = vi.fn(async () => ({
      paused: true,
      version: 3,
      pausedAt: "2026-12-14T09:00:00Z",
    }));
    const post = vi.fn(async () => ({
      paused: false,
      version: 4,
      pausedAt: null,
    }));
    const { api } = apiOver({ get, post });

    expect(await api.getSwitch("ws-1")).toEqual({
      paused: true,
      version: 3,
      pausedAt: "2026-12-14T09:00:00Z",
    });
    expect(get).toHaveBeenCalledWith(
      "/workspaces/ws-1/automations/switch",
      expect.anything(),
    );

    await api.setSwitch("ws-1", false, 3);
    expect(post).toHaveBeenCalledWith(
      "/workspaces/ws-1/automations/switch/resume",
      { expectedVersion: 3 },
      expect.anything(),
    );
    await api.setSwitch("ws-1", true, 4);
    expect(post).toHaveBeenLastCalledWith(
      "/workspaces/ws-1/automations/switch/pause",
      { expectedVersion: 4 },
      expect.anything(),
    );
  });
});

describe("What the test run API sends and reads", () => {
  it("names the sample card and the board in the query and reads the steps and the findings", async () => {
    const get = vi.fn(async () => ({
      outcome: "blocked",
      problems: [{ code: "no-runner", severity: "blocking" }],
      steps: [{ index: 0, type: "ChangeStatus", outcome: "not-run" }],
    }));
    const { api } = apiOver({ get });
    expect(await api.testRun("ws-1", "b-1", "r-1", "i-1")).toEqual({
      outcome: "blocked",
      problems: [
        {
          code: "no-runner",
          severity: "blocking",
          kind: null,
          id: null,
          field: null,
        },
      ],
      steps: [{ index: 0, type: "ChangeStatus", outcome: "not-run" }],
    });
    expect((get.mock.calls[0] as unknown[])[0]).toBe(
      "/workspaces/ws-1/automations/r-1/test?itemId=i-1&boardId=b-1",
    );
  });
});

describe("What the manual run API sends and reads", () => {
  it("reads the manual rules of an item's board, naming the board in the query", async () => {
    const get = vi.fn(async () => [{ id: "r-1", name: "Hand over" }]);
    const { api } = apiOver({ get });
    expect(await api.listManual("ws-1", "b-1", "i-1")).toEqual([
      { id: "r-1", name: "Hand over" },
    ]);
    expect((get.mock.calls[0] as unknown[])[0]).toBe(
      "/workspaces/ws-1/automations/manual/i-1?boardId=b-1",
    );
  });

  it("presses Run with one fresh idempotency key and reads the run it kept", async () => {
    const post = vi.fn(async () => ({
      executionId: "run-1",
      status: "Skipped",
      reason: "conditions_unevaluable",
    }));
    const { api } = apiOver({ post });
    const run = await api.runManual("ws-1", "r-1", "i-1");
    expect(run).toEqual({
      executionId: "run-1",
      status: "skipped",
      reason: "conditions_unevaluable",
    });
    const [url, body, options] = post.mock.calls[0] as unknown as [
      string,
      unknown,
      { idempotencyKey: string },
    ];
    expect(url).toBe("/workspaces/ws-1/automations/r-1/run/i-1");
    expect(body).toBeUndefined();
    expect(options.idempotencyKey).toMatch(/[0-9a-f-]{36}/);
  });
});
