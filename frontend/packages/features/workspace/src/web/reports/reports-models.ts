import type { MarkToneId } from "../../core/model/navigation";
import type { WorkPriority, WorkStatusBucket } from "../home/home-models";

/**
 * The shape the Reports pages read (gap `CTR-GAP-REPORTS`, see
 * docs/superpowers/be-blockers-2026-10.md, "BE requirement from FE: Reports").
 * A report is read-only over boards: it counts what the viewer may see and
 * never changes an item. Days are Hanoi days as "YYYY-MM-DD"; moments are ISO
 * instants shown in the report's time zone.
 */

export interface ReportPersonDto {
  readonly id: string;
  readonly name: string;
  readonly tone: MarkToneId;
}

export interface ReportScopeDto {
  readonly id: string;
  readonly label: string;
  readonly tone: MarkToneId;
}

export type ReportAccess = "edit" | "view";
export type ReportWidgetSize = "wide" | "half" | "side";
export type ReportGroupBy =
  "assignee" | "status" | "priority" | "module" | "week";
export type ReportMetric = "count" | "overdue";
export type ReportFilterId =
  "not-done" | "overdue" | "assigned" | "unassigned" | "high-priority";
export type ReportWidgetType =
  | "number"
  | "columns"
  | "line"
  | "donut"
  | "progress"
  | "workload"
  | "table"
  | "note";

/** What is stored of a widget; its numbers are read, never stored. */
export interface ReportWidgetSpec {
  readonly id: string;
  readonly kind: string;
  readonly size: ReportWidgetSize;
  /** A dashboard widget's contract: what it covers and for how many weeks. */
  readonly config?: DashboardWidgetConfig;
  readonly title?: string | null;
  readonly titleKey?: string | null;
  readonly boardId?: string | null;
  readonly metric?: ReportMetric;
  readonly groupBy?: ReportGroupBy;
  readonly filters?: readonly ReportFilterId[];
  readonly text?: string | null;
  readonly authorId?: string | null;
  readonly writtenOn?: string | null;
}

/**
 * What a dashboard widget covers (`{ scope: { boardIds?, spaceIds? }, weeks }`). No ids = every board the
 * viewer may read.
 */
export interface DashboardWidgetConfig {
  readonly scope: {
    readonly boardIds?: readonly string[];
    readonly spaceIds?: readonly string[];
  };
  readonly weeks: DashboardWeeks;
  /** Schema 2 names the Metric version shown; a schema 1 row has none and reads as version 1. */
  readonly schemaVersion?: 2;
  readonly metricVersion?: number;
}

export type DashboardWeeks = 4 | 8 | 12 | 26;
export const DASHBOARD_WEEKS: readonly DashboardWeeks[] = [4, 8, 12, 26];

/** The four widget kinds a dashboard has, as the server names them. */
export type DashboardWidgetKind =
  | "ItemsByStatus"
  | "CompletedVsCreated"
  | "OpenItemsPerAssignee"
  | "OverdueItems";
export const DASHBOARD_WIDGET_KINDS: readonly DashboardWidgetKind[] = [
  "ItemsByStatus",
  "CompletedVsCreated",
  "OpenItemsPerAssignee",
  "OverdueItems",
];

/**
 * The widget a dashboard kind is drawn as (the kind of `ReportWidgetDto`). The mock builder's other kinds
 * (number, columns, line, donut, progress, note) have no dashboard counterpart: the real backend does not
 * offer them.
 */
export const DRAWN_AS: Readonly<
  Record<DashboardWidgetKind, ReportWidgetDto["kind"]>
> = {
  ItemsByStatus: "status",
  CompletedVsCreated: "flow",
  OpenItemsPerAssignee: "workload",
  OverdueItems: "table",
};

/** What the screens may offer, by what the connected backend serves. */
export interface ReportCapabilities {
  /** Archive, restore and the archived tab (dashboards). */
  readonly archive: boolean;
  /** The filter bar and its toggle. */
  readonly filters: boolean;
  readonly export: boolean;
  /** The file formats the export dialog offers (the first is chosen at first). */
  readonly exportFormats: readonly ("pdf" | "csv")[];
  readonly reload: boolean;
  /** The list behind a workload row. */
  readonly drill: boolean;
  /** The starting layouts of an empty report. */
  readonly layouts: boolean;
  /** Real dashboards: the add dialog of dashboard widgets (kind, scope, weeks), the work report link, the hidden-boards note. */
  readonly dashboards: boolean;
}

export const FULL_CAPABILITIES: ReportCapabilities = {
  archive: false,
  filters: true,
  export: true,
  exportFormats: ["pdf", "csv"],
  reload: true,
  drill: true,
  layouts: true,
  dashboards: false,
};

