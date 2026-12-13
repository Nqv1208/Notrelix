/**
 * Analytics — the dashboards the producer serves (`Analytics.Dashboards.*`): a person owns private
 * dashboards, may share one with the workspace (Owner and Admin), and archives, restores and deletes
 * their own. A dashboard holds widgets of four kinds, each with a config `{ scope, weeks }`. Figures
 * are counted for the viewer over the boards they may read; what is left out is flagged on the widget
 * and never counted.
 */
import type { operations } from "@notrelix/contracts";
import { isoOfMs } from "../../state/clock";
import {
  WIDGET_TYPES,
  type MockDashboard,
  type MockDashboardWidget,
  type MockWidgetConfig,
  type MockWidgetType,
} from "../../state/mock-dashboards";
import { boardItems } from "../../state/mock-reports";
import type { MockStore } from "../../state/mock-store";
import { defineMockOperation } from "../../operations/types";
import {
  conflict,
  created,
  forbidden,
  noContent,
  notFound,
  ok,
  validationError,
} from "../../transport/create-response";
import { reportOf, weekStarts } from "./work-report.handlers";

const GRID = 12;
const WEEKS = [4, 8, 12, 26];
const NAME_MAX = 120;
const DAY_MS = 86_400_000;
const OVERDUE_SHOWN = 20;
const ITEMS_SHOWN = 50;

type Ids = { workspaceId: string; dashboardId: string };
type WidgetIds = Ids & { widgetId: string };

const viewerOf = (store: MockStore) => store.getCurrentUser().id;
const ownedBy = (row: MockDashboard, userId: string) =>
  row.ownerUserId === userId;
/** What the viewer may open: their own, and the active ones another member shared with the workspace. */
const openableBy = (row: MockDashboard, userId: string) =>
  ownedBy(row, userId) ||
  (row.visibility === "Workspace" && row.status === "Active");

const METRIC_OF_TYPE: Readonly<Record<string, string>> = {
  ItemsByStatus: "items-by-status",
  CompletedVsCreated: "completed-vs-created",
  OpenItemsPerAssignee: "open-items-per-assignee",
  OverdueItems: "overdue-items",
};

function validName(value: unknown): string | null {
  if (typeof value !== "string") return null;
  const name = value.trim();
  return name.length >= 1 && name.length <= NAME_MAX ? name : null;
}

/** The config contract of every kind; null when it breaks it (an unknown key or value is a 422). */
function parseConfig(raw: unknown): MockWidgetConfig | null {
  if (typeof raw !== "object" || raw === null) return null;
  const input = raw as Record<string, unknown>;
  if (
    Object.keys(input).some(
      (key) =>
        key !== "scope" &&
        key !== "weeks" &&
        key !== "schemaVersion" &&
        key !== "metricVersion",
    )
  )
    return null;
  if (
    input.schemaVersion !== undefined &&
    input.schemaVersion !== 1 &&
    input.schemaVersion !== 2
  )
    return null;
  // Only version 1 of each Metric is released, and a Metric version needs schema 2.
  if (
    input.metricVersion !== undefined &&
    (input.schemaVersion !== 2 || input.metricVersion !== 1)
  )
    return null;
  if (typeof input.weeks !== "number" || !WEEKS.includes(input.weeks))
    return null;
  const scope = (input.scope ?? {}) as Record<string, unknown>;
  if (typeof scope !== "object" || scope === null) return null;
  if (
    Object.keys(scope).some((key) => key !== "boardIds" && key !== "spaceIds")
  )
    return null;
  const ids = (value: unknown): string[] | null | undefined =>
    value === undefined
      ? undefined
      : Array.isArray(value) && value.every((id) => typeof id === "string")
        ? (value as string[])
        : null;
  const boardIds = ids(scope.boardIds);
  const spaceIds = ids(scope.spaceIds);
  if (boardIds === null || spaceIds === null) return null;
  return {
    weeks: input.weeks,
    ...(input.metricVersion === 1 ? { metricVersion: 1 } : {}),
    scope: {
      ...(boardIds ? { boardIds } : {}),
      ...(spaceIds ? { spaceIds } : {}),
    },
  };
}

function placeOk(place: Record<string, unknown>): boolean {
  const { x, y, w, h } = place as Record<string, number>;
  if (x === undefined || y === undefined || w === undefined || h === undefined)
    return false;
  return (
    [x, y, w, h].every((n) => Number.isInteger(n)) &&
    x >= 0 &&
    y >= 0 &&
    w >= 1 &&
    h >= 1 &&
    x + w <= GRID
  );
}

