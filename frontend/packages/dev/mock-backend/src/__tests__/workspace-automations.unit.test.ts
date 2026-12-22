import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { createWorkspaceAutomationsApi } from "../../../../product/work-management/state/src/api/workspace-automations.api";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;
const boardId = "board-1";

function setup(persona: MockPersona = "owner") {
  const store = new MockStore({ ...defaultConfig, persona });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return createWorkspaceAutomationsApi(client);
}

describe("a board schedule in the mock world", () => {
  const schedule = {
    repeat: "weekly",
    time: "09:00",
    timeZone: "Asia/Ho_Chi_Minh",
    days: [1, 3],
    missed: "skip",
  } as const;
  const rule = (overrides: Record<string, unknown> = {}) => ({
    name: "Morning sweep",
    trigger: "ScheduleTrigger" as const,
    boardId,
    schedule,
    conditions: [],
    actions: [{ type: "ChangeStatus" as const, optionId: "option-1" }],
    ...overrides,
  });

  it("saves a board schedule, reads it back and takes an edit as a new version", async () => {
    const api = setup();
    const id = await api.create(workspaceId, rule());
    const [saved] = await api.list(workspaceId, boardId);
    expect(saved).toMatchObject({ id, trigger: "ScheduleTrigger", schedule });
    await api.update(
      workspaceId,
      boardId,
      id,
      rule({ schedule: { ...schedule, repeat: "daily", days: [] } }),
      1,
    );
    const [edited] = await api.list(workspaceId, boardId);
    expect(edited).toMatchObject({
      version: 2,
      schedule: { repeat: "daily", time: "09:00", days: [] },
    });
  });

  it("refuses a schedule the producer would refuse", async () => {
    const api = setup();
    for (const bad of [
      { ...schedule, time: "9am" },
      { ...schedule, timeZone: "Nowhere/Land" },
      { ...schedule, days: [] },
      { ...schedule, days: [8] },
    ])
      await expect(
        api.create(workspaceId, rule({ schedule: bad })),
      ).rejects.toBeDefined();
    expect(await api.list(workspaceId, boardId)).toEqual([]);
  });
});

