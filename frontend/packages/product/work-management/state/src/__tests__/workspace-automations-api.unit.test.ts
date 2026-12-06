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
});