function readableBoards(store: MockStore, workspaceId: string) {
  return store.getBoards(workspaceId).filter((board) => !board.isArchived);
}

/** The boards a widget covers for the viewer: what it names that the viewer may read, and whether some were left out. */
function coveredOf(
  store: MockStore,
  workspaceId: string,
  widget: MockDashboardWidget,
) {
  const readable = readableBoards(store, workspaceId);
  const { boardIds, spaceIds } = widget.config.scope;
  const wide = !boardIds?.length && !spaceIds?.length;
  const covered = new Set<string>();
  let someBoardsHidden = false;
  if (wide) {
    for (const board of readable) covered.add(board.id);
  } else {
    for (const id of boardIds ?? []) {
      if (readable.some((board) => board.id === id)) covered.add(id);
      else someBoardsHidden = true;
    }
    for (const board of readable)
      if (board.spaceId && spaceIds?.includes(board.spaceId))
        covered.add(board.id);
  }
  return { covered, wide, someBoardsHidden };
}

/** The widget's figures, counted over the boards the viewer may read. */
function figuresOf(
  store: MockStore,
  workspaceId: string,
  widget: MockDashboardWidget,
) {
  const nowMs = store.getClock().now().getTime();
  const { covered, wide, someBoardsHidden } = coveredOf(
    store,
    workspaceId,
    widget,
  );
  const generatedAt = isoOfMs(nowMs);
  if (covered.size === 0 && !wide)
    return {
      state: "NoReadableBoards",
      someBoardsHidden,
      boardCount: 0,
      generatedAt,
    };
  const ids = [...covered];
  const base = {
    state: "Ready",
    someBoardsHidden,
    boardCount: ids.length,
    generatedAt,
  };
  const report = reportOf(store, ids, widget.config.weeks, null);
  switch (widget.type) {
    case "ItemsByStatus":
      return {
        ...base,
        total: report.total,
        done: report.done,
        byStatus: report.byStatus,
      };
    case "OpenItemsPerAssignee":
      return { ...base, byAssignee: report.byAssignee };
    case "CompletedVsCreated": {
      const items = ids.flatMap((id) => boardItems(store, id));
      const starts = weekStarts(nowMs, widget.config.weeks);
      return {
        ...base,
        weeks: starts.map((start, index) => ({
          weekStart: isoOfMs(start),
          completed: report.completedPerWeek[index]?.completed ?? 0,
          created: items.filter((item) => {
            const at = Date.parse(store.getCard(item.id)?.createdAt ?? "");
            return at >= start && at < start + 7 * DAY_MS && at <= nowMs;
          }).length,
        })),
      };
    }
    case "OverdueItems": {
      const overdue = ids
        .flatMap((id) => boardItems(store, id))
        .filter(
          (item) =>
            item.completedAt === null &&
            item.dueAt !== null &&
            Date.parse(item.dueAt) < nowMs,
        )
        .sort((a, b) => Date.parse(a.dueAt!) - Date.parse(b.dueAt!));
      return {
        ...base,
        overdueTotal: overdue.length,
        overdue: overdue.slice(0, OVERDUE_SHOWN).map((item) => ({
          itemId: item.id,
          boardId: item.boardId,
          boardTitle: item.boardName,
          itemKey: item.key,
          name: item.title,
          dueAt: item.dueAt,
        })),
      };
    }
  }
}

/** The config with only what the viewer may read left in its scope. */
function viewerConfig(
  store: MockStore,
  workspaceId: string,
  config: MockWidgetConfig,
) {
  const readable = new Set(readableBoards(store, workspaceId).map((b) => b.id));
  const boardIds = (config.scope.boardIds ?? []).filter((id) =>
    readable.has(id),
  );
  // Every stored schema reads as the current one.
  return {
    schemaVersion: 2,
    metricVersion: config.metricVersion ?? 1,
    scope: {
      ...(boardIds.length ? { boardIds } : {}),
      ...(config.scope.spaceIds?.length
        ? { spaceIds: config.scope.spaceIds }
        : {}),
    },
    weeks: config.weeks,
  };
}

