import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import {
  createWorkReportApi,
  type WorkReportApiClient,
} from "../../../../../apps/web/src/routes/workspaces/$workspaceId/reports/work-report-api";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;

function setup(persona: MockPersona = "owner") {
  const store = new MockStore({ ...defaultConfig, persona });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return {
    store,
    api: createWorkReportApi(client.api as unknown as WorkReportApiClient),
  };
}

describe("work reports in the mock world", () => {
  it("reports the whole workspace with eight weeks and a status split that adds up", async () => {
    const { api } = setup();
    const report = await api.workspace(workspaceId, null, 8);

    expect(report.total).toBeGreaterThan(0);
    expect(report.open + report.done).toBe(report.total);
    expect(report.completedPerWeek).toHaveLength(8);
    expect(
      report.byStatus
        .filter((s) => s.category !== "None")
        .reduce((sum, s) => sum + s.count, 0),
    ).toBe(report.total);
    expect(report.byAssignee.reduce((sum, a) => sum + a.items, 0)).toBe(
      report.total,
    );
  });

  it("covers the period asked for, for the workspace and for one board", async () => {
    const { api } = setup();
    for (const weeks of [1, 4, 12, 26]) {
      const all = await api.workspace(workspaceId, null, weeks);
      expect(all.completedPerWeek).toHaveLength(weeks);
      const one = await api.board(mockIds.boards.erp, weeks);
      expect(one.completedPerWeek).toHaveLength(weeks);
    }
  });

  it("refuses a period outside one to twenty-six weeks", async () => {
    const { api } = setup();
    await expect(api.workspace(workspaceId, null, 0)).rejects.toMatchObject({
      status: 422,
    });
    await expect(api.workspace(workspaceId, null, 27)).rejects.toMatchObject({
      status: 422,
    });
    await expect(api.board(mockIds.boards.erp, 520)).rejects.toMatchObject({
      status: 422,
    });
  });

  it("reports one board, which is a part of the workspace figures", async () => {
    const { api, store } = setup();
    const board = store
      .getBoards(workspaceId)
      .find((b) => b.id === mockIds.boards.erp);
    expect(board).toBeDefined();
    const one = await api.board(mockIds.boards.erp, 8);
    const all = await api.workspace(workspaceId, null, 8);
    expect(one.total).toBeGreaterThan(0);
    expect(one.total).toBeLessThanOrEqual(all.total);
  });

  it("lets only an owner or admin narrow the workspace report to a department", async () => {
    const { api } = setup("viewer");
    await expect(
      api.workspace(workspaceId, mockIds.spaces.engineering, 8),
    ).rejects.toMatchObject({ kind: "forbidden" });
    await expect(api.workspace(workspaceId, null, 8)).resolves.toBeDefined();
  });

  it("reports how automation did: counts by outcome and failure class, 20 percent for two failed in ten, admin only", async () => {
    const { api, store } = setup();
    const at = new Date(
      store.getClock().now().getTime() - 3_600_000,
    ).toISOString();
    const run = (n: number, status: "Succeeded" | "Failed") => ({
      id: `mock-run-${n}`,
      workspaceId,
      ruleId: "mock-rule-report",
      status,
      attemptCount: 1,
      payload: null,
      error: status === "Failed" ? "boom" : null,
      failureClass: status === "Failed" ? "TargetGone" : null,
      createdAt: at,
      ruleVersion: 1,
      steps: [],
    });
    store.workspaceAutomations.seed(
      [
        {
          id: "mock-rule-report",
          workspaceId,
          boardId: null,
          name: "Report rule",
          triggerType: "ItemMovedToGroup",
          actionType: "Webhook",
          configuration: "{}",
          isEnabled: true,
          createdAt: at,
          updatedAt: null,
          executorUserId: null,
          disabledReason: null,
          triggerConfiguration: null,
          version: 1,
          actions: [],
          conditions: null,
          removed: false,
        },
      ],
      [
        ...Array.from({ length: 8 }, (_, n) => run(n, "Succeeded")),
        run(8, "Failed"),
        run(9, "Failed"),
      ],
    );

    const report = await api.automationRuns(workspaceId, 8, "mock-rule-report");
    expect(report).toMatchObject({ runs: 10, succeeded: 8, failed: 2 });
    expect(report.failureRatePercent).toBe(20);
    expect(report.failuresByCategory).toEqual([
      { category: "TargetGone", runs: 2 },
    ]);
    expect(
      (await api.automationRuns(workspaceId, 8, "mock-no-rule"))
        .failureRatePercent,
    ).toBeNull();
    await expect(
      setup("member").api.automationRuns(workspaceId, 8),
    ).rejects.toMatchObject({ status: 403 });
    await expect(api.automationRuns(workspaceId, 27)).rejects.toMatchObject({
      status: 422,
    });
  });
});
