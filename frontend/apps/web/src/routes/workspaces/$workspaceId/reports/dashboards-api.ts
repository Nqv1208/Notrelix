import type { OperationResponse } from "@notrelix/contracts";
import { markToneFor } from "@notrelix/features-workspace/core";
import {
  DASHBOARD_LAYOUTS,
  DASHBOARD_WIDGET_KINDS,
  DRAWN_AS,
  KIND_SIZE,
  METRIC_OF_KIND,
  type DashboardWidgetConfig,
  type DashboardWidgetKind,
  type ReportDrillDto,
  type ReportDto,
  type ReportExportJobDto,
  type ReportLayoutId,
  type ReportListItemDto,
  type ReportPersonDto,
  type ReportScopeDto,
  type ReportSharingDto,
  type ReportWidgetDto,
  type ReportWidgetOptionsDto,
  type ReportWidgetSize,
  type ReportWidgetSpec,
} from "@notrelix/features-workspace/web";
import type { ReportsApiClient } from "./reports-api";
import { readSpaceRows } from "./space-rows";

/**
 * The calls behind the dashboards on the real backend (`Analytics.Dashboards.*`), shaped like the
 * Reports pages read them: a dashboard is a `ReportDto`, a widget one of the four kinds the server
 * has, drawn as a status bar, a finished-against-created chart, a workload list or a table of
 * overdue items. Every call is quiet: the pages say what went wrong themselves.
 *
 * A write quotes the dashboard's version. The pages hold a dashboard, not its version, so each
 * write reads the current version first; a write the server refuses as stale (409) is a conflict
 * the page words. shortcut: a second writer between the read and the write is still caught by
 * the server, only the page's own stale copy is not; upgrade by carrying the version on the DTO.
 */

type Detail = NonNullable<
  OperationResponse<"Analytics.Dashboards.GetDashboard">
>;
type Summary = NonNullable<
  NonNullable<OperationResponse<"Analytics.Dashboards.ListDashboards">>["items"]
>[number];
type Widget = NonNullable<Detail["widgets"]>[number];
type WidgetItems = NonNullable<
  OperationResponse<"Analytics.Dashboards.GetDashboardWidgetItems">
>;

type DashboardExport = NonNullable<
  OperationResponse<"Analytics.Dashboards.GetExport">
>;
type DashboardSchedule = NonNullable<
  OperationResponse<"Analytics.Dashboards.ListSchedules">
>[number];

/** The figures of a dashboard kept as they were (the screen for them waits for a drawn board). */
export type DashboardSnapshotEntry = NonNullable<
  NonNullable<OperationResponse<"Analytics.Dashboards.ListSnapshots">>["items"]
>[number];
export type DashboardSnapshot =
  OperationResponse<"Analytics.Dashboards.GetSnapshot">;

/** A recurring delivery of one dashboard, as the owner reads it (the screen for it waits for a drawn board). */
export interface ReportScheduleDto {
  id: string;
  cadence: "daily" | "weekly" | "monthly";
  recipientUserIds: string[];
  nextRunAt: string;
  lastRunAt: string | null;
}

export const scheduleOf = (row: DashboardSchedule): ReportScheduleDto => ({
  id: row.id ?? "",
  cadence: (row.cadence ?? "weekly") as ReportScheduleDto["cadence"],
  recipientUserIds: row.recipientUserIds ?? [],
  nextRunAt: row.nextRunAt ?? "",
  lastRunAt: row.lastRunAt ?? null,
});

const QUIET = { skipGlobalErrorToast: true } as const;
const GRID = 12;
const MAIN = 8;
const SIDE = GRID - MAIN;
const HALF = SIDE;
const PAGE = 200;
const TIME_ZONE = "Asia/Ho_Chi_Minh";
/** A layout's widgets look back this many weeks, the middle of the four periods the add dialog offers. */
const LAYOUT_WEEKS = 8;

const root = (workspaceId: string) =>
  `/workspaces/${encodeURIComponent(workspaceId)}`;
const dashboardPath = (workspaceId: string, id: string) =>
  `${root(workspaceId)}/dashboards/${encodeURIComponent(id)}`;

/** What the pages word: the host fills them from its copy and the workspace it is in. */
export interface DashboardLabels {
  readonly workspaceName: string;
  readonly privateLabel: string;
  readonly untitled: string;
  readonly shareTarget: string;
  /** The name a widget of a starting layout gets. */
  readonly kindTitle: (kind: DashboardWidgetKind) => string;
  /** Whether the person may share with the whole workspace (the server still decides). */
  readonly canShareWithWorkspace: () => boolean;
}