function summaryOf(store: MockStore, row: MockDashboard) {
  const owner = store.getUser(row.ownerUserId);
  return {
    id: row.id,
    name: row.name,
    visibility: row.visibility,
    status: row.status,
    ownerUserId: row.ownerUserId,
    ownerName: owner?.name ?? null,
    isOwner: ownedBy(row, viewerOf(store)),
    widgetCount: row.widgets.length,
    version: row.version,
    createdAt: row.createdAt,
    updatedAt: row.updatedAt,
  };
}

function detailOf(store: MockStore, row: MockDashboard) {
  const { widgetCount: _count, ...summary } = summaryOf(store, row);
  void _count;
  return {
    ...summary,
    widgets: [...row.widgets]
      .sort((a, b) => a.y - b.y || a.x - b.x)
      .map((widget) => ({
        id: widget.id,
        title: widget.title,
        type: widget.type,
        config: viewerConfig(store, row.workspaceId, widget.config),
        x: widget.x,
        y: widget.y,
        w: widget.w,
        h: widget.h,
        figures: figuresOf(store, row.workspaceId, widget),
        metric: {
          id: METRIC_OF_TYPE[widget.type] ?? widget.type,
          version: widget.config.metricVersion ?? 1,
          latestVersion: 1,
        },
      })),
  };
}

/** The dashboard to change: the caller's own; anything else answers like a made-up id. */
function owned(store: MockStore, ids: Ids): MockDashboard | undefined {
  const row = store.dashboards.get(ids.dashboardId);
  return row && ownedBy(row, viewerOf(store)) ? row : undefined;
}

const touch = (store: MockStore, row: MockDashboard) => {
  row.version += 1;
  row.updatedAt = store.getClock().isoNow();
};

const stale = (row: MockDashboard, expected: unknown) =>
  typeof expected !== "number" || expected !== row.version;

/** A file export the caller asked for: queued, then running, then completed, by how often it was read (the mock clock stands still). */
interface MockExport {
  id: string;
  dashboardId: string;
  ownerUserId: string;
  fileName: string;
  reads: number;
  createdAt: string;
}

const DONE_AFTER_READS = 2;
const exportsByStore = new WeakMap<MockStore, Map<string, MockExport>>();
const exportsOf = (store: MockStore) => {
  let jobs = exportsByStore.get(store);
  if (!jobs) exportsByStore.set(store, (jobs = new Map()));
  return jobs;
};

/** The job of this dashboard that the caller asked for; anyone else's answers like a made-up id. */
function ownExport(
  store: MockStore,
  ids: Ids & { exportId: string },
): MockExport | undefined {
  const job = exportsOf(store).get(ids.exportId);
  return job &&
    job.dashboardId === ids.dashboardId &&
    job.ownerUserId === viewerOf(store)
    ? job
    : undefined;
}

function exportDto(workspaceId: string, job: MockExport) {
  const status =
    job.reads === 0
      ? "queued"
      : job.reads < DONE_AFTER_READS
        ? "running"
        : "completed";
  return {
    id: job.id,
    format: "csv",
    status,
    fileName: status === "completed" ? job.fileName : null,
    sizeBytes: 0,
    failureCode: null,
    createdAt: job.createdAt,
    completedAt: status === "completed" ? job.createdAt : null,
    expiresAt: null,
    downloadPath:
      status === "completed"
        ? `/api/v1/workspaces/${workspaceId}/dashboards/${job.dashboardId}/exports/${job.id}/content`
        : null,
  };
}

/** A schedule the owner made: who gets the dashboard, how often, and the next slot (06:00 UTC; weekly on Monday, monthly on the 1st). */
interface MockSchedule {
  id: string;
  dashboardId: string;
  cadence: "daily" | "weekly" | "monthly";
  recipientUserIds: string[];
  nextRunAt: string;
  createdAt: string;
}

const SCHEDULE_MAX = 5;
const RECIPIENTS_MAX = 20;
const schedulesByStore = new WeakMap<MockStore, Map<string, MockSchedule>>();
const schedulesOf = (store: MockStore) => {
  let rows = schedulesByStore.get(store);
  if (!rows) schedulesByStore.set(store, (rows = new Map()));
  return rows;
};

