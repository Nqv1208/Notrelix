import { describe, expect, it, vi } from "vitest";
import {
  createDashboardsApi,
  placesOf,
  reportOf,
  sizeOfPlace,
  widgetOf,
  type DashboardLabels,
} from "../routes/workspaces/$workspaceId/reports/dashboards-api";
import type { ReportsApiClient } from "../routes/workspaces/$workspaceId/reports/reports-api";

const WS = "ws-1";
const labels = (manager: boolean): DashboardLabels => ({
  workspaceName: "Acme",
  privateLabel: "Only you",
  untitled: "Untitled",
  shareTarget: "Everyone in Acme",
  kindTitle: (kind) => `Title of ${kind}`,
  canShareWithWorkspace: () => manager,
});

const widget = (over: Record<string, unknown>) =>
  ({
    id: "w1",
    title: "T",
    type: "ItemsByStatus",
    config: { scope: {}, weeks: 8 },
    x: 0,
    y: 0,
    w: 4,
    h: 3,
    figures: {
      state: "Ready",
      someBoardsHidden: false,
      boardCount: 1,
      generatedAt: "2026-12-06T03:00:00Z",
    },
    ...over,
  }) as never;

describe("widgetOf: the four kinds, drawn from the viewer's figures", () => {
  it("carries the Metric version the widget shows and the newest released one", () => {
    const drawn = widgetOf(
      widget({
        metric: { id: "overdue-items", version: 1, latestVersion: 2 },
        figures: { state: "Ready", total: 0, byStatus: [] },
      }),
    );
    expect(drawn.definition).toEqual({ version: 1, latestVersion: 2 });
  });

  it("draws items by status as four buckets that add up, counting an item with no status as to do", () => {
    const drawn = widgetOf(
      widget({
        figures: {
          state: "Ready",
          total: 6,
          byStatus: [
            { category: "Todo", count: 1 },
            { category: "None", count: 2 },
            { category: "InProgress", count: 1 },
            { category: "Review", count: 1 },
            { category: "Done", count: 1 },
          ],
        },
      }),
    );
    expect(drawn).toMatchObject({
      kind: "status",
      total: 6,
      counts: { todo: 3, doing: 1, review: 1, done: 1 },
    });
  });

  it("draws completed against created per week with a Monday day, not an instant", () => {
    const drawn = widgetOf(
      widget({
        type: "CompletedVsCreated",
        w: 8,
        figures: {
          state: "Ready",
          weeks: [
            { weekStart: "2026-11-30T00:00:00Z", completed: 2, created: 5 },
          ],
        },
      }),
    );
    expect(drawn).toMatchObject({
      kind: "flow",
      weeks: [{ from: "2026-11-30", completed: 2, created: 5 }],
      max: 5,
    });
  });

  it("draws open items per person and keeps the unassigned row without a person", () => {
    const drawn = widgetOf(
      widget({
        type: "OpenItemsPerAssignee",
        x: 8,
        figures: {
          state: "Ready",
          byAssignee: [
            { userId: "u1", name: "An", items: 4, open: 3, overdue: 1 },
            { userId: null, name: null, items: 2, open: 2, overdue: 0 },
            { userId: "u2", name: "Bo", items: 1, open: 0, overdue: 0 },
          ],
        },
      }),
    );
    expect(drawn).toMatchObject({ kind: "workload", total: 5, max: 3 });
    expect(drawn.kind === "workload" && drawn.rows.map((r) => r.key)).toEqual([
      "w1:u1",
      "w1:none",
    ]);
  });

  it("draws a source that could not be read as unavailable for a reason, never as a zero, and keeps the denied case apart", () => {
    const failed = widgetOf(
      widget({
        figures: { state: "Unavailable", generatedAt: "2026-12-06T00:00:00Z" },
      }),
    );
    const denied = widgetOf(widget({ figures: { state: "NoReadableBoards" } }));
    expect(failed).toMatchObject({ kind: "unavailable", reason: "failed" });
    expect(denied).toMatchObject({ kind: "unavailable", reason: "denied" });
  });

  it("draws overdue items with their board and the total the server counted", () => {
    const drawn = widgetOf(
      widget({
        type: "OverdueItems",
        w: 8,
        figures: {
          state: "Ready",
          generatedAt: "2026-12-06T00:00:00Z",
          overdueTotal: 31,
          overdue: [
            {
              itemId: "i1",
              boardId: "b1",
              boardTitle: "ERP",
              itemKey: "ERP-1",
              name: "Fix",
              dueAt: "2026-12-04T00:00:00Z",
            },
          ],
        },
      }),
    );
    expect(drawn).toMatchObject({
      kind: "table",
      total: 31,
      items: [
        { key: "ERP-1", boardName: "ERP", overdueDays: 2, statusLabel: "" },
      ],
    });
  });

  it("draws no figure, never a zero, when the viewer may read none of the boards, and flags hidden boards without a count", () => {
    const none = widgetOf(
      widget({
        figures: { state: "NoReadableBoards", someBoardsHidden: true },
      }),
    );
    expect(none.kind).toBe("unavailable");
    expect(none.someBoardsHidden).toBe(true);
    const some = widgetOf(
      widget({
        figures: {
          state: "Ready",
          someBoardsHidden: true,
          total: 1,
          byStatus: [],
        },
      }),
    );
    expect(some.someBoardsHidden).toBe(true);
    expect(JSON.stringify(some)).not.toMatch(/hiddenCount|excluded/);
  });
});

