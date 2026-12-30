/**
 * Analytics — the snapshots of a dashboard (`Analytics.Dashboards.*Snapshot*`): its owner keeps the figures of every
 * widget as they are, lists them newest first and reads one. The recorded figures never change; what changed since is
 * said in the notes. No name of a person and no item list is kept.
 */
import type { operations } from "@notrelix/contracts";
import { isoOfMs } from "../../state/clock";
import type { MockStore } from "../../state/mock-store";
import { defineMockOperation } from "../../operations/types";
import {
  conflict,
  forbidden,
  notFound,
  ok,
  validationError,
} from "../../transport/create-response";
import {
  coveredOf,
  figuresOf,
  METRIC_OF_TYPE,
  owned,
  type Ids,
} from "./dashboards.handlers";

const MINUTE_MS = 60_000;
const LIMIT = 50;
const LIMIT_MAX = 200;

interface MockSnapshot {
  id: string;
  widgetId: string;
  title: string;
  widgetType: string;
  metricId: string;
  metricVersion: number;
  sourceCutoff: string;
  capturedAt: string;
  boardIds: string[];
  figures: Exclude<ReturnType<typeof figuresOf>, undefined>;
}

const snapshotsByStore = new WeakMap<MockStore, MockSnapshot[]>();
const snapshotsOf = (store: MockStore) => {
  let rows = snapshotsByStore.get(store);
  if (!rows) snapshotsByStore.set(store, (rows = []));
  return rows;
};

const kind = (operationId: keyof operations) =>
  ({ kind: "openapi", operationId }) as const;

/** The snapshots of the widgets the dashboard has now, newest first. */
const ofDashboard = (
  store: MockStore,
  row: NonNullable<ReturnType<typeof owned>>,
) => {
  const widgets = new Set(row.widgets.map((widget) => widget.id));
  return snapshotsOf(store)
    .filter((snapshot) => widgets.has(snapshot.widgetId))
    .sort(
      (a, b) =>
        b.sourceCutoff.localeCompare(a.sourceCutoff) ||
        b.id.localeCompare(a.id),
    );
};

function recorded(store: MockStore, figures: MockSnapshot["figures"]) {
  const read = figures as Record<string, unknown>;
  const people = read.byAssignee as
    readonly { userId: string | null }[] | undefined;
  return {
    boardCount: figures.boardCount,
    someBoardsHidden: figures.someBoardsHidden,
    total: read.total ?? null,
    done: read.done ?? null,
    byStatus: read.byStatus ?? null,
    weeks: read.weeks ?? null,
    byAssignee:
      people?.map((row) => ({
        ...row,
        name: row.userId ? (store.getUser(row.userId)?.name ?? null) : null,
      })) ?? null,
    overdueTotal: read.overdueTotal ?? null,
  };
}

export const dashboardSnapshotsOperations = [
  defineMockOperation<Ids, never, unknown>({
    id: "analytics.dashboards.snapshots.capture",
    contract: kind("Analytics.Dashboards.CaptureSnapshots"),
    method: "POST",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/snapshots",
    async handle({ params, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = owned(store, params);
      if (!row) return notFound();
      if (row.status === "Archived") return conflict();
      const nowMs = store.getClock().now().getTime();
      const sourceCutoff = isoOfMs(nowMs - (nowMs % MINUTE_MS));
      const rows = snapshotsOf(store);
      let stored = 0;
      for (const widget of row.widgets) {
        const figures = figuresOf(store, params.workspaceId, widget);
        const again = rows.some(
          (s) => s.widgetId === widget.id && s.sourceCutoff === sourceCutoff,
        );
        if (!figures || figures.state !== "Ready" || again) continue;
        rows.push({
          id: store.dashboards.nextId("mock-snapshot-new"),
          widgetId: widget.id,
          title: widget.title,
          widgetType: widget.type,
          metricId: METRIC_OF_TYPE[widget.type] ?? widget.type,
          metricVersion: widget.config.metricVersion ?? 1,
          sourceCutoff,
          capturedAt: isoOfMs(nowMs),
          boardIds: [...coveredOf(store, params.workspaceId, widget).covered],
          figures: structuredClone(figures),
        });
        stored += 1;
      }
      return ok({ stored });
    },
  }),

  defineMockOperation<Ids, never, unknown>({
    id: "analytics.dashboards.snapshots.list",
    contract: kind("Analytics.Dashboards.ListSnapshots"),
    method: "GET",
    route: "/workspaces/:workspaceId/dashboards/:dashboardId/snapshots",
    async handle({ params, query, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = owned(store, params);
      if (!row) return notFound();
      const limit = query.limit === undefined ? LIMIT : Number(query.limit);
      if (!Number.isInteger(limit) || limit < 1 || limit > LIMIT_MAX)
        return validationError({ Limit: ["1 to 200."] });
      const rows = ofDashboard(store, row);
      const after = rows.findIndex((s) => s.id === query.cursor);
      if (query.cursor && after < 0)
        return validationError({
          Cursor: ["Cursor is not a valid snapshot list cursor."],
        });
      const page = rows.slice(after + 1, after + 1 + limit);
      const more = after + 1 + limit < rows.length;
      return ok({
        items: page.map((s) => ({
          id: s.id,
          widgetId: s.widgetId,
          metricId: s.metricId,
          metricVersion: s.metricVersion,
          sourceCutoff: s.sourceCutoff,
          capturedAt: s.capturedAt,
          schemaVersion: 2,
        })),
        nextCursor: more ? page.at(-1)!.id : null,
        hasNextPage: more,
      });
    },
  }),

  defineMockOperation<Ids & { snapshotId: string }, never, unknown>({
    id: "analytics.dashboards.snapshots.get",
    contract: kind("Analytics.Dashboards.GetSnapshot"),
    method: "GET",
    route:
      "/workspaces/:workspaceId/dashboards/:dashboardId/snapshots/:snapshotId",
    async handle({ params, store }) {
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const row = owned(store, params);
      const snapshot =
        row && ofDashboard(store, row).find((s) => s.id === params.snapshotId);
      if (!row || !snapshot) return notFound();
      const deleted = snapshot.boardIds.filter((id) => !store.getBoard(id));
      return ok({
        id: snapshot.id,
        dashboardId: row.id,
        widgetId: snapshot.widgetId,
        title: snapshot.title,
        widgetType: snapshot.widgetType,
        state: "Ready",
        notes: deleted.length > 0 ? ["SourceDeleted"] : [],
        deletedBoards: deleted.length,
        metric: {
          id: snapshot.metricId,
          version: snapshot.metricVersion,
          latestVersion: 1,
        },
        sourceCutoff: snapshot.sourceCutoff,
        capturedAt: snapshot.capturedAt,
        schemaVersion: 2,
        figures: recorded(store, snapshot.figures),
      });
    },
  }),
];