describe("workspace automation rules in the mock world", () => {
  it("creates a rule with conditions and ordered actions, turns it on and off, edits it into a new version and deletes it", async () => {
    const api = setup();
    expect(await api.list(workspaceId, boardId)).toEqual([]);

    const id = await api.create(workspaceId, {
      name: "Park the scope item",
      trigger: "ItemCreated",
      boardId,
      conditions: [{ type: "group", groupId: "group-0" }],
      actions: [
        { type: "ChangeStatus", optionId: "option-1" },
        { type: "AssignPerson", userId: "user-1" },
        { type: "NotifyMember", userId: "user-1", message: "Parked" },
      ],
    });
    const [rule] = await api.list(workspaceId, boardId);
    expect(rule).toMatchObject({
      id,
      name: "Park the scope item",
      trigger: "ItemCreated",
      boardId,
      enabled: false,
      version: 1,
      conditions: [{ type: "group", groupId: "group-0" }],
      actions: [
        { type: "ChangeStatus", optionId: "option-1" },
        { type: "AssignPerson", userId: "user-1" },
        { type: "NotifyMember", userId: "user-1", message: "Parked" },
      ],
    });

    // A switch that quotes a version the rule is not at is refused and changes nothing.
    await expect(
      api.setEnabled(workspaceId, boardId, id, true, 99),
    ).rejects.toMatchObject({ kind: "conflict" });
    expect((await api.list(workspaceId, boardId))[0]?.enabled).toBe(false);
    await api.setEnabled(workspaceId, boardId, id, true, 1);
    expect((await api.list(workspaceId, boardId))[0]?.enabled).toBe(true);
    await api.setEnabled(workspaceId, boardId, id, false, 1);
    expect((await api.list(workspaceId, boardId))[0]?.enabled).toBe(false);
    expect(await api.runs(boardId, id)).toEqual([]);

    await api.update(
      workspaceId,
      boardId,
      id,
      {
        name: "Park it",
        trigger: "ItemMovedToGroup",
        triggerGroupId: "group-2",
        conditions: [],
        actions: [{ type: "MoveItem", groupId: "group-3" }],
      },
      1,
    );
    expect((await api.list(workspaceId, boardId))[0]).toMatchObject({
      name: "Park it",
      version: 2,
      triggerGroupId: "group-2",
      conditions: [],
      actions: [{ type: "MoveItem", groupId: "group-3" }],
    });

    await api.remove(workspaceId, boardId, id);
    expect(await api.list(workspaceId, boardId)).toEqual([]);
  });

  it("refuses an edit made on a stale version with a 412 and saves nothing", async () => {
    const api = setup();
    const id = await api.create(workspaceId, {
      name: "Hand over",
      trigger: "ItemCreated",
      boardId,
      conditions: [],
      actions: [{ type: "ChangeStatus", optionId: "option-1" }],
    });
    const definition = (name: string) => ({
      name,
      trigger: "ItemCreated" as const,
      conditions: [],
      actions: [{ type: "ChangeStatus" as const, optionId: "option-1" }],
    });
    await api.update(workspaceId, boardId, id, definition("Edited first"), 1);

    await expect(
      api.update(workspaceId, boardId, id, definition("Lost update"), 1),
    ).rejects.toMatchObject({ kind: "conflict" });
    const [rule] = await api.list(workspaceId, boardId);
    expect(rule).toMatchObject({ name: "Edited first", version: 2 });
  });

  it("lists a deleted rule for the restore window and restores it off, never on", async () => {
    const api = setup();
    const id = await api.create(workspaceId, {
      name: "Gone and back",
      trigger: "ItemCreated",
      boardId,
      conditions: [],
      actions: [{ type: "ChangeStatus", optionId: "option-1" }],
    });
    await api.setEnabled(workspaceId, boardId, id, true, 1);
    await api.remove(workspaceId, boardId, id);

    const deleted = await api.listDeleted(workspaceId, boardId);
    expect(deleted.map((rule) => rule.name)).toEqual(["Gone and back"]);
    expect(deleted[0]?.changedAt).toBeTruthy();

    await api.restore(workspaceId, boardId, id);
    expect(await api.listDeleted(workspaceId, boardId)).toEqual([]);
    expect(await api.list(workspaceId, boardId)).toMatchObject([
      { name: "Gone and back", enabled: false },
    ]);
    await expect(
      api.restore(workspaceId, boardId, "auto-unknown"),
    ).rejects.toMatchObject({ kind: "not_found" });
  });

  it("stores a Set-field value as its field's type says, never by how it looks", async () => {
    const api = setup();
    const field = (
      valueType: "text" | "number" | "date" | "checkbox",
      value: string,
    ) => ({
      type: "UpdateField" as const,
      fieldId: "field-1",
      value,
      valueType,
    });
    const id = await api.create(workspaceId, {
      name: "Typed values",
      trigger: "ItemCreated",
      boardId,
      conditions: [
        { type: "field", fieldId: "field-2", value: "007", valueType: "text" },
      ],
      actions: [
        field("text", "007"),
        field("number", "7"),
        field("date", "2026-10-12"),
        field("checkbox", "true"),
      ],
    });

    const [rule] = await api.list(workspaceId, boardId);
    expect(rule?.id).toBe(id);
    expect(rule?.actions).toEqual([
      field("text", "007"),
      field("number", "7"),
      field("date", "2026-10-12"),
      field("checkbox", "true"),
    ]);
    expect(rule?.conditions).toEqual([
      { type: "field", fieldId: "field-2", value: "007", valueType: "text" },
    ]);
  });

  it("refuses a rule with more than five actions or an action that cannot run", async () => {
    const api = setup();
    const base = {
      name: "Too much",
      trigger: "ItemCreated" as const,
      boardId,
      conditions: [],
    };
    await expect(
      api.create(workspaceId, {
        ...base,
        actions: Array.from({ length: 6 }, () => ({
          type: "AssignPerson" as const,
          userId: "user-1",
        })),
      }),
    ).rejects.toMatchObject({ kind: "validation" });
    await expect(
      api.create(workspaceId, { ...base, actions: [] }),
    ).rejects.toMatchObject({ kind: "validation" });
  });

  it("closes the rules to a member who does not manage the workspace", async () => {
    const api = setup("viewer");
    await expect(api.list(workspaceId, boardId)).rejects.toMatchObject({
      kind: "forbidden",
    });
  });

  it("starts the ERP board with two rules and a fixed run history, one run failed on its second action", async () => {
    const api = setup();
    const erp = mockIds.boards.erp;
    const rules = await api.list(workspaceId, erp);
    expect(rules.map((rule) => rule.version).sort()).toEqual([1, 2]);
    expect(rules.every((rule) => rule.enabled)).toBe(true);

    const review = rules.find((rule) => rule.version === 2)!;
    const runs = await api.runs(erp, review.id);
    expect(runs.length).toBeGreaterThanOrEqual(4);
    expect(runs.map((run) => run.createdAt)).toEqual(
      [...runs.map((run) => run.createdAt)].sort().reverse(),
    );
    expect(new Set(runs.map((run) => run.ruleVersion))).toEqual(
      new Set([1, 2]),
    );
    const failed = runs.filter((run) => run.status === "failed");
    expect(failed).toHaveLength(1);
    expect(failed[0]?.steps.map((step) => step.status)).toEqual([
      "succeeded",
      "failed",
    ]);
    expect(failed[0]?.steps[1]?.error).toBeTruthy();
    expect(
      runs
        .filter((run) => run.status === "succeeded")
        .every((run) => run.steps.every((s) => s.status === "succeeded")),
    ).toBe(true);
  });

  it("cancels a queued run, and refuses a run that already started or finished and a run that does not exist", async () => {
    const api = setup();
    const erp = mockIds.boards.erp;
    const review = (await api.list(workspaceId, erp)).find(
      (rule) => rule.version === 2,
    )!;
    const runs = await api.runs(erp, review.id);
    const queued = runs.find((run) => run.status === "queued")!;
    const finished = runs.find((run) => run.status === "succeeded")!;
    expect(queued).toBeDefined();

    await api.cancelRun(workspaceId, erp, review.id, queued.id);
    const after = await api.runs(erp, review.id);
    expect(after.find((run) => run.id === queued.id)?.status).toBe("cancelled");

    await expect(
      api.cancelRun(workspaceId, erp, review.id, finished.id),
    ).rejects.toMatchObject({ kind: "conflict" });
    await expect(
      api.cancelRun(workspaceId, erp, review.id, "no-such-run"),
    ).rejects.toMatchObject({ kind: "not_found" });
  });

  it("closes the run cancel to a member who does not manage the workspace", async () => {
    const api = setup("viewer");
    const erp = mockIds.boards.erp;
    await expect(
      api.cancelRun(
        workspaceId,
        erp,
        "mock-automation-erp-review",
        "mock-execution-review-queued",
      ),
    ).rejects.toMatchObject({ kind: "forbidden" });
  });

  it("reruns the failed step as a new linked run, and refuses what the producer refuses", async () => {
    const api = setup();
    const erp = mockIds.boards.erp;
    const review = (await api.list(workspaceId, erp)).find(
      (rule) => rule.version === 2,
    )!;
    const before = await api.runs(erp, review.id);
    const failed = before.find((run) => run.status === "failed")!;
    expect(review.enabled).toBe(true);

    // Only the step the run stopped at can be rerun.
    await expect(
      api.rerunStep(workspaceId, erp, review.id, failed.id, 0),
    ).rejects.toMatchObject({ ruleCode: "Automation_Rerun_NotRerunnable" });

    const id = await api.rerunStep(workspaceId, erp, review.id, failed.id, 1);
    const after = await api.runs(erp, review.id);
    expect(after.find((run) => run.id === id)).toMatchObject({
      status: "queued",
      rerunOfId: failed.id,
      rerunStep: 1,
    });
    // The original is never changed, and only one rerun runs at a time.
    expect(after.find((run) => run.id === failed.id)?.status).toBe("failed");
    await expect(
      api.rerunStep(workspaceId, erp, review.id, failed.id, 1),
    ).rejects.toMatchObject({ ruleCode: "Automation_Rerun_InProgress" });
  });

  it("refuses a rerun while the rule is off", async () => {
    const api = setup();
    const erp = mockIds.boards.erp;
    const review = (await api.list(workspaceId, erp)).find(
      (rule) => rule.version === 2,
    )!;
    const failed = (await api.runs(erp, review.id)).find(
      (run) => run.status === "failed",
    )!;
    await api.setEnabled(workspaceId, erp, review.id, false, review.version);
    await expect(
      api.rerunStep(workspaceId, erp, review.id, failed.id, 1),
    ).rejects.toMatchObject({ ruleCode: "Automation_Rerun_RuleNotActive" });
  });

  it("closes the rerun to a member who does not manage the workspace", async () => {
    const api = setup("viewer");
    await expect(
      api.rerunStep(
        workspaceId,
        mockIds.boards.erp,
        "mock-automation-erp-review",
        "mock-execution-review-2",
        1,
      ),
    ).rejects.toMatchObject({ kind: "forbidden" });
  });

  it("makes a rule of the whole workspace that calls a webhook and lists it among every board's rules", async () => {
    const api = setup();
    const id = await api.createWebhookRule(workspaceId, {
      name: "Tell n8n",
      trigger: "ItemCreated",
      webhookPath: "sales/new",
    });
    const rules = await api.listAll(workspaceId);
    expect(rules.find((rule) => rule.id === id)).toMatchObject({
      boardId: null,
      enabled: false,
      webhookPath: "sales/new",
      actionTypes: ["Webhook"],
    });
    // The board's own rules are in the same list.
    expect(rules.some((rule) => rule.boardId === mockIds.boards.erp)).toBe(
      true,
    );
    await api.setEnabled(workspaceId, null, id, true, 1);
    expect(
      (await api.listAll(workspaceId)).find((r) => r.id === id)?.enabled,
    ).toBe(true);
  });
});