describe("the 12-column grid", () => {
  it("reads the right third as the side column and a narrow main widget as half", () => {
    expect(sizeOfPlace({ x: 8, w: 4 })).toBe("side");
    expect(sizeOfPlace({ x: 0, w: 8 })).toBe("wide");
    expect(sizeOfPlace({ x: 0, w: 12 })).toBe("wide");
    expect(sizeOfPlace({ x: 4, w: 4 })).toBe("half");
  });

  it("places two halves on one row, wide widgets under them and side widgets in the last four columns, inside 12", () => {
    const places = placesOf([
      { id: "a", size: "half", h: 3 },
      { id: "b", size: "half", h: 3 },
      { id: "c", size: "wide", h: 4 },
      { id: "d", size: "side", h: 5 },
      { id: "e", size: "side", h: 2 },
    ]);
    expect(places.get("a")).toEqual({ x: 0, y: 0, w: 4, h: 3 });
    expect(places.get("b")).toEqual({ x: 4, y: 0, w: 4, h: 3 });
    expect(places.get("c")).toEqual({ x: 0, y: 3, w: 8, h: 4 });
    expect(places.get("d")).toEqual({ x: 8, y: 0, w: 4, h: 5 });
    expect(places.get("e")).toEqual({ x: 8, y: 5, w: 4, h: 2 });
    for (const place of places.values())
      expect(place.x + place.w).toBeLessThanOrEqual(12);
  });
});

describe("reportOf", () => {
  const detail = (over: Record<string, unknown> = {}) =>
    ({
      id: "d1",
      name: "Board",
      visibility: "Workspace",
      status: "Active",
      ownerUserId: "u1",
      ownerName: "An",
      isOwner: false,
      version: 3,
      createdAt: "2026-12-01T00:00:00Z",
      updatedAt: null,
      widgets: [
        widget({
          figures: { state: "Ready", someBoardsHidden: true, total: 0 },
        }),
      ],
      ...over,
    }) as never;

  it("lets a viewer read a shared dashboard and says boards are hidden without a count", () => {
    const report = reportOf(WS, detail(), labels(false));
    expect(report).toMatchObject({
      access: "view",
      archived: false,
      someBoardsHidden: true,
      excludedBoardCount: 0,
      sharedWith: ["Acme"],
      scope: { id: WS, label: "Acme" },
    });
  });

  it("marks an archived dashboard of its owner: the owner keeps the access to restore it", () => {
    const report = reportOf(
      WS,
      detail({ status: "Archived", isOwner: true, visibility: "Private" }),
      labels(true),
    );
    expect(report).toMatchObject({
      archived: true,
      access: "edit",
      scope: { id: "private", label: "Only you" },
    });
  });
});