export const DASHBOARD_CAPABILITIES: ReportCapabilities = {
  archive: true,
  filters: false,
  export: true,
  exportFormats: ["csv"],
  reload: true,
  drill: true,
  layouts: true,
  dashboards: true,
};

export interface ReportGroupRow {
  readonly key: string;
  readonly label: string;
  readonly count: number;
  readonly person: ReportPersonDto | null;
  /** The row of items that have no value ("Chưa giao", "Chưa đặt"). */
  readonly none: boolean;
  readonly priority: WorkPriority | null;
  readonly bucket: WorkStatusBucket | null;
  readonly tone?: MarkToneId;
}

export interface ReportDueItem {
  readonly id: string;
  readonly key: string;
  readonly title: string;
  readonly boardId: string;
  readonly bucket: WorkStatusBucket;
  readonly statusLabel: string;
  readonly assignee: ReportPersonDto | null;
  readonly day: string;
  readonly priority: WorkPriority;
  readonly overdueDays: number;
  readonly module: string | null;
  readonly awaitingViewer: boolean;
  /** The board the item is on, shown when the item has no status of its own to show. */
  readonly boardName?: string | null;
}

export interface ReportVelocityWeek {
  readonly from: string;
  readonly to: string;
  readonly count: number | null;
  readonly state: "past" | "current" | "future";
}

interface WidgetBase {
  readonly id: string;
  readonly spec: ReportWidgetSpec;
  readonly size: ReportWidgetSize;
  readonly title: string | null;
  readonly titleKey: string | null;
  /** Set while the widget is recomputed: the moment its numbers are from. */
  readonly staleAsOf: string | null;
  /** The widget names boards the viewer may not read; they are left out and never counted. */
  readonly someBoardsHidden?: boolean;
  /** The Metric version the widget shows and the newest released one (dashboards). */
  readonly definition?: {
    readonly version: number;
    readonly latestVersion: number;
  };
}

export type ReportWidgetDto = WidgetBase &
  (
    | {
        readonly kind: "status";
        readonly total: number;
        readonly counts: Readonly<Record<WorkStatusBucket, number>>;
      }
    | {
        readonly kind: "velocity";
        readonly weeks: readonly ReportVelocityWeek[];
        readonly past: readonly number[];
        readonly average: number;
        readonly pace: number | null;
        readonly openCount: number;
        readonly weeksLeft: number | null;
        readonly launchDate: string | null;
        readonly yMax: number;
        readonly verdict: "late" | "ontrack" | "none";
      }
    | {
        readonly kind: "bars";
        readonly variant: "module" | "priority" | "department";
        readonly subtitle: "open" | "all" | "week-done" | "week-overdue";
        readonly total: number;
        readonly max: number;
        readonly rows: readonly ReportGroupRow[];
        readonly tone?: "accent" | "danger";
        readonly weekFrom?: string;
        readonly weekTo?: string;
      }
    | {
        readonly kind: "due" | "table";
        readonly from?: string;
        readonly to?: string;
        readonly items: readonly ReportDueItem[];
        readonly total?: number;
      }
    | {
        readonly kind: "workload";
        readonly total: number;
        readonly max: number;
        readonly rows: readonly {
          readonly key: string;
          readonly person: ReportPersonDto | null;
          readonly open: number;
          readonly overdue: number;
        }[];
      }
    | {
        /** Completed against created per week (a dashboard widget). */
        readonly kind: "flow";
        readonly weeks: readonly {
          readonly from: string;
          readonly completed: number;
          readonly created: number;
        }[];
        readonly max: number;
      }
    | {
        /**
         * No figure, never a zero: the viewer may read none of the boards the widget names (`denied`, the default),
         * or the source could not be read just now (`failed`).
         */
        readonly kind: "unavailable";
        readonly reason?: "denied" | "failed";
      }
    | {
        readonly kind: "note";
        readonly author: ReportPersonDto | null;
        readonly at: string | null;
        readonly paragraphs: readonly string[];
      }
    | {
        readonly kind: "progress";
        readonly done: number;
        readonly total: number;
        readonly boardId?: string | null;
        readonly boardName: string | null;
        readonly launchDate: string | null;
        readonly daysLeft: number | null;
        readonly overdue: number;
        readonly link: boolean;
      }
    | {
        readonly kind: "number";
        readonly value: number;
        readonly of: number;
        readonly metric: ReportMetric;
        readonly boardName: string | null;
        readonly total: number;
      }
    | {
        readonly kind: "columns" | "line" | "donut";
        readonly groupBy: ReportGroupBy;
        readonly rows: readonly ReportGroupRow[];
        readonly max: number;
        readonly metric: ReportMetric;
        readonly boardName: string | null;
        readonly total: number;
      }
  );