interface Place {
  readonly x: number;
  readonly y: number;
  readonly w: number;
  readonly h: number;
}

/** The kinds' height on the grid when a widget is new. */
const HEIGHT: Readonly<Record<DashboardWidgetKind, number>> = {
  ItemsByStatus: 3,
  CompletedVsCreated: 4,
  OpenItemsPerAssignee: 5,
  OverdueItems: 5,
};

function kindOf(type: string | null | undefined): DashboardWidgetKind | null {
  return DASHBOARD_WIDGET_KINDS.find((kind) => kind === type) ?? null;
}

/** The size a place on the 12-column grid reads as: the right third is the side column. */
export function sizeOfPlace(place: Pick<Place, "x" | "w">): ReportWidgetSize {
  if (place.x >= MAIN) return "side";
  return place.w > HALF ? "wide" : "half";
}

/**
 * Where the widgets go for a layout: the wide and half widgets fill the main eight columns row by
 * row (two halves share a row), the side widgets stack in the last four.
 */
export function placesOf(
  list: readonly {
    readonly id: string;
    readonly size: ReportWidgetSize;
    readonly h: number;
  }[],
): Map<string, Place> {
  const places = new Map<string, Place>();
  let y = 0;
  const main = list.filter((widget) => widget.size !== "side");
  for (let index = 0; index < main.length; index += 1) {
    const widget = main[index]!;
    const next = main[index + 1];
    if (widget.size === "half" && next?.size === "half") {
      const h = Math.max(widget.h, next.h);
      places.set(widget.id, { x: 0, y, w: HALF, h });
      places.set(next.id, { x: HALF, y, w: HALF, h });
      y += h;
      index += 1;
    } else {
      places.set(widget.id, {
        x: 0,
        y,
        w: widget.size === "wide" ? MAIN : HALF,
        h: widget.h,
      });
      y += widget.h;
    }
  }
  let sideY = 0;
  for (const widget of list.filter((item) => item.size === "side")) {
    places.set(widget.id, { x: MAIN, y: sideY, w: SIDE, h: widget.h });
    sideY += widget.h;
  }
  return places;
}

function personOf(id: string, name: string | null): ReportPersonDto {
  return { id, name: name ?? "", tone: markToneFor(id) };
}

const BUCKET_OF: Readonly<
  Record<string, "todo" | "doing" | "review" | "done">
> = {
  Todo: "todo",
  InProgress: "doing",
  Review: "review",
  Done: "done",
};

const DAY_MS = 86_400_000;

