import {
  myWorkWindow,
  MY_WORK_WINDOWS,
  type MyWorkWindow,
} from "@notrelix/features-workspace/core";
import type {
  MyWorkExtendedDto,
  MyWorkItemExtDto,
  WorkBucketDto,
  WorkPriorityDto,
} from "@notrelix/work-management-state";
import { dueLabel, type DueLabel } from "./due";

/** One row of Home and My work. */
export interface WorkRow {
  readonly id: string;
  readonly boardId: string;
  readonly key: string | null;
  readonly title: string;
  readonly bucket: WorkBucketDto;
  readonly statusLabel: string;
  readonly priority: WorkPriorityDto | null;
  readonly dueAt: string | null;
  readonly due: DueLabel;
  readonly window: MyWorkWindow;
  readonly boardName: string | null;
  readonly version: number;
  /** The member is asked to approve it. */
  readonly needsApproval: boolean;
}

export type MyWorkFilterId = "all" | "doing" | "review" | "urgent";
export const MY_WORK_FILTER_IDS: readonly MyWorkFilterId[] = [
  "all",
  "doing",
  "review",
  "urgent",
];

export interface WorkSection {
  readonly window: MyWorkWindow;
  readonly rows: readonly WorkRow[];
}

export function toWorkRow(
  item: MyWorkItemExtDto,
  boardNames: ReadonlyMap<string, string>,
  now: number,
): WorkRow {
  return {
    id: item.id,
    boardId: item.boardId,
    key: item.key,
    title: item.name,
    bucket: item.status?.bucket ?? "todo",
    statusLabel: item.status?.label ?? "",
    priority: item.priority,
    dueAt: item.dueAt,
    due: dueLabel(item.dueAt, now),
    window: myWorkWindow(item.dueAt, now),
    boardName: boardNames.get(item.boardId) ?? null,
    version: item.version,
    needsApproval: item.relations.includes("approver"),
  };
}

/** The open rows of the feed, nearest due first (the producer's order), without done ones. */
export function toWorkRows(
  data: MyWorkExtendedDto | undefined,
  boardNames: ReadonlyMap<string, string>,
  now: number,
): WorkRow[] {
  const seen = new Set<string>();
  const rows: WorkRow[] = [];
  for (const item of data?.items ?? []) {
    if (seen.has(item.id) || item.status?.bucket === "done") continue;
    seen.add(item.id);
    rows.push(toWorkRow(item, boardNames, now));
  }
  return rows;
}

export function matchesFilter(row: WorkRow, filter: MyWorkFilterId): boolean {
  switch (filter) {
    case "all":
      return true;
    case "doing":
      return row.bucket === "doing";
    case "review":
      return row.bucket === "review" || row.needsApproval;
    case "urgent":
      return row.priority === "urgent";
  }
}

export function filterCounts(
  rows: readonly WorkRow[],
): Record<MyWorkFilterId, number> {
  return {
    all: rows.length,
    doing: rows.filter((r) => matchesFilter(r, "doing")).length,
    review: rows.filter((r) => matchesFilter(r, "review")).length,
    urgent: rows.filter((r) => matchesFilter(r, "urgent")).length,
  };
}

/** Rows of the filter grouped into the due windows, empty windows dropped. */
export function toSections(
  rows: readonly WorkRow[],
  filter: MyWorkFilterId,
): WorkSection[] {
  const kept = rows.filter((row) => matchesFilter(row, filter));
  return MY_WORK_WINDOWS.flatMap((window) => {
    const inWindow = kept.filter((row) => row.window === window);
    return inWindow.length > 0 ? [{ window, rows: inWindow }] : [];
  });
}