export interface ReportSummaryDto {
  readonly done: number;
  readonly total: number;
  readonly overdue: number;
  readonly dueSoon: number;
  readonly launchDate: string | null;
  readonly daysToLaunch: number | null;
}

export type ReportTimeFilter =
  | { readonly kind: "until"; readonly day: string }
  | { readonly kind: "week"; readonly from: string; readonly to: string };

export interface ReportFiltersDto {
  readonly board: {
    readonly selectedId: string;
    readonly options: readonly { id: string; name: string }[];
  } | null;
  readonly time: ReportTimeFilter | null;
  readonly assignee: {
    readonly options: readonly { id: string; name: string }[];
  } | null;
  readonly sources: { readonly departments: readonly string[] } | null;
}

export interface ReportDto {
  readonly id: string;
  /** The version a write quotes (dashboards). */
  readonly version?: number;
  readonly archived?: boolean;
  /** Some widget leaves out boards the viewer may not read (dashboards): said, never counted. */
  readonly someBoardsHidden?: boolean;
  /** null = a report nobody named yet. */
  readonly name: string | null;
  readonly scope: ReportScopeDto;
  readonly owner: ReportPersonDto | null;
  readonly sharedWith: readonly string[];
  readonly includesViewer: boolean;
  readonly access: ReportAccess;
  readonly createdAt: string;
  readonly updatedAt: string;
  readonly dataAsOf: string;
  readonly timeZone: string;
  readonly excludedBoardCount: number;
  readonly sourceBoard: { readonly id: string; readonly name: string } | null;
  readonly filters: ReportFiltersDto;
  readonly summary: ReportSummaryDto | null;
  readonly widgets: readonly ReportWidgetDto[];
}

export interface ReportListItemDto {
  readonly id: string;
  readonly archived?: boolean;
  readonly someBoardsHidden?: boolean;
  readonly name: string | null;
  readonly scope: ReportScopeDto;
  readonly owner: ReportPersonDto | null;
  readonly access: ReportAccess;
  readonly mine: boolean;
  readonly sourceBoardName: string | null;
  readonly multiSource: boolean;
  readonly widgetCount: number | null;
  readonly sharedWith: readonly string[];
  readonly includesViewer: boolean;
  readonly excludedBoardCount: number;
  readonly updatedAt: string;
}

/** One item of the list behind a row: what a dashboard's list knows is the key, the title, the board and the due day. */
export type ReportDrillItem = Pick<
  ReportDueItem,
  "id" | "key" | "title" | "boardId" | "day" | "overdueDays" | "boardName"
> &
  Partial<
    Pick<
      ReportDueItem,
      "bucket" | "statusLabel" | "priority" | "module" | "awaitingViewer"
    >
  >;

export interface ReportDrillDto {
  readonly person: ReportPersonDto | null;
  readonly items: readonly ReportDrillItem[];
  /** The one board the list is from; null when the widget covers several (dashboards). */
  readonly board: { readonly id: string; readonly name: string } | null;
  /** Every open item of the row when the list holds only the first of them (dashboards). */
  readonly total?: number;
  /** The widget names boards the viewer may not read; the list leaves them out (dashboards). */
  readonly someBoardsHidden?: boolean;
  readonly dataAsOf: string;
  readonly timeZone: string;
}

export interface ReportExportJobDto {
  readonly id: string;
  readonly format: "pdf" | "csv";
  /** queued and running are in progress; failed and expired end the job (a new one may be asked for). */
  readonly status: "queued" | "running" | "done" | "failed" | "expired";
  readonly startedAt: string;
  readonly filename: string;
  readonly downloadUrl: string | null;
  readonly expiresAt: string | null;
}

/** One released Metric of the catalog: what a widget of that kind counts, as the server states it. */
export interface ReportCatalogMetric {
  readonly id: string;
  readonly version: number;
  readonly name: string;
  readonly meaning: string;
  readonly unit: string;
  readonly freshness: "Live" | "Projected";
}

/** The Metric a dashboard widget kind shows (`MetricCatalog.IdOf` on the server). */
export const METRIC_OF_KIND: Readonly<Record<DashboardWidgetKind, string>> = {
  ItemsByStatus: "items-by-status",
  CompletedVsCreated: "completed-vs-created",
  OpenItemsPerAssignee: "open-items-per-assignee",
  OverdueItems: "overdue-items",
};

export interface ReportWidgetOptionsDto {
  /** The released Metrics the caller may build on; absent when the backend has no catalog. */
  readonly catalog?: readonly ReportCatalogMetric[];
  /** The spaces a dashboard widget may cover (dashboards). */
  readonly spaces?: readonly { readonly id: string; readonly name: string }[];
  readonly boards: readonly {
    readonly id: string;
    readonly name: string;
    readonly dimensions: readonly ReportGroupBy[];
  }[];
  readonly metrics: readonly ReportMetric[];
  readonly filters: readonly ReportFilterId[];
}

