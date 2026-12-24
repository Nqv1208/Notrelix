import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import {
  createDashboardsApi,
  type DashboardLabels,
} from "../../../../../apps/web/src/routes/workspaces/$workspaceId/reports/dashboards-api";
import type { ReportsApiClient } from "../../../../../apps/web/src/routes/workspaces/$workspaceId/reports/reports-api";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { DASHBOARD_IDS } from "../state/mock-dashboards";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const ws = mockIds.workspaces.primary;
const labels = (manager: boolean): DashboardLabels => ({
  workspaceName: "Acme",
  privateLabel: "Only you",
  untitled: "Untitled",
  shareTarget: "Everyone",
  kindTitle: (kind) => kind,
  canShareWithWorkspace: () => manager,
});

function setup(
  persona: MockPersona = "owner",
  store = new MockStore({ ...defaultConfig, persona }),
) {
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return createDashboardsApi(
    client.api as unknown as ReportsApiClient,
    labels(persona === "owner" || persona === "admin"),
  );
}

describe("dashboards in the mock world", () => {
  it("lists a person's own and the shared dashboards, and the archived ones apart", async () => {
    const { reports } = await setup().list(ws);
    expect(
      reports
        .filter((r) => !r.archived)
        .map((r) => r.id)
        .sort(),
    ).toEqual(
      [DASHBOARD_IDS.erp, DASHBOARD_IDS.mine, DASHBOARD_IDS.team].sort(),
    );
    expect(reports.filter((r) => r.archived).map((r) => r.id)).toEqual([
      DASHBOARD_IDS.old,
    ]);
  });

  it("shows a member only what is shared with the workspace, never another person's private or archived one", async () => {
    const { reports } = await setup("member").list(ws);
    expect(reports.map((r) => r.id).sort()).toEqual(
      [DASHBOARD_IDS.erp, DASHBOARD_IDS.team].sort(),
    );
    await expect(
      setup("member").get(ws, DASHBOARD_IDS.mine, null),
    ).rejects.toMatchObject({ status: 404 });
    await expect(
      setup("member").get(ws, DASHBOARD_IDS.old, null),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("counts a widget over the boards the viewer may read, and flags the rest without a count", async () => {
    const report = await setup().get(ws, DASHBOARD_IDS.team, null);
    const mixed = report.widgets.find((w) => w.id === "mock-dwidget-mixed")!;
    expect(mixed.kind).toBe("status");
    expect(mixed.someBoardsHidden).toBe(true);
    const none = report.widgets.find((w) => w.id === "mock-dwidget-none")!;
    expect(none.kind).toBe("unavailable");
    expect(report.someBoardsHidden).toBe(true);
    expect(report.excludedBoardCount).toBe(0);
  });

  it("lets only the owner change a dashboard: a member's write answers like a made-up id", async () => {
    await expect(
      setup("member").rename(ws, DASHBOARD_IDS.erp, "Mine now"),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("creates, renames, adds a widget of each kind, archives, restores and deletes", async () => {
    const api = setup();
    const made = await api.create(ws);
    expect(made).toMatchObject({ name: "Untitled", access: "edit" });
    await api.rename(ws, made.id, "Quý 4");
    for (const [index, kind] of [
      "ItemsByStatus",
      "CompletedVsCreated",
      "OpenItemsPerAssignee",
      "OverdueItems",
    ].entries()) {
      const { widget } = await api.addWidget(ws, made.id, {
        id: `x${index}`,
        kind,
        size: "wide",
        title: kind,
        config: { scope: { boardIds: [mockIds.boards.erp] }, weeks: 8 },
      });
      expect(widget).not.toBeNull();
      expect(widget?.kind).not.toBe("unavailable");
    }
    const archived = await api.archive(ws, made.id);
    expect(archived.archived).toBe(true);
    await expect(
      api.addWidget(ws, made.id, {
        id: "late",
        kind: "ItemsByStatus",
        size: "half",
        title: "Late",
        config: { scope: {}, weeks: 8 },
      }),
    ).rejects.toMatchObject({ status: 409 });
    expect((await api.restore(ws, made.id)).archived).toBe(false);
    await api.remove(ws, made.id);
    await expect(api.get(ws, made.id, null)).rejects.toMatchObject({
      status: 404,
    });
  });

  it("refuses a config outside the contract and a board the owner cannot read", async () => {
    const api = setup();
    const spec = (config: unknown) => ({
      id: "x",
      kind: "ItemsByStatus",
      size: "half" as const,
      title: "T",
      config: config as never,
    });
    await expect(
      api.addWidget(ws, DASHBOARD_IDS.mine, spec({ scope: {}, weeks: 5 })),
    ).rejects.toMatchObject({ status: 422 });
    await expect(
      api.addWidget(
        ws,
        DASHBOARD_IDS.mine,
        spec({ scope: {}, weeks: 8, extra: true }),
      ),
    ).rejects.toMatchObject({ status: 422 });
    await expect(
      api.addWidget(
        ws,
        DASHBOARD_IDS.mine,
        spec({ scope: { boardIds: ["nope"] }, weeks: 8 }),
      ),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("shares with the workspace for an owner or admin and refuses a member's own dashboard", async () => {
    const api = setup();
    const shared = await api.saveSharing(ws, DASHBOARD_IDS.mine, [ws]);
    expect(shared.scope.id).toBe(ws);
    expect((await api.saveSharing(ws, DASHBOARD_IDS.mine, [])).scope.id).toBe(
      "private",
    );
    const member = setup("member");
    const made = await member.create(ws);
    await expect(member.saveSharing(ws, made.id, [ws])).rejects.toMatchObject({
      status: 403,
    });
  });

  it("names the Metric each widget shows, reads a schema 1 config as version 1 and refuses a Metric version that is not released", async () => {
    const api = setup();
    const opened = await api.get(ws, DASHBOARD_IDS.team, null);
    expect(opened.widgets.length).toBeGreaterThan(0);
    expect(opened.widgets.every((w) => w.definition?.version === 1)).toBe(true);

    const store = new MockStore({ ...defaultConfig, persona: "owner" });
    const fetchImpl = createMockFetch(store);
    const base = `http://localhost:8000/api/v1/workspaces/${ws}/dashboards/${DASHBOARD_IDS.mine}`;
    const add = async (config: unknown) => {
      const detail = (await (await fetchImpl(base)).json()) as {
        version: number;
      };
      return fetchImpl(`${base}/widgets`, {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({
          expectedVersion: detail.version,
          title: "Late",
          type: 3,
          config,
          x: 0,
          y: 40,
          w: 6,
          h: 4,
        }),
      });
    };
    const v1 = await add({ scope: {}, weeks: 8 });
    const v2 = await add({
      schemaVersion: 2,
      metricVersion: 1,
      scope: {},
      weeks: 8,
    });
    const unreleased = await add({
      schemaVersion: 2,
      metricVersion: 2,
      scope: {},
      weeks: 8,
    });
    const noSchema = await add({ metricVersion: 1, scope: {}, weeks: 8 });
    expect([v1.status, v2.status]).toEqual([201, 201]);
    expect(unreleased.status).toBe(422);
    expect(noSchema.status).toBe(422);
  });

  it("starts an empty dashboard from a layout and lists the items behind a workload row, the same number the row counts", async () => {
    const api = setup();
    const created = await api.create(ws);
    const laid = await api.applyLayout(ws, created.id, "team");
    expect(laid.widgets.map((w) => w.spec.kind).sort()).toEqual([
      "ItemsByStatus",
      "OpenItemsPerAssignee",
      "OverdueItems",
    ]);
    const workload = laid.widgets.find((w) => w.kind === "workload")!;
    const row = workload.kind === "workload" ? workload.rows[0]! : null;
    expect(row).not.toBeNull();
    const list = await api.drilldown(ws, created.id, row!.key);
    expect(list.board).toBeNull();
    expect(list.total).toBe(row!.open);
    expect(list.items.length).toBe(Math.min(row!.open, 50));
    await expect(
      api.drilldown(ws, created.id, `${laid.widgets[2]!.id}:none`),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("builds a dashboard file in the background: queued, running, then a completed job with its file", async () => {
    const api = setup();
    const started = await api.startExport(ws, DASHBOARD_IDS.team, "csv");
    expect(started.status).toBe("queued");
    const [, exportId] = started.id.split(":");
    expect((await api.getExport(ws, started.id)).status).toBe("running");
    const done = await api.getExport(ws, started.id);
    expect(done).toMatchObject({ status: "done" });
    expect(done.filename).toMatch(/\.csv$/);
    expect(exportId).toBeTruthy();
    // A dashboard the caller cannot open cannot be exported.
    await expect(
      setup("member").startExport(ws, DASHBOARD_IDS.mine, "csv"),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("duplicates a dashboard into a private copy the caller owns and leaves the original alone", async () => {
    const api = setup("member");
    const copy = await api.duplicate(ws, DASHBOARD_IDS.team, "Team (copy)");
    expect(copy.id).not.toBe(DASHBOARD_IDS.team);
    expect(copy.name).toBe("Team (copy)");
    expect(copy.access).toBe("edit");
    expect(copy.widgets.length).toBeGreaterThan(0);
    const original = await api.get(ws, DASHBOARD_IDS.team, null);
    expect(original.name).not.toBe("Team (copy)");
    expect(original.widgets.map((w) => w.id)).not.toContain(
      copy.widgets[0]!.id,
    );
    // Private to the member: the owner persona cannot open it.
    await expect(setup("owner").get(ws, copy.id, null)).rejects.toMatchObject({
      status: 404,
    });
    // A dashboard the caller cannot open answers like a made-up id.
    await expect(
      api.duplicate(ws, DASHBOARD_IDS.mine, "Nope"),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("schedules a dashboard for its owner: the next slot is on the mock clock, a private dashboard goes to its owner alone, and anyone else is answered like a made-up id", async () => {
    const api = setup();
    const created = await api.createSchedule(ws, DASHBOARD_IDS.mine, "weekly", [
      mockIds.users.owner,
    ]);
    expect(created.cadence).toBe("weekly");
    expect(new Date(created.nextRunAt).getUTCDay()).toBe(1);
    expect(new Date(created.nextRunAt).getUTCHours()).toBe(6);
    expect(await api.listSchedules(ws, DASHBOARD_IDS.mine)).toHaveLength(1);
    await expect(
      api.createSchedule(ws, DASHBOARD_IDS.mine, "daily", ["someone-else"]),
    ).rejects.toMatchObject({ status: 422 });
    await expect(
      api.createSchedule(ws, DASHBOARD_IDS.mine, "weekly", []),
    ).rejects.toMatchObject({ status: 422 });
    await expect(
      setup("member").listSchedules(ws, DASHBOARD_IDS.mine),
    ).rejects.toMatchObject({ status: 404 });
    await api.deleteSchedule(ws, DASHBOARD_IDS.mine, created.id);
    expect(await api.listSchedules(ws, DASHBOARD_IDS.mine)).toHaveLength(0);
    await expect(
      api.deleteSchedule(ws, DASHBOARD_IDS.mine, created.id),
    ).rejects.toMatchObject({ status: 404 });
  });

  it("keeps a dashboard's figures as they were, once per minute, and says when a counted board is gone", async () => {
    const store = new MockStore({ ...defaultConfig, persona: "owner" });
    const api = setup("owner", store);
    const id = DASHBOARD_IDS.erp;
    const stored = await api.captureSnapshots(ws, id);
    expect(stored).toBeGreaterThan(0);
    expect(await api.captureSnapshots(ws, id)).toBe(0);
    const { items, nextCursor } = await api.listSnapshots(ws, id);
    expect(items).toHaveLength(stored);
    expect(nextCursor).toBeNull();

    const read = () =>
      Promise.all(items.map((row) => api.getSnapshot(ws, id, row.id!)));
    const before = await read();
    expect(before.map((snapshot) => snapshot.notes)).toEqual(
      items.map(() => []),
    );
    for (const board of store.getBoards(ws)) store.deleteBoard(board.id);

    const after = await read();
    expect(after.map((snapshot) => snapshot.figures)).toEqual(
      before.map((snapshot) => snapshot.figures),
    );
    expect(after.map((snapshot) => snapshot.notes)).toEqual(
      items.map(() => ["SourceDeleted"]),
    );
    await expect(setup("member").listSnapshots(ws, id)).rejects.toMatchObject({
      status: 404,
    });
  });
});