/** One widget of a dashboard, drawn from the figures the server counted for this viewer. */
export function widgetOf(widget: Widget): ReportWidgetDto {
  const kind = kindOf(widget.type) ?? "ItemsByStatus";
  const figures = widget.figures;
  const place = {
    x: widget.x ?? 0,
    w: widget.w ?? HALF,
  };
  const size = sizeOfPlace(place);
  const id = widget.id ?? "";
  const title = widget.title ?? "";
  const base = {
    id,
    spec: {
      id,
      kind,
      size,
      title,
      config: widget.config as DashboardWidgetConfig | undefined,
    } satisfies ReportWidgetSpec,
    size,
    title,
    titleKey: null,
    staleAsOf: null,
    someBoardsHidden: figures?.someBoardsHidden === true,
    ...(widget.metric
      ? {
          definition: {
            version: widget.metric.version ?? 1,
            latestVersion: widget.metric.latestVersion ?? 1,
          },
        }
      : {}),
  };
  if (figures?.state === "Unavailable")
    return { ...base, kind: "unavailable", reason: "failed" };
  if (!figures || figures.state === "NoReadableBoards")
    return { ...base, kind: "unavailable", reason: "denied" };
  switch (DRAWN_AS[kind]) {
    case "flow": {
      const weeks = (figures.weeks ?? []).map((week) => ({
        from: (week.weekStart ?? "").slice(0, 10),
        completed: week.completed ?? 0,
        created: week.created ?? 0,
      }));
      return {
        ...base,
        kind: "flow",
        weeks,
        max: Math.max(
          1,
          ...weeks.flatMap((week) => [week.completed, week.created]),
        ),
      };
    }
    case "workload": {
      const rows = (figures.byAssignee ?? [])
        .filter((row) => (row.open ?? 0) > 0)
        .map((row) => ({
          // The key names the widget too: two workload widgets of one dashboard each have their own rows.
          key: `${id}:${row.userId ?? "none"}`,
          person: row.userId ? personOf(row.userId, row.name ?? null) : null,
          open: row.open ?? 0,
          overdue: row.overdue ?? 0,
        }));
      return {
        ...base,
        kind: "workload",
        total: rows.reduce((sum, row) => sum + row.open, 0),
        max: Math.max(1, ...rows.map((row) => row.open)),
        rows,
      };
    }
    case "table": {
      const now = Date.parse(figures.generatedAt ?? "") || 0;
      const items = (figures.overdue ?? []).map((item) => {
        const due = Date.parse(item.dueAt ?? "") || 0;
        return {
          id: item.itemId ?? "",
          key: item.itemKey ?? "",
          title: item.name ?? "",
          boardId: item.boardId ?? "",
          bucket: "todo" as const,
          statusLabel: "",
          assignee: null,
          day: (item.dueAt ?? "").slice(0, 10),
          priority: "medium" as const,
          overdueDays: Math.max(0, Math.floor((now - due) / DAY_MS)),
          module: null,
          awaitingViewer: false,
          boardName: item.boardTitle ?? null,
        };
      });
      return {
        ...base,
        kind: "table",
        items,
        total: figures.overdueTotal ?? items.length,
      };
    }
    default: {
      const counts = { todo: 0, doing: 0, review: 0, done: 0 };
      // An item with no status of its own counts as to do: the four bars always add up to the total.
      for (const row of figures.byStatus ?? [])
        counts[BUCKET_OF[row.category ?? ""] ?? "todo"] += row.count ?? 0;
      return {
        ...base,
        kind: "status",
        total: figures.total ?? 0,
        counts,
      };
    }
  }
}

function scopeOf(
  workspaceId: string,
  visibility: string | null | undefined,
  labels: DashboardLabels,
): ReportScopeDto {
  return visibility === "Workspace"
    ? {
        id: workspaceId,
        label: labels.workspaceName,
        tone: markToneFor(workspaceId),
      }
    : { id: "private", label: labels.privateLabel, tone: "gold" };
}

/**
 * The page's export job. Its id carries the dashboard because the server reads a job under its dashboard. The link
 * is the page's own (see `getExport`), and the 24 hour life is said by the dialog, so no expiry is carried.
 */
export function exportJobOf(
  dashboardId: string,
  job: DashboardExport,
): ReportExportJobDto {
  const status =
    job.status === "completed"
      ? "done"
      : job.status === "failed" ||
          job.status === "expired" ||
          job.status === "running"
        ? job.status
        : "queued";
  return {
    id: `${dashboardId}:${job.id}`,
    format: "csv",
    status,
    startedAt: job.createdAt ?? "",
    filename: job.fileName ?? "dashboard.csv",
    downloadUrl: null,
    expiresAt: null,
  };
}

/** One dashboard of the list. */
export function listItemOf(
  workspaceId: string,
  row: Summary,
  labels: DashboardLabels,
): ReportListItemDto {
  const shared = row.visibility === "Workspace";
  return {
    id: row.id ?? "",
    name: row.name ?? null,
    scope: scopeOf(workspaceId, row.visibility, labels),
    owner: row.ownerUserId
      ? personOf(row.ownerUserId, row.ownerName ?? null)
      : null,
    access: row.isOwner ? "edit" : "view",
    mine: row.isOwner === true,
    sourceBoardName: null,
    multiSource: false,
    widgetCount: row.widgetCount ?? 0,
    sharedWith: shared ? [labels.workspaceName] : [],
    includesViewer: shared,
    excludedBoardCount: 0,
    updatedAt: row.updatedAt ?? row.createdAt ?? "",
    archived: row.status === "Archived",
  };
}