/** The first 06:00 UTC slot of the cadence strictly after `from`. */
function nextSlot(cadence: MockSchedule["cadence"], from: Date): string {
  const day = Date.UTC(
    from.getUTCFullYear(),
    from.getUTCMonth(),
    from.getUTCDate(),
  );
  const start =
    cadence === "daily"
      ? day
      : cadence === "weekly"
        ? day - ((new Date(day).getUTCDay() + 6) % 7) * DAY_MS
        : Date.UTC(from.getUTCFullYear(), from.getUTCMonth(), 1);
  let slot = start + 6 * 3_600_000;
  while (slot <= from.getTime()) {
    slot =
      cadence === "daily"
        ? slot + DAY_MS
        : cadence === "weekly"
          ? slot + 7 * DAY_MS
          : Date.UTC(
              new Date(slot).getUTCFullYear(),
              new Date(slot).getUTCMonth() + 1,
              1,
              6,
            );
  }
  return isoOfMs(slot);
}

const scheduleDto = (row: MockSchedule) => ({
  id: row.id,
  dashboardId: row.dashboardId,
  cadence: row.cadence,
  recipientUserIds: row.recipientUserIds,
  nextRunAt: row.nextRunAt,
  lastRunAt: null,
  createdAt: row.createdAt,
});

const kind = (operationId: keyof operations) =>
  ({ kind: "openapi", operationId }) as const;