function fake(handlers: Record<string, (body?: unknown) => unknown>) {
  const calls: { method: string; url: string; body?: unknown }[] = [];
  const run = (method: string) => async (url: string, body?: unknown) => {
    calls.push({ method, url, body: method === "GET" ? undefined : body });
    const key = `${method} ${url.split("?")[0]}`;
    const handler = handlers[key];
    if (!handler) throw new Error(`unexpected ${key}`);
    return handler(body);
  };
  const client = {
    get: run("GET"),
    post: run("POST"),
    put: run("PUT"),
    patch: run("PATCH"),
    delete: async (url: string) => run("DELETE")(url),
    getBlob: async (url: string) => run("GET")(url) as Promise<Blob>,
  } as unknown as ReportsApiClient;
  return { client, calls };
}

const D = `/workspaces/${WS}/dashboards`;

describe("createDashboardsApi", () => {
  it("duplicates by posting the new title to the dashboard's duplicate route and opens the copy", async () => {
    const { client, calls } = fake({
      [`POST ${D}/d1/duplicate`]: () => "d2",
      [`GET ${D}/d2`]: () => ({
        id: "d2",
        name: "Weekly (copy)",
        status: "Active",
        visibility: "Private",
        isOwner: true,
        version: 1,
        widgets: [],
      }),
    });
    const copy = await createDashboardsApi(client, labels(true)).duplicate(
      WS,
      "d1",
      "Weekly (copy)",
    );
    expect(copy).toMatchObject({
      id: "d2",
      name: "Weekly (copy)",
      access: "edit",
    });
    expect(calls[0]).toMatchObject({
      method: "POST",
      url: `${D}/d1/duplicate`,
      body: { name: "Weekly (copy)" },
    });
  });

  it("lists active and archived dashboards and follows the cursor", async () => {
    const pages: Record<string, unknown> = {
      "": {
        items: [{ id: "a", isOwner: true, status: "Active" }],
        hasNextPage: true,
        nextCursor: "c1",
      },
      c1: {
        items: [
          {
            id: "b",
            isOwner: false,
            status: "Active",
            visibility: "Workspace",
          },
        ],
        hasNextPage: false,
      },
    };
    const { client, calls } = fake({
      [`GET ${D}`]: () => {
        const url = calls[calls.length - 1]!.url;
        if (url.includes("archived=true"))
          return {
            items: [{ id: "z", isOwner: true, status: "Archived" }],
            hasNextPage: false,
          };
        return pages[new URL(url, "http://x").searchParams.get("cursor") ?? ""];
      },
    });
    const { reports } = await createDashboardsApi(client, labels(false)).list(
      WS,
    );
    expect(reports.map((r) => [r.id, r.archived, r.mine])).toEqual([
      ["a", false, true],
      ["b", false, false],
      ["z", true, true],
    ]);
  });

  it("reads the spaces of the add-widget picker from the paged tree, every page, and drops archived ones", async () => {
    const { client, calls } = fake({
      [`GET /workspaces/${WS}/boards`]: () => [
        { id: "b1", title: "Board one", isArchived: false },
        { id: "b2", title: "Old", isArchived: true },
      ],
      [`GET /workspaces/${WS}/metrics`]: () => ({
        metrics: [
          {
            id: "overdue-items",
            version: 1,
            name: "Overdue items",
            meaning: "Open Items past their due time.",
            unit: "count",
            freshness: "Live",
          },
        ],
      }),
      [`GET /workspaces/${WS}/spaces/tree`]: () =>
        calls.at(-1)!.url.includes("cursor=c1")
          ? { items: [{ id: "s2", name: "Two" }], nextCursor: null }
          : {
              items: [
                { id: "s1", name: "One" },
                { id: "s3", name: "Gone", isArchived: true },
              ],
              nextCursor: "c1",
            },
    });
    const options = await createDashboardsApi(
      client,
      labels(false),
    ).widgetOptions(WS);
    expect(options.boards.map((b) => b.id)).toEqual(["b1"]);
    expect(options.spaces).toEqual([
      { id: "s1", name: "One" },
      { id: "s2", name: "Two" },
    ]);
    expect(options.catalog).toEqual([
      {
        id: "overdue-items",
        version: 1,
        name: "Overdue items",
        meaning: "Open Items past their due time.",
        unit: "count",
        freshness: "Live",
      },
    ]);
  });

  it("renames with the version it just read and reads the dashboard again", async () => {
    const { client, calls } = fake({
      [`GET ${D}/d1`]: () => ({
        id: "d1",
        name: "New",
        version: 7,
        status: "Active",
        widgets: [],
      }),
      [`PUT ${D}/d1`]: () => undefined,
    });
    await createDashboardsApi(client, labels(true)).rename(WS, "d1", "New");
    const put = calls.find((c) => c.method === "PUT")!;
    expect(put.body).toEqual({ name: "New", expectedVersion: 7 });
  });

  it("adds a widget with the numeric kind, the config contract and a place inside the grid below the column", async () => {
    const { client, calls } = fake({
      [`GET ${D}/d1`]: () => ({
        id: "d1",
        version: 4,
        status: "Active",
        isOwner: true,
        widgets: [
          {
            id: "w1",
            type: "ItemsByStatus",
            x: 0,
            y: 0,
            w: 8,
            h: 4,
            figures: { state: "Ready" },
          },
          {
            id: "w2",
            type: "OverdueItems",
            x: 8,
            y: 0,
            w: 4,
            h: 5,
            figures: { state: "Ready" },
          },
        ],
      }),
      [`POST ${D}/d1/widgets`]: () => "w3",
    });
    const result = await createDashboardsApi(client, labels(true)).addWidget(
      WS,
      "d1",
      {
        id: "x",
        kind: "CompletedVsCreated",
        size: "side",
        title: "Flow",
        config: { scope: { boardIds: ["b1"] }, weeks: 12 },
      },
    );
    const post = calls.find((c) => c.method === "POST")!;
    expect(post.body).toEqual({
      title: "Flow",
      type: 1,
      config: { scope: { boardIds: ["b1"] }, weeks: 12 },
      x: 8,
      y: 5,
      w: 4,
      h: 4,
      expectedVersion: 4,
    });
    expect(result.widget).toBeNull();
  });

  it("saves a layout by removing the dropped widget and moving only what moved", async () => {
    const widgets = [
      {
        id: "a",
        type: "ItemsByStatus",
        x: 0,
        y: 0,
        w: 4,
        h: 3,
        figures: { state: "Ready" },
      },
      {
        id: "b",
        type: "ItemsByStatus",
        x: 4,
        y: 0,
        w: 4,
        h: 3,
        figures: { state: "Ready" },
      },
      {
        id: "c",
        type: "OverdueItems",
        x: 0,
        y: 6,
        w: 8,
        h: 5,
        figures: { state: "Ready" },
      },
    ];
    const { client, calls } = fake({
      [`GET ${D}/d1`]: () => ({
        id: "d1",
        version: 2,
        status: "Active",
        widgets,
      }),
      [`DELETE ${D}/d1/widgets/b`]: () => undefined,
      [`PUT ${D}/d1/widgets/c/position`]: () => undefined,
    });
    await createDashboardsApi(client, labels(true)).saveWidgets(WS, "d1", [
      { id: "a", kind: "ItemsByStatus", size: "half" },
      { id: "c", kind: "OverdueItems", size: "wide" },
    ]);
    const writes = calls.filter((c) => c.method !== "GET");
    expect(writes.map((c) => `${c.method} ${c.url.split("?")[0]}`)).toEqual([
      `DELETE ${D}/d1/widgets/b`,
      `PUT ${D}/d1/widgets/c/position`,
    ]);
    expect(writes[1]!.body).toMatchObject({
      x: 0,
      y: 3,
      w: 8,
      h: 5,
      expectedVersion: 2,
    });
  });

  it("offers Workspace sharing only to a manager, and sends Workspace as 1 and Private as 0", async () => {
    const owned = {
      id: "d1",
      version: 2,
      status: "Active",
      isOwner: true,
      visibility: "Private",
      widgets: [],
    };
    const { client, calls } = fake({
      [`GET ${D}/d1`]: () => owned,
      [`PUT ${D}/d1/visibility`]: () => undefined,
    });
    const member = await createDashboardsApi(client, labels(false)).getSharing(
      WS,
      "d1",
    );
    expect(member).toMatchObject({
      canEdit: false,
      needsManager: true,
      selected: [],
    });
    const admin = await createDashboardsApi(client, labels(true)).getSharing(
      WS,
      "d1",
    );
    expect(admin).toMatchObject({ canEdit: true, needsManager: false });
    await createDashboardsApi(client, labels(true)).saveSharing(WS, "d1", [WS]);
    await createDashboardsApi(client, labels(true)).saveSharing(WS, "d1", []);
    const bodies = calls.filter((c) => c.method === "PUT").map((c) => c.body);
    expect(bodies).toEqual([
      { visibility: 1, expectedVersion: 2 },
      { visibility: 0, expectedVersion: 2 },
    ]);
  });

  it("creates a dashboard with a name, then opens it", async () => {
    const { client, calls } = fake({
      [`POST ${D}`]: () => "new-id",
      [`GET ${D}/new-id`]: () => ({
        id: "new-id",
        name: "Untitled",
        version: 1,
        status: "Active",
        isOwner: true,
        widgets: [],
      }),
    });
    const report = await createDashboardsApi(client, labels(true)).create(WS);
    expect(calls[0]!.body).toEqual({ name: "Untitled" });
    expect(report.id).toBe("new-id");
  });

  it("reloads by reading the dashboard again", async () => {
    const { client, calls } = fake({
      [`GET ${D}/d1`]: () => ({ id: "d1", name: "N", version: 3, widgets: [] }),
    });
    const report = await createDashboardsApi(client, labels(true)).refresh(
      WS,
      "d1",
    );
    expect(report).toMatchObject({ id: "d1", version: 3 });
    expect(calls.map((c) => c.method)).toEqual(["GET"]);
  });

  it("moves the data time forward when the dashboard is reloaded", async () => {
    let generatedAt = "2026-12-13T08:00:00.000Z";
    const { client } = fake({
      [`GET ${D}/d1`]: () => ({
        id: "d1",
        name: "N",
        version: 3,
        widgets: [
          { id: "w1", type: "ItemsByStatus", figures: { generatedAt } },
        ],
      }),
    });
    const api = createDashboardsApi(client, labels(true));
    const first = await api.refresh(WS, "d1");
    generatedAt = "2026-12-13T08:05:00.000Z";
    const second = await api.refresh(WS, "d1");
    expect(first.dataAsOf).toBe("2026-12-13T08:00:00.000Z");
    expect(Date.parse(second.dataAsOf)).toBeGreaterThan(
      Date.parse(first.dataAsOf),
    );
  });

  it("fills an empty dashboard with the widgets of a layout, each pinned to the newest released Metric version", async () => {
    const { client, calls } = fake({
      [`GET /workspaces/${WS}/metrics`]: () => ({
        metrics: [
          { id: "items-by-status", version: 1 },
          { id: "items-by-status", version: 2 },
          { id: "overdue-items", version: 1 },
        ],
      }),
      [`GET ${D}/d1`]: () => ({ id: "d1", version: 5, widgets: [] }),
      [`POST ${D}/d1/widgets`]: () => "w-new",
    });
    await createDashboardsApi(client, labels(true)).applyLayout(
      WS,
      "d1",
      "project",
    );
    const posted = calls
      .filter((c) => c.method === "POST")
      .map((c) => c.body as Record<string, unknown>);
    expect(posted.map((b) => b.title)).toEqual([
      "Title of ItemsByStatus",
      "Title of CompletedVsCreated",
      "Title of OverdueItems",
    ]);
    expect(posted[0]!.config).toEqual({
      schemaVersion: 2,
      metricVersion: 2,
      scope: {},
      weeks: 8,
    });
    // A Metric the catalog does not list is added without a pinned version.
    expect(posted[1]!.config).toEqual({ scope: {}, weeks: 8 });
  });

  it("opens the items behind a workload row of one widget and the unassigned row", async () => {
    const { client, calls } = fake({
      [`GET ${D}/d1/widgets/w1/items`]: () => ({
        state: "Ready",
        someBoardsHidden: true,
        generatedAt: "2026-12-10T00:00:00Z",
        assigneeId: calls.at(-1)!.url.includes("unassigned") ? null : "u1",
        assigneeName: "Ann",
        total: 60,
        items: [
          {
            itemId: "i1",
            boardId: "b1",
            boardTitle: "Plan",
            itemKey: "PLN-1",
            name: "Write",
            dueAt: "2026-12-08T09:00:00Z",
          },
          { itemId: "i2", boardId: "b1", boardTitle: "Plan", name: "Later" },
        ],
      }),
    });
    const api = createDashboardsApi(client, labels(false));
    const named = await api.drilldown(WS, "d1", "w1:u1");
    expect(calls[0]!.url).toContain("items?assigneeId=u1");
    expect(named).toMatchObject({
      person: { id: "u1", name: "Ann" },
      board: null,
      total: 60,
      someBoardsHidden: true,
    });
    expect(named.items[0]).toMatchObject({
      key: "PLN-1",
      day: "2026-12-08",
      overdueDays: 1,
      boardName: "Plan",
    });
    expect(named.items[1]).toMatchObject({ day: "", overdueDays: 0 });
    const none = await api.drilldown(WS, "d1", "w1:none");
    expect(calls[1]!.url).toContain("items?unassigned=true");
    expect(none.person).toBeNull();
  });

  it("asks the server to build the csv in the background and follows the job to a file link of this page", async () => {
    const created = vi.fn(() => "blob:csv");
    vi.stubGlobal("URL", { createObjectURL: created });
    let status = "queued";
    const { client, calls } = fake({
      [`POST ${D}/d1/exports`]: () => ({
        id: "e1",
        status: "queued",
        format: "csv",
        createdAt: "2026-12-13T01:00:00Z",
      }),
      [`GET ${D}/d1/exports/e1`]: () =>
        status === "completed"
          ? {
              id: "e1",
              status,
              format: "csv",
              fileName: "Q4 - plan.csv",
              createdAt: "2026-12-13T01:00:00Z",
              downloadPath: `${D}/d1/exports/e1/content`,
            }
          : {
              id: "e1",
              status,
              format: "csv",
              createdAt: "2026-12-13T01:00:00Z",
            },
      [`GET ${D}/d1/exports/e1/content`]: () => new Blob(["widget\r\n"]),
    });
    const api = createDashboardsApi(client, labels(true));

    const started = await api.startExport(WS, "d1", "csv");
    expect(calls[0]).toMatchObject({
      method: "POST",
      url: `${D}/d1/exports`,
      body: { format: "csv" },
    });
    expect(started).toMatchObject({
      id: "d1:e1",
      status: "queued",
      downloadUrl: null,
    });

    status = "running";
    expect(await api.getExport(WS, started.id)).toMatchObject({
      status: "running",
      downloadUrl: null,
    });

    status = "completed";
    const done = await api.getExport(WS, started.id);
    expect(done).toMatchObject({
      status: "done",
      filename: "Q4 - plan.csv",
      downloadUrl: "blob:csv",
    });
    await api.getExport(WS, started.id);
    expect(created).toHaveBeenCalledTimes(1);
    await expect(api.startExport(WS, "d1", "pdf")).rejects.toThrow();
    vi.unstubAllGlobals();
  });

  it("says failed and expired jobs as such, with no link", async () => {
    for (const status of ["failed", "expired"] as const) {
      const { client } = fake({
        [`GET ${D}/d1/exports/e1`]: () => ({
          id: "e1",
          status,
          format: "csv",
          createdAt: "2026-12-13T01:00:00Z",
        }),
      });
      expect(
        await createDashboardsApi(client, labels(true)).getExport(WS, "d1:e1"),
      ).toMatchObject({ status, downloadUrl: null });
    }
  });
});
