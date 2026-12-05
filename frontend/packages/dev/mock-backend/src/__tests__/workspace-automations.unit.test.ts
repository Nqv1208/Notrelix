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

    await api.update(workspaceId, boardId, id, {
      name: "Park it",
      trigger: "ItemMovedToGroup",
      triggerGroupId: "group-2",
      conditions: [],
      actions: [{ type: "MoveItem", groupId: "group-3" }],
    });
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
});