describe("test-running a rule in the mock world", () => {
  const rule = {
    name: "Hand over",
    trigger: "ItemCreated" as const,
    boardId,
    conditions: [],
    actions: [
      { type: "ChangeStatus" as const, optionId: "option-1" },
      { type: "AssignPerson" as const, userId: "user-1" },
    ],
  };

  it("lists the steps for a sample card and creates no run, even for a rule that is off", async () => {
    const api = setup();
    const id = await api.create(workspaceId, rule);
    const result = await api.testRun(workspaceId, boardId, id, "item-1");
    expect(result.outcome).toBe("would-run");
    expect(result.steps.map((step) => [step.type, step.outcome])).toEqual([
      ["ChangeStatus", "would-run"],
      ["AssignPerson", "would-run"],
    ]);
    expect(await api.runs(boardId, id)).toEqual([]);
  });

  it("needs the sample card for a board rule, and closes to a member who cannot manage the board's rules", async () => {
    const api = setup();
    const id = await api.create(workspaceId, rule);
    await expect(
      api.testRun(workspaceId, boardId, id, null),
    ).rejects.toMatchObject({ ruleCode: "Automation_Test_ItemRequired" });
    await expect(
      setup("viewer").testRun(workspaceId, boardId, id, "item-1"),
    ).rejects.toMatchObject({ kind: "forbidden" });
  });
});

