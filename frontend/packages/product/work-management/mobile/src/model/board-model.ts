import type {
  Card,
  KanbanStatusLane,
  WorkStatusCategory,
} from "@notrelix/work-management-core";
import type {
  WorkBucketDto,
  WorkPriorityDto,
} from "@notrelix/work-management-state";
import { copy } from "../copy";
import { dueLabel, type DueLabel } from "./due";

/** What the caller may do on the board. */
export type BoardCapability = "manage" | "edit" | "comment" | "view";

export type BoardViewMode = "list" | "kanban" | "calendar";
export const BOARD_VIEW_MODES: readonly BoardViewMode[] = [
  "list",
  "kanban",
  "calendar",
];

export type BoardFilterId = "mine" | "overdue" | "urgent" | "week";
export const BOARD_FILTER_IDS: readonly BoardFilterId[] = [
  "mine",
  "overdue",
  "urgent",
  "week",
];

export type BoardSortId = "lane" | "due" | "priority";
export const BOARD_SORT_IDS: readonly BoardSortId[] = [
  "lane",
  "due",
  "priority",
];

export interface BoardPerson {
  readonly userId: string;
  readonly name: string;
}

/** One card of the board as the phone draws it (list row, Kanban card, calendar row). */
export interface BoardCardView {
  readonly id: string;
  readonly boardId: string;
  readonly key: string | null;
  readonly title: string;
  readonly version: number;
  readonly bucket: WorkBucketDto;
  readonly laneOptionId: string | null;
  readonly priority: WorkPriorityDto | null;
  readonly dueAt: string | null;
  /** `YYYY-MM-DD` of the local due day, for the calendar and the week filter. */
  readonly dueDay: string | null;
  readonly due: DueLabel;
  readonly overdue: boolean;
  readonly done: boolean;
  readonly checklist: { readonly done: number; readonly total: number } | null;
  readonly comments: number;
  readonly assignees: readonly BoardPerson[];
}

export interface BoardLaneView {
  /** The option id, or `none` for the lane without a status. */
  readonly key: string;
  readonly optionId: string | null;
  readonly name: string;
  readonly bucket: WorkBucketDto;
  /** Cards of the lane on the board (the server's count when only a page is read). */
  readonly total: number;
  readonly cards: readonly BoardCardView[];
  /** The lane has cards that are not read yet ("Hiện thêm"). */
  readonly hasMore: boolean;
}

const BUCKET_OF: Readonly<Record<WorkStatusCategory, WorkBucketDto>> = {
  todo: "todo",
  in_progress: "doing",
  review: "review",
  done: "done",
};

const two = (n: number) => String(n).padStart(2, "0");

/** `YYYY-MM-DD` of a local day. */
export function dayKeyOf(date: Date): string {
  return `${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}`;
}

function startOfDay(time: number): number {
  const date = new Date(time);
  date.setHours(0, 0, 0, 0);
  return date.getTime();
}

export function toCardView(
  card: Card,
  bucket: WorkBucketDto,
  now: number,
): BoardCardView {
  const dueAt = card.dueAt ?? card.dueDate ?? null;
  const dueTime = dueAt ? Date.parse(dueAt) : Number.NaN;
  const done = bucket === "done";
  return {
    id: card.id,
    boardId: card.boardId,
    key: card.itemKey ?? null,
    title: card.title,
    version: card.version ?? 0,
    bucket,
    laneOptionId: card.statusOptionId ?? null,
    priority: card.priority ?? null,
    dueAt,
    dueDay: Number.isNaN(dueTime) ? null : dayKeyOf(new Date(dueTime)),
    due: dueLabel(dueAt, now),
    overdue:
      !done && !Number.isNaN(dueTime) && startOfDay(dueTime) < startOfDay(now),
    done,
    checklist:
      card.checklistProgress && card.checklistProgress.total > 0
        ? card.checklistProgress
        : null,
    comments: card._count.comments,
    assignees: card.members.map((m) => ({ userId: m.userId, name: m.name })),
  };
}

export function toLaneViews(
  lanes: readonly KanbanStatusLane[],
  now: number,
): BoardLaneView[] {
  return lanes.map((lane) => {
    const bucket = BUCKET_OF[lane.category ?? "todo"];
    return {
      key: lane.optionId ?? "none",
      optionId: lane.optionId,
      name: lane.name || copy.board.noStatus,
      bucket,
      total: lane.filteredTotal ?? lane.cards.length,
      cards: lane.cards.map((card) => toCardView(card, bucket, now)),
      hasMore: lane.hasMore === true,
    };
  });
}