export interface ReportSharingDto {
  readonly targets: readonly ReportScopeDto[];
  readonly selected: readonly string[];
  readonly canEdit: boolean;
  /** Why a person who may not change it cannot (dashboards: sharing with the workspace needs a manager). */
  readonly needsManager?: boolean;
}

export type ReportLayoutId = "project" | "team" | "deadline";

/** Where a new widget of each kind goes: the width it takes on the dashboard grid. */
export const KIND_SIZE: Readonly<
  Record<DashboardWidgetKind, ReportWidgetSize>
> = {
  ItemsByStatus: "half",
  CompletedVsCreated: "wide",
  OpenItemsPerAssignee: "side",
  OverdueItems: "wide",
};

/** The widgets of each starting layout, in the order they are added (each over every board the viewer may read). */
export const DASHBOARD_LAYOUTS: Readonly<
  Record<ReportLayoutId, readonly DashboardWidgetKind[]>
> = {
  project: ["ItemsByStatus", "CompletedVsCreated", "OverdueItems"],
  team: ["OpenItemsPerAssignee", "OverdueItems", "ItemsByStatus"],
  deadline: ["OverdueItems", "CompletedVsCreated"],
};

export type ReportListFilter = "mine" | "shared" | "all" | "archived";

export const DEFAULT_WIDGET_NAME_LIMIT = 80;

/** Widget types the add dialog offers, in the mockup's order. */
export const WIDGET_TYPES: readonly ReportWidgetType[] = [
  "number",
  "columns",
  "line",
  "donut",
  "progress",
  "workload",
  "table",
  "note",
];

/** The widget types that group by a dimension. */
export const GROUPED_TYPES: ReadonlySet<ReportWidgetType> = new Set([
  "columns",
  "line",
  "donut",
]);

export function widgetNeedsSource(type: ReportWidgetType): boolean {
  return type !== "note";
}

/** Moves the widget at `from` to `to`, shifting the ones between. */
export function moveWidget<T>(
  list: readonly T[],
  from: number,
  to: number,
): T[] {
  if (
    from === to ||
    from < 0 ||
    to < 0 ||
    from >= list.length ||
    to >= list.length
  )
    return [...list];
  const next = [...list];
  const [item] = next.splice(from, 1);
  next.splice(to, 0, item as T);
  return next;
}

/** The index of the next widget of the same column group in a direction. */
export function neighbourIndex(
  list: readonly { readonly size: ReportWidgetSize }[],
  index: number,
  direction: -1 | 1,
): number {
  const side = list[index]?.size === "side";
  for (
    let cursor = index + direction;
    cursor >= 0 && cursor < list.length;
    cursor += direction
  ) {
    if ((list[cursor]?.size === "side") === side) return cursor;
  }
  return index;
}

/** The two columns of the dashboard: wide and half widgets, then the side. */
export function splitColumns<T extends { readonly size: ReportWidgetSize }>(
  list: readonly T[],
): { main: T[]; side: T[] } {
  return {
    main: list.filter((widget) => widget.size !== "side"),
    side: list.filter((widget) => widget.size === "side"),
  };
}

export type ReportBlock<T> =
  | { readonly kind: "single"; readonly widget: T }
  | { readonly kind: "pair"; readonly widgets: readonly [T, T] };

/** Consecutive half widgets pair up; a lone half widget stays on its own. */
export function mainBlocks<T extends { readonly size: ReportWidgetSize }>(
  main: readonly T[],
): ReportBlock<T>[] {
  const blocks: ReportBlock<T>[] = [];
  for (let index = 0; index < main.length; index += 1) {
    const widget = main[index]!;
    const next = main[index + 1];
    if (widget.size === "half" && next?.size === "half") {
      blocks.push({ kind: "pair", widgets: [widget, next] });
      index += 1;
    } else {
      blocks.push({ kind: "single", widget });
    }
  }
  return blocks;
}

/** A person's two-letter mark. */
export function personInitials(name: string): string {
  // "Alex Rivera (Admin)": a trailing role in brackets is not part of the name.
  const words = name
    .replace(/\s{0,16}\([^)]{0,64}\)\s{0,16}$/, "")
    .trim()
    .split(/\s+/)
    .filter(Boolean);
  const pick =
    words.length >= 2
      ? [words[words.length - 2], words[words.length - 1]]
      : words;
  const letters = pick.map((word) => Array.from(word ?? "")[0] ?? "");
  return letters.join("").toUpperCase();
}