export const dashboardsOperations = [
  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "analytics.dashboards.list",
    contract: kind("Analytics.Dashboards.ListDashboards"),
    method: "GET",
    route: "/workspaces/:workspaceId/dashboards",
    async handle({ params, query, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const viewer = viewerOf(store);
      const archived = query.archived === "true";
      const rows = store.dashboards
        .list(params.workspaceId)
        .filter((row) =>
          archived
            ? ownedBy(row, viewer) && row.status === "Archived"
            : row.status === "Active" && openableBy(row, viewer),
        )
        .sort((a, b) =>
          (b.updatedAt ?? b.createdAt).localeCompare(
            a.updatedAt ?? a.createdAt,
          ),
        );
      return ok({
        items: rows.map((row) => summaryOf(store, row)),
        nextCursor: null,
        hasNextPage: false,
      });
    },
  }),

  defineMockOperation<{ workspaceId: string }, { name?: unknown }, unknown>({
    id: "analytics.dashboards.create",
    contract: kind("Analytics.Dashboards.CreateDashboard"),
    method: "POST",
    route: "/workspaces/:workspaceId/dashboards",
    async handle({ params, body, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const name = validName(body?.name);
      if (!name)
        return validationError({ Name: ["A name of 1 to 120 characters."] });
      const id = store.dashboards.nextId("mock-dashboard-new");
      store.dashboards.put({
        id,
        workspaceId: params.workspaceId,
        name,
        visibility: "Private",
        status: "Active",
        ownerUserId: viewerOf(store),
        version: 1,
        createdAt: store.getClock().isoNow(),
        updatedAt: null,
        widgets: [],
      });
      return created(id);
    },
  }),

  defineMockOperation<Ids, { format?: unknown }, unknown>({
    id: "analytics.dashboards.export.start",
    contract: kind("Analytics.Dashboards.StartExport"),
    method: "POST",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/exports",
    async handle({ params, body, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = store.dashboards.get(params.dashboardId);
      if (!row || !openableBy(row, viewerOf(store))) return notFound();
      if (
        typeof body?.format !== "string" ||
        body.format.toLowerCase() !== "csv"
      )
        return validationError({ Format: ["Only csv is available."] });
      const job: MockExport = {
        id: store.dashboards.nextId("mock-dexport-new"),
        dashboardId: row.id,
        ownerUserId: viewerOf(store),
        fileName: `${row.name}.csv`,
        reads: 0,
        createdAt: store.getClock().isoNow(),
      };
      exportsOf(store).set(job.id, job);
      return ok(exportDto(params.workspaceId, job), 202);
    },
  }),

  defineMockOperation<Ids & { exportId: string }, never, unknown>({
    id: "analytics.dashboards.export.get",
    contract: kind("Analytics.Dashboards.GetExport"),
    method: "GET",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/exports/:exportId",
    async handle({ params, store }) {
      const job = ownExport(store, params);
      if (!job) return notFound();
      job.reads += 1;
      return ok(exportDto(params.workspaceId, job));
    },
  }),

  defineMockOperation<Ids & { exportId: string }, never, unknown>({
    id: "analytics.dashboards.export.content",
    contract: kind("Analytics.Dashboards.GetExportContent"),
    method: "GET",
    route:
      "/workspaces/:workspaceId/dashboards/:dashboardId/exports/:exportId/content",
    async handle({ params, store }) {
      const job = ownExport(store, params);
      const row = store.dashboards.get(params.dashboardId);
      if (!job || job.reads < DONE_AFTER_READS) return notFound();
      if (!row || !openableBy(row, viewerOf(store))) return notFound();
      return ok(
        "widget,metric,metric_version,generated_at,dimension,label,value,detail\r\n",
      );
    },
  }),

  defineMockOperation<
    Ids,
    { cadence?: unknown; recipientUserIds?: unknown },
    unknown
  >({
    id: "analytics.dashboards.schedule.create",
    contract: kind("Analytics.Dashboards.CreateSchedule"),
    method: "POST",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/schedules",
    async handle({ params, body, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = owned(store, params);
      if (!row) return notFound();
      const cadence = body?.cadence;
      if (cadence !== "daily" && cadence !== "weekly" && cadence !== "monthly")
        return validationError({
          Cadence: ["The cadence is daily, weekly or monthly."],
        });
      const recipients = Array.isArray(body?.recipientUserIds)
        ? [
            ...new Set(
              body.recipientUserIds.filter((r) => typeof r === "string"),
            ),
          ]
        : [];
      if (recipients.length < 1 || recipients.length > RECIPIENTS_MAX)
        return validationError({
          RecipientUserIds: ["A schedule has 1 to 20 recipients."],
        });
      const me = viewerOf(store);
      if (row.visibility !== "Workspace" && recipients.some((r) => r !== me))
        return validationError({
          RecipientUserIds: [
            "Only the owner may open a private dashboard; share it with the workspace first.",
          ],
        });
      const rows = schedulesOf(store);
      if (
        [...rows.values()].filter((s) => s.dashboardId === row.id).length >=
        SCHEDULE_MAX
      )
        return validationError({
          Schedule: ["A dashboard has at most 5 schedules."],
        });
      const now = store.getClock();
      const schedule: MockSchedule = {
        id: store.dashboards.nextId("mock-schedule-new"),
        dashboardId: row.id,
        cadence,
        recipientUserIds: recipients as string[],
        nextRunAt: nextSlot(cadence, now.now()),
        createdAt: now.isoNow(),
      };
      rows.set(schedule.id, schedule);
      return created(scheduleDto(schedule));
    },
  }),

  defineMockOperation<Ids, never, unknown>({
    id: "analytics.dashboards.schedule.list",
    contract: kind("Analytics.Dashboards.ListSchedules"),
    method: "GET",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/schedules",
    async handle({ params, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = owned(store, params);
      if (!row) return notFound();
      return ok(
        [...schedulesOf(store).values()]
          .filter((s) => s.dashboardId === row.id)
          .sort((a, b) => a.nextRunAt.localeCompare(b.nextRunAt))
          .map(scheduleDto),
      );
    },
  }),

  defineMockOperation<Ids & { scheduleId: string }, never, unknown>({
    id: "analytics.dashboards.schedule.delete",
    contract: kind("Analytics.Dashboards.DeleteSchedule"),
    method: "DELETE",
    route:
      "/workspaces/:workspaceId/dashboards/:dashboardId/schedules/:scheduleId",
    async handle({ params, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = owned(store, params);
      const schedule = schedulesOf(store).get(params.scheduleId);
      if (!row || !schedule || schedule.dashboardId !== row.id)
        return notFound();
      schedulesOf(store).delete(schedule.id);
      return noContent();
    },
  }),

  defineMockOperation<Ids, { name?: unknown }, unknown>({
    id: "analytics.dashboards.duplicate",
    contract: kind("Analytics.Dashboards.DuplicateDashboard"),
    method: "POST",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/duplicate",
    async handle({ params, body, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const source = store.dashboards.get(params.dashboardId);
      if (!source || !openableBy(source, viewerOf(store))) return notFound();
      const name = validName(body?.name);
      if (!name)
        return validationError({ Name: ["A name of 1 to 120 characters."] });
      const id = store.dashboards.nextId("mock-dashboard-new");
      // Configuration only: a private copy owned by the caller, no figures.
      store.dashboards.put({
        id,
        workspaceId: params.workspaceId,
        name,
        visibility: "Private",
        status: "Active",
        ownerUserId: viewerOf(store),
        version: 1,
        createdAt: store.getClock().isoNow(),
        updatedAt: null,
        widgets: source.widgets.map((widget) => ({
          ...structuredClone(widget),
          id: store.dashboards.nextId("mock-dwidget-new"),
        })),
      });
      return created(id);
    },
  }),

  defineMockOperation<Ids, never, unknown>({
    id: "analytics.dashboards.get",
    contract: kind("Analytics.Dashboards.GetDashboard"),
    method: "GET",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId",
    async handle({ params, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = store.dashboards.get(params.dashboardId);
      if (!row || !openableBy(row, viewerOf(store))) return notFound();
      return ok(detailOf(store, row));
    },
  }),

  defineMockOperation<
    Ids,
    { name?: unknown; expectedVersion?: unknown },
    unknown
  >({
    id: "analytics.dashboards.rename",
    contract: kind("Analytics.Dashboards.RenameDashboard"),
    method: "PUT",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId",
    async handle({ params, body, store }) {
      const row = owned(store, params);
      if (!row) return notFound();
      const name = validName(body?.name);
      if (!name)
        return validationError({ Name: ["A name of 1 to 120 characters."] });
      if (stale(row, body?.expectedVersion)) return conflict();
      row.name = name;
      touch(store, row);
      return noContent();
    },
  }),

  defineMockOperation<Ids, never, unknown>({
    id: "analytics.dashboards.delete",
    contract: kind("Analytics.Dashboards.DeleteDashboard"),
    method: "DELETE",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId",
    async handle({ params, query, store }) {
      const row = owned(store, params);
      if (!row) return notFound();
      if (Number(query.expectedVersion) !== row.version) return conflict();
      store.dashboards.remove(row.id);
      return noContent();
    },
  }),

  defineMockOperation<
    Ids,
    { visibility?: unknown; expectedVersion?: unknown },
    unknown
  >({
    id: "analytics.dashboards.visibility",
    contract: kind("Analytics.Dashboards.ChangeDashboardVisibility"),
    method: "PUT",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/visibility",
    async handle({ params, body, store }) {
      const row = owned(store, params);
      if (!row) return notFound();
      // 0 = Private, 1 = Workspace, 2 = Public (never reachable).
      if (body?.visibility !== 0 && body?.visibility !== 1)
        return validationError({ Visibility: ["Private or Workspace."] });
      const role = store.getCurrentMemberRole(params.workspaceId);
      if (body.visibility === 1 && role !== "owner" && role !== "admin")
        return forbidden();
      if (stale(row, body?.expectedVersion)) return conflict();
      row.visibility = body.visibility === 1 ? "Workspace" : "Private";
      touch(store, row);
      return noContent();
    },
  }),

  ...(["archive", "restore"] as const).map((action) =>
    defineMockOperation<Ids, { expectedVersion?: unknown }, unknown>({
      id: `analytics.dashboards.${action}`,
      contract: kind(
        action === "archive"
          ? "Analytics.Dashboards.ArchiveDashboard"
          : "Analytics.Dashboards.RestoreDashboard",
      ),
      method: "POST",
      route: `/workspaces/:workspaceId/dashboards/:dashboardId/${action}`,
      async handle({ params, body, store }) {
        const row = owned(store, params);
        if (!row) return notFound();
        if (stale(row, body?.expectedVersion)) return conflict();
        row.status = action === "archive" ? "Archived" : "Active";
        touch(store, row);
        return noContent();
      },
    }),
  ),

  defineMockOperation<Ids, Record<string, unknown>, unknown>({
    id: "analytics.dashboards.widgets.add",
    contract: kind("Analytics.Dashboards.AddDashboardWidget"),
    method: "POST",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/widgets",
    async handle({ params, body, store }) {
      const row = owned(store, params);
      if (!row) return notFound();
      const title = validName(body?.title);
      const type = WIDGET_TYPES[body?.type as number];
      const config = parseConfig(body?.config);
      if (!title || !type || !config || !placeOk(body ?? {}))
        return validationError({
          Config: ["Not a widget this dashboard can hold."],
        });
      const readable = new Set(
        readableBoards(store, params.workspaceId).map((board) => board.id),
      );
      // A board the owner cannot read is 404, as if it did not exist.
      if ((config.scope.boardIds ?? []).some((id) => !readable.has(id)))
        return notFound();
      if (row.status === "Archived" || stale(row, body?.expectedVersion))
        return conflict();
      const id = store.dashboards.nextId("mock-dwidget-new");
      const { x, y, w, h } = body as Record<string, number> & {
        x: number;
        y: number;
        w: number;
        h: number;
      };
      row.widgets.push({
        id,
        title,
        type: type as MockWidgetType,
        config,
        x,
        y,
        w,
        h,
      });
      touch(store, row);
      return created(id);
    },
  }),

  defineMockOperation<WidgetIds, Record<string, unknown>, unknown>({
    id: "analytics.dashboards.widgets.move",
    contract: kind("Analytics.Dashboards.MoveDashboardWidget"),
    method: "PUT",
    route:
      "/workspaces/:workspaceId/dashboards/:dashboardId/widgets/:widgetId/position",
    async handle({ params, body, store }) {
      const row = owned(store, params);
      const widget = row?.widgets.find((w) => w.id === params.widgetId);
      if (!row || !widget) return notFound();
      if (!placeOk(body ?? {}))
        return validationError({ Position: ["Inside the 12-column grid."] });
      if (row.status === "Archived" || stale(row, body?.expectedVersion))
        return conflict();
      const { x, y, w, h } = body as Record<string, number>;
      Object.assign(widget, { x, y, w, h });
      touch(store, row);
      return noContent();
    },
  }),

  defineMockOperation<WidgetIds, never, unknown>({
    id: "analytics.dashboards.widgets.items",
    contract: kind("Analytics.Dashboards.GetDashboardWidgetItems"),
    method: "GET",
    route:
      "/workspaces/:workspaceId/dashboards/:dashboardId/widgets/:widgetId/items",
    async handle({ params, query, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = store.dashboards.get(params.dashboardId);
      const widget = row?.widgets.find((w) => w.id === params.widgetId);
      if (
        !row ||
        !openableBy(row, viewerOf(store)) ||
        widget?.type !== "OpenItemsPerAssignee"
      )
        return notFound();
      const assigneeId = query.assigneeId ? String(query.assigneeId) : null;
      const unassigned = query.unassigned === "true";
      if ((assigneeId !== null) === unassigned)
        return validationError({
          Assignee: ["Give an assignee or unassigned, not both."],
        });
      const nowMs = store.getClock().now().getTime();
      const generatedAt = isoOfMs(nowMs);
      const { covered, wide, someBoardsHidden } = coveredOf(
        store,
        params.workspaceId,
        widget,
      );
      const assignee = assigneeId ? store.getUser(assigneeId) : null;
      if (covered.size === 0 && !wide)
        return ok({
          state: "NoReadableBoards",
          someBoardsHidden,
          generatedAt,
          assigneeId,
          assigneeName: assignee?.name ?? null,
          total: 0,
          items: [],
        });
      const open = [...covered]
        .flatMap((id) => boardItems(store, id))
        .filter(
          (item) =>
            item.completedAt === null &&
            (assigneeId ? item.assigneeId === assigneeId : !item.assigneeId),
        )
        .sort(
          (a, b) =>
            (a.dueAt ? Date.parse(a.dueAt) : Infinity) -
            (b.dueAt ? Date.parse(b.dueAt) : Infinity),
        );
      return ok({
        state: "Ready",
        someBoardsHidden,
        generatedAt,
        assigneeId,
        assigneeName: assignee?.name ?? null,
        total: open.length,
        items: open.slice(0, ITEMS_SHOWN).map((item) => ({
          itemId: item.id,
          boardId: item.boardId,
          boardTitle: item.boardName,
          itemKey: item.key,
          name: item.title,
          dueAt: item.dueAt,
        })),
      });
    },
  }),

  defineMockOperation<WidgetIds, never, unknown>({
    id: "analytics.dashboards.widgets.remove",
    contract: kind("Analytics.Dashboards.RemoveDashboardWidget"),
    method: "DELETE",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/widgets/:widgetId",
    async handle({ params, query, store }) {
      const row = owned(store, params);
      if (!row || !row.widgets.some((w) => w.id === params.widgetId))
        return notFound();
      if (
        row.status === "Archived" ||
        Number(query.expectedVersion) !== row.version
      )
        return conflict();
      row.widgets = row.widgets.filter((w) => w.id !== params.widgetId);
      touch(store, row);
      return noContent();
    },
  }),
];