/** Monday 00:00 .. Sunday end of the week of `now`, as day keys. */
export function weekDays(now: number): { from: string; to: string } {
  const day = new Date(startOfDay(now));
  const back = (day.getDay() + 6) % 7;
  const from = new Date(
    day.getFullYear(),
    day.getMonth(),
    day.getDate() - back,
  );
  const to = new Date(from.getFullYear(), from.getMonth(), from.getDate() + 6);
  return { from: dayKeyOf(from), to: dayKeyOf(to) };
}

export function matchesFilter(
  card: BoardCardView,
  id: BoardFilterId,
  viewerId: string,
  now: number,
): boolean {
  switch (id) {
    case "mine":
      return card.assignees.some((p) => p.userId === viewerId);
    case "overdue":
      return card.overdue;
    case "urgent":
      return card.priority === "urgent" && !card.done;
    case "week": {
      if (!card.dueDay || card.done) return false;
      const { from, to } = weekDays(now);
      return card.dueDay >= from && card.dueDay <= to;
    }
  }
}

/** Cards of every lane that pass all the chosen filters (a filter narrows, never widens). */
export function applyFilters(
  lanes: readonly BoardLaneView[],
  filters: readonly BoardFilterId[],
  viewerId: string,
  now: number,
): BoardLaneView[] {
  if (filters.length === 0) return [...lanes];
  return lanes.map((lane) => {
    const cards = lane.cards.filter((card) =>
      filters.every((id) => matchesFilter(card, id, viewerId, now)),
    );
    return { ...lane, cards, total: cards.length };
  });
}

/** Chip counts over the cards that are read (what a filter can act on). */
export function filterCounts(
  lanes: readonly BoardLaneView[],
  viewerId: string,
  now: number,
): Record<BoardFilterId, number> {
  const counts: Record<BoardFilterId, number> = {
    mine: 0,
    overdue: 0,
    urgent: 0,
    week: 0,
  };
  for (const lane of lanes)
    for (const card of lane.cards)
      for (const id of BOARD_FILTER_IDS)
        if (matchesFilter(card, id, viewerId, now)) counts[id] += 1;
  return counts;
}

const PRIORITY_RANK: Record<WorkPriorityDto, number> = {
  urgent: 0,
  high: 1,
  medium: 2,
  low: 3,
};

export function sortCards(
  cards: readonly BoardCardView[],
  sort: BoardSortId,
): BoardCardView[] {
  if (sort === "lane") return [...cards];
  const key = (card: BoardCardView) =>
    sort === "due"
      ? card.dueAt
        ? Date.parse(card.dueAt)
        : Number.POSITIVE_INFINITY
      : card.priority
        ? PRIORITY_RANK[card.priority]
        : 9;
  return [...cards].sort((a, b) => key(a) - key(b));
}

export function nextSort(sort: BoardSortId): BoardSortId {
  return BOARD_SORT_IDS[
    (BOARD_SORT_IDS.indexOf(sort) + 1) % BOARD_SORT_IDS.length
  ]!;
}

/** The lane a "Xong" lands in: the board's first Done option. */
export function doneLane(
  lanes: readonly BoardLaneView[],
): BoardLaneView | undefined {
  return lanes.find((lane) => lane.bucket === "done" && lane.optionId);
}

// ─── Calendar ───────────────────────────────────────────────────────────

/** The month a calendar read covers, as day keys (the server keeps the items due in [from, to]). */
export function monthWindow(
  year: number,
  month: number,
): { from: string; to: string } {
  return {
    from: dayKeyOf(new Date(year, month, 1)),
    to: dayKeyOf(new Date(year, month + 1, 0)),
  };
}

export interface CalendarDayMarks {
  readonly count: number;
  readonly overdue: boolean;
}

/** Cards by due day, in lane order. */
export function groupByDueDay(
  lanes: readonly BoardLaneView[],
): ReadonlyMap<string, readonly BoardCardView[]> {
  const days = new Map<string, BoardCardView[]>();
  for (const lane of lanes)
    for (const card of lane.cards) {
      if (!card.dueDay) continue;
      const list = days.get(card.dueDay) ?? [];
      list.push(card);
      days.set(card.dueDay, list);
    }
  return days;
}

export function dayMarks(
  cards: readonly BoardCardView[] | undefined,
): CalendarDayMarks {
  return {
    count: cards?.length ?? 0,
    overdue: cards?.some((card) => card.overdue) ?? false,
  };
}

/** "Thứ Hai, 12/10". */
export function dayHeading(day: Date): string {
  return `${copy.weekdays[day.getDay()]}, ${two(day.getDate())}/${two(day.getMonth() + 1)}`;
}