describe("running a manual rule by hand in the mock world", () => {
  const manual = {
    name: "Hand over",
    trigger: "Manual" as const,
    boardId,
    conditions: [],
    actions: [{ type: "ChangeStatus" as const, optionId: "option-1" }],
  };

  it("lists only an active manual rule of the board and one press makes one queued run", async () => {
    const api = setup();
    const id = await api.create(workspaceId, manual);
    expect(await api.listManual(workspaceId, boardId, "item-1")).toEqual([]);

    await api.setEnabled(workspaceId, boardId, id, true, 1);
    expect(await api.listManual(workspaceId, boardId, "item-1")).toEqual([
      { id, name: "Hand over" },
    ]);

    const run = await api.runManual(workspaceId, id, "item-1");
    expect(run).toMatchObject({ status: "queued", reason: null });
    expect(await api.runs(boardId, id)).toHaveLength(1);
  });

  it("refuses a manual rule without a board, a rule that is off, and a person who cannot edit the item", async () => {
    const api = setup();
    await expect(
      api.create(workspaceId, { ...manual, boardId: undefined as never }),
    ).rejects.toBeDefined();

    const id = await api.create(workspaceId, manual);
    await expect(
      api.runManual(workspaceId, id, "item-1"),
    ).rejects.toMatchObject({ ruleCode: "Automation_Manual_RuleNotActive" });

    const viewer = setup("viewer");
    await expect(
      viewer.listManual(workspaceId, boardId, "item-1"),
    ).rejects.toMatchObject({ kind: "forbidden" });
    await expect(
      viewer.runManual(workspaceId, id, "item-1"),
    ).rejects.toMatchObject({ kind: "forbidden" });
  });
});