/** One dashboard, open. */
export function reportOf(
  workspaceId: string,
  detail: Detail,
  labels: DashboardLabels,
): ReportDto {
  const widgets = (detail.widgets ?? []).map(widgetOf);
  const shared = detail.visibility === "Workspace";
  const generated = (detail.widgets ?? [])
    .map((widget) => widget.figures?.generatedAt)
    .find((at): at is string => typeof at === "string");
  const updatedAt = detail.updatedAt ?? detail.createdAt ?? "";
  return {
    id: detail.id ?? "",
    version: detail.version,
    archived: detail.status === "Archived",
    name: detail.name ?? null,
    scope: scopeOf(workspaceId, detail.visibility, labels),
    owner: detail.ownerUserId
      ? personOf(detail.ownerUserId, detail.ownerName ?? null)
      : null,
    sharedWith: shared ? [labels.workspaceName] : [],
    includesViewer: shared,
    access: detail.isOwner ? "edit" : "view",
    createdAt: detail.createdAt ?? "",
    updatedAt,
    dataAsOf: generated ?? updatedAt,
    timeZone: TIME_ZONE,
    excludedBoardCount: 0,
    someBoardsHidden: widgets.some((widget) => widget.someBoardsHidden),
    sourceBoard: null,
    filters: { board: null, time: null, assignee: null, sources: null },
    summary: null,
    widgets,
  };
}

const unsupported = (..._args: unknown[]): Promise<never> =>
  Promise.reject(new Error("Not part of dashboards"));

type ReportCatalogMetricRow = {
  id?: string;
  version?: number;
  name?: string;
  meaning?: string;
  unit?: string;
  freshness?: string;
};

export function createDashboardsApi(
  api: ReportsApiClient,
  labels: DashboardLabels,
) {
  const detail = (workspaceId: string, id: string) =>
    api.get<Detail>(dashboardPath(workspaceId, id), QUIET);
  const open = async (workspaceId: string, id: string) =>
    reportOf(workspaceId, await detail(workspaceId, id), labels);
  /** The files made in this session by id: a CSV is built on the spot, so its job is already done. */
  const files = new Map<string, string>();
  /** The version the next write quotes: read again before every write, as each write moves it. */
  const versionOf = async (workspaceId: string, id: string) =>
    (await detail(workspaceId, id)).version ?? 0;

  async function listPage(
    workspaceId: string,
    archived: boolean,
  ): Promise<ReportListItemDto[]> {
    const rows: ReportListItemDto[] = [];
    let cursor: string | null = null;
    for (;;) {
      const query: string = `?limit=${PAGE}${archived ? "&archived=true" : ""}${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ""}`;
      const page: NonNullable<
        OperationResponse<"Analytics.Dashboards.ListDashboards">
      > = await api.get(`${root(workspaceId)}/dashboards${query}`, QUIET);
      rows.push(
        ...(page.items ?? []).map((row) =>
          listItemOf(workspaceId, row, labels),
        ),
      );
      cursor = page.hasNextPage ? (page.nextCursor ?? null) : null;
      if (!cursor) return rows;
    }
  }

  /** Adds one widget at the bottom of its column; answers the dashboard and the widget as drawn. */
  /** Adds one widget at the bottom of its column; answers its id. */
  async function postWidget(
    workspaceId: string,
    id: string,
    spec: ReportWidgetSpec,
  ) {
    const current = await detail(workspaceId, id);
    const kind = kindOf(spec.kind);
    if (!kind || !spec.config) throw new Error("Not a dashboard widget");
    const size = spec.size;
    const below = (current.widgets ?? [])
      .filter(
        (widget) =>
          (sizeOfPlace({ x: widget.x ?? 0, w: widget.w ?? 0 }) === "side") ===
          (size === "side"),
      )
      .reduce(
        (end, widget) => Math.max(end, (widget.y ?? 0) + (widget.h ?? 0)),
        0,
      );
    const added = await api.post<string>(
      `${dashboardPath(workspaceId, id)}/widgets`,
      {
        title: spec.title ?? "",
        type: DASHBOARD_WIDGET_KINDS.indexOf(kind),
        config: spec.config,
        x: size === "side" ? MAIN : 0,
        y: below,
        w: size === "wide" ? MAIN : HALF,
        h: HEIGHT[kind],
        expectedVersion: current.version ?? 0,
      },
      QUIET,
    );
    return added;
  }

  /** Adds one widget; answers the dashboard and the widget as drawn. */
  async function addWidget(
    workspaceId: string,
    id: string,
    spec: ReportWidgetSpec,
  ) {
    const added = await postWidget(workspaceId, id, spec);
    const report = await open(workspaceId, id);
    return {
      report,
      widget: report.widgets.find((widget) => widget.id === added) ?? null,
    };
  }

  return {
    async list(workspaceId: string) {
      const [active, archived] = await Promise.all([
        listPage(workspaceId, false),
        listPage(workspaceId, true),
      ]);
      return {
        serverTime: new Date().toISOString(),
        reports: [...active, ...archived],
      };
    },
    get(workspaceId: string, id: string, _assigneeId: string | null) {
      return open(workspaceId, id);
    },
    async create(workspaceId: string) {
      const id = await api.post<string>(
        `${root(workspaceId)}/dashboards`,
        { name: labels.untitled },
        QUIET,
      );
      return open(workspaceId, id);
    },
    /** Copies the configuration into a new private dashboard the caller owns; answers the copy. */
    async duplicate(workspaceId: string, id: string, name: string) {
      const copy = await api.post<string>(
        `${dashboardPath(workspaceId, id)}/duplicate`,
        { name },
        QUIET,
      );
      return open(workspaceId, copy);
    },
    async rename(workspaceId: string, id: string, name: string) {
      await api.put<void>(
        dashboardPath(workspaceId, id),
        { name, expectedVersion: await versionOf(workspaceId, id) },
        QUIET,
      );
      return open(workspaceId, id);
    },
    async remove(workspaceId: string, id: string) {
      const version = await versionOf(workspaceId, id);
      await api.delete<void>(
        `${dashboardPath(workspaceId, id)}?expectedVersion=${version}`,
        QUIET,
      );
    },
    async archive(workspaceId: string, id: string) {
      await api.post<void>(
        `${dashboardPath(workspaceId, id)}/archive`,
        { expectedVersion: await versionOf(workspaceId, id) },
        QUIET,
      );
      return open(workspaceId, id);
    },
    async restore(workspaceId: string, id: string) {
      await api.post<void>(
        `${dashboardPath(workspaceId, id)}/restore`,
        { expectedVersion: await versionOf(workspaceId, id) },
        QUIET,
      );
      return open(workspaceId, id);
    },
    addWidget,
    /**
     * Saves a layout: the widgets the person dropped are removed, the ones moved or resized get
     * their new place. Widgets are added when they are made, never here.
     */
    async saveWidgets(
      workspaceId: string,
      id: string,
      specs: readonly ReportWidgetSpec[],
    ) {
      const current = await detail(workspaceId, id);
      const existing = new Map(
        (current.widgets ?? []).map((widget) => [widget.id ?? "", widget]),
      );
      const keep = specs.filter((spec) => existing.has(spec.id));
      for (const widget of existing.values()) {
        if (keep.some((spec) => spec.id === widget.id)) continue;
        await api.delete<void>(
          `${dashboardPath(workspaceId, id)}/widgets/${encodeURIComponent(widget.id ?? "")}?expectedVersion=${await versionOf(workspaceId, id)}`,
          QUIET,
        );
      }
      const places = placesOf(
        keep.map((spec) => ({
          id: spec.id,
          size: spec.size,
          h: existing.get(spec.id)?.h ?? 4,
        })),
      );
      for (const [widgetId, place] of places) {
        const was = existing.get(widgetId);
        if (
          was &&
          was.x === place.x &&
          was.y === place.y &&
          was.w === place.w &&
          was.h === place.h
        )
          continue;
        await api.put<void>(
          `${dashboardPath(workspaceId, id)}/widgets/${encodeURIComponent(widgetId)}/position`,
          { ...place, expectedVersion: await versionOf(workspaceId, id) },
          QUIET,
        );
      }
      return open(workspaceId, id);
    },
    async getSharing(
      workspaceId: string,
      id: string,
    ): Promise<ReportSharingDto> {
      const current = await detail(workspaceId, id);
      const shared = current.visibility === "Workspace";
      const manager = labels.canShareWithWorkspace();
      return {
        targets: [
          {
            id: workspaceId,
            label: labels.shareTarget,
            tone: markToneFor(workspaceId),
          },
        ],
        selected: shared ? [workspaceId] : [],
        canEdit:
          current.isOwner === true &&
          current.status === "Active" &&
          (manager || shared),
        needsManager: !manager,
      };
    },
    async saveSharing(
      workspaceId: string,
      id: string,
      scopeIds: readonly string[],
    ) {
      await api.put<void>(
        `${dashboardPath(workspaceId, id)}/visibility`,
        {
          // Private = 0, Workspace = 1; Public is never offered.
          visibility: scopeIds.includes(workspaceId) ? 1 : 0,
          expectedVersion: await versionOf(workspaceId, id),
        },
        QUIET,
      );
      return open(workspaceId, id);
    },
    /** The boards and spaces a widget may cover: the ones the owner can read. */
    async widgetOptions(workspaceId: string): Promise<ReportWidgetOptionsDto> {
      const [boards, spaces, catalog] = await Promise.all([
        api.get<
          { id?: string; title?: string | null; isArchived?: boolean }[] | null
        >(`${root(workspaceId)}/boards`, QUIET),
        readSpaceRows(api, workspaceId),
        api.get<{ metrics?: ReportCatalogMetricRow[] } | null>(
          `${root(workspaceId)}/metrics`,
          QUIET,
        ),
      ]);
      return {
        boards: (boards ?? [])
          .filter((board) => board.id && !board.isArchived)
          .map((board) => ({
            id: board.id ?? "",
            name: board.title ?? "",
            dimensions: [],
          })),
        spaces: (spaces ?? [])
          .filter((space) => space.id && !space.isArchived)
          .map((space) => ({ id: space.id ?? "", name: space.name ?? "" })),
        metrics: [],
        filters: [],
        catalog: (catalog?.metrics ?? []).map((metric) => ({
          id: metric.id ?? "",
          version: metric.version ?? 1,
          name: metric.name ?? "",
          meaning: metric.meaning ?? "",
          unit: metric.unit ?? "count",
          freshness: metric.freshness === "Projected" ? "Projected" : "Live",
        })),
      };
    },
    /** Every figure is counted when the dashboard is read, so reloading is reading it again. */
    refresh(workspaceId: string, id: string) {
      return open(workspaceId, id);
    },
    /**
     * Fills an empty dashboard with the widgets of a starting layout, over every board the viewer may read, each
     * showing the newest released version of its Metric. A failure leaves the widgets added so far (the owner can
     * remove them or add the rest); the page says the layout was not applied.
     */
    async applyLayout(
      workspaceId: string,
      id: string,
      layout: ReportLayoutId,
    ): Promise<ReportDto> {
      const catalog = await api.get<{
        metrics?: ReportCatalogMetricRow[];
      } | null>(`${root(workspaceId)}/metrics`, QUIET);
      for (const kind of DASHBOARD_LAYOUTS[layout]) {
        const released = (catalog?.metrics ?? [])
          .filter((metric) => metric.id === METRIC_OF_KIND[kind])
          .reduce((latest, metric) => Math.max(latest, metric.version ?? 1), 0);
        await postWidget(workspaceId, id, {
          id: "",
          kind,
          size: KIND_SIZE[kind],
          title: labels.kindTitle(kind),
          config: {
            ...(released > 0
              ? { schemaVersion: 2 as const, metricVersion: released }
              : {}),
            scope: {},
            weeks: LAYOUT_WEEKS,
          },
        });
      }
      return open(workspaceId, id);
    },
    /** The open items behind one workload row; `key` is `<widget id>:<person id | none>`. */
    async drilldown(
      workspaceId: string,
      id: string,
      key: string,
    ): Promise<ReportDrillDto> {
      const split = key.indexOf(":");
      const widgetId = key.slice(0, split);
      const who = key.slice(split + 1);
      const query =
        who === "none"
          ? "unassigned=true"
          : `assigneeId=${encodeURIComponent(who)}`;
      const list = await api.get<WidgetItems>(
        `${dashboardPath(workspaceId, id)}/widgets/${encodeURIComponent(widgetId)}/items?${query}`,
        QUIET,
      );
      const asOf = list.generatedAt ?? "";
      const now = Date.parse(asOf) || 0;
      return {
        person: list.assigneeId
          ? personOf(list.assigneeId, list.assigneeName ?? null)
          : null,
        items: (list.items ?? []).map((item) => {
          const due = item.dueAt ? Date.parse(item.dueAt) : null;
          return {
            id: item.itemId ?? "",
            key: item.itemKey ?? "",
            title: item.name ?? "",
            boardId: item.boardId ?? "",
            boardName: item.boardTitle ?? null,
            day: (item.dueAt ?? "").slice(0, 10),
            overdueDays:
              due === null ? 0 : Math.max(0, Math.floor((now - due) / DAY_MS)),
          };
        }),
        board: null,
        total: list.total ?? 0,
        someBoardsHidden: list.someBoardsHidden === true,
        dataAsOf: asOf,
        timeZone: TIME_ZONE,
      };
    },
    /**
     * The server builds the CSV in the background for the person who asked, from the figures their screen shows. This
     * answers the job at once (queued); the page reads it with `getExport` until it is done. Only csv exists on dashboards.
     */
    async startExport(
      workspaceId: string,
      id: string,
      format: "pdf" | "csv",
    ): Promise<ReportExportJobDto> {
      if (format !== "csv") throw new Error("Only csv is available");
      const job = await api.post<DashboardExport>(
        `${dashboardPath(workspaceId, id)}/exports`,
        { format },
        QUIET,
      );
      return exportJobOf(id, job);
    },
    /** Reads the job; a completed one is fetched with the person's own session and handed over as a link in this page. */
    async getExport(
      workspaceId: string,
      jobId: string,
    ): Promise<ReportExportJobDto> {
      const [dashboardId, exportId] = jobId.split(":");
      if (!dashboardId || !exportId) throw new Error("Export not found");
      const path = `${dashboardPath(workspaceId, dashboardId)}/exports/${exportId}`;
      const job = await api.get<DashboardExport>(path, QUIET);
      const drawn = exportJobOf(dashboardId, job);
      if (drawn.status !== "done" || !job.downloadPath) return drawn;
      const kept = files.get(jobId);
      if (kept) return { ...drawn, downloadUrl: kept };
      const url = URL.createObjectURL(
        await api.getBlob(`${path}/content`, QUIET),
      );
      files.set(jobId, url);
      return { ...drawn, downloadUrl: url };
    },
    /** The owner sends the dashboard on a cadence; each recipient gets a file of what they may read at that moment and an Inbox notice. */
    async createSchedule(
      workspaceId: string,
      id: string,
      cadence: ReportScheduleDto["cadence"],
      recipientUserIds: string[],
    ): Promise<ReportScheduleDto> {
      return scheduleOf(
        await api.post<DashboardSchedule>(
          `${dashboardPath(workspaceId, id)}/schedules`,
          { cadence, recipientUserIds },
          QUIET,
        ),
      );
    },
    async listSchedules(
      workspaceId: string,
      id: string,
    ): Promise<ReportScheduleDto[]> {
      const rows = await api.get<DashboardSchedule[]>(
        `${dashboardPath(workspaceId, id)}/schedules`,
        QUIET,
      );
      return rows.map(scheduleOf);
    },
    async deleteSchedule(
      workspaceId: string,
      id: string,
      scheduleId: string,
    ): Promise<void> {
      await api.delete<void>(
        `${dashboardPath(workspaceId, id)}/schedules/${encodeURIComponent(scheduleId)}`,
        QUIET,
      );
    },
    /** The owner keeps the figures of every widget as they are now; a repeat in the same minute stores nothing new. */
    async captureSnapshots(workspaceId: string, id: string): Promise<number> {
      const answer = await api.post<
        OperationResponse<"Analytics.Dashboards.CaptureSnapshots">
      >(`${dashboardPath(workspaceId, id)}/snapshots`, undefined, QUIET);
      return answer.stored ?? 0;
    },
    /** One page of the snapshots, newest first; `nextCursor` is null on the last page. */
    async listSnapshots(
      workspaceId: string,
      id: string,
      cursor?: string,
    ): Promise<{
      items: DashboardSnapshotEntry[];
      nextCursor: string | null;
    }> {
      const page = await api.get<
        OperationResponse<"Analytics.Dashboards.ListSnapshots">
      >(
        `${dashboardPath(workspaceId, id)}/snapshots${cursor ? `?cursor=${encodeURIComponent(cursor)}` : ""}`,
        QUIET,
      );
      return { items: page.items ?? [], nextCursor: page.nextCursor ?? null };
    },
    /** One snapshot with its recorded figures and, in `notes`, what changed since. */
    getSnapshot(
      workspaceId: string,
      id: string,
      snapshotId: string,
    ): Promise<DashboardSnapshot> {
      return api.get<DashboardSnapshot>(
        `${dashboardPath(workspaceId, id)}/snapshots/${encodeURIComponent(snapshotId)}`,
        QUIET,
      );
    },
    previewWidget: unsupported as (
      workspaceId: string,
      spec: ReportWidgetSpec,
    ) => Promise<{ widget: ReportWidgetDto; dataAsOf: string }>,
  };
}

export type DashboardsApi = ReturnType<typeof createDashboardsApi>;
