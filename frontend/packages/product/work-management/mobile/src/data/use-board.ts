import { useCallback, useMemo, useState } from "react";
import type { Card } from "@notrelix/work-management-core";
import {
  useBoardAccess,
  useBoardKanban,
  type KanbanLaneFilter,
  type KanbanWriteFailure,
} from "@notrelix/work-management-state";
import { useWorkHost } from "../host/work-host";
import {
  dayKeyOf,
  monthWindow,
  toLaneViews,
  type BoardCapability,
  type BoardLaneView,
} from "../model/board-model";
import { itemScreenState, type ItemScreenState } from "../model/item-model";

const NO_FILTER: KanbanLaneFilter = {
  statusOptionIds: [],
  priorities: [],
  assigneeIds: [],
  labelIds: [],
  overdue: false,
};

export interface BoardCalendarMonth {
  readonly year: number;
  /** 0-based. */
  readonly month: number;
}

/** What the caller may do on the board, from the access read; unknown access is read-only. */
export function capabilityOf(
  level: "viewer" | "commenter" | "editor" | "manager" | undefined,
): BoardCapability {
  switch (level) {
    case "manager":
      return "manage";
    case "editor":
      return "edit";
    case "commenter":
      return "comment";
    default:
      return "view";
  }
}

export interface BoardData {
  readonly state: ItemScreenState;
  readonly boardTitle: string;
  readonly members: readonly { userId: string; name: string; role: string }[];
  readonly statuses: readonly BoardLaneView[];
  readonly lanes: readonly BoardLaneView[];
  readonly capability: BoardCapability;
  readonly total: number;
  readonly refetch: () => Promise<void>;
  readonly search: { query: string; setQuery: (query: string) => void };
  readonly loadMoreLane: (optionId: string | null) => Promise<unknown>;
  readonly lanePages: {
    readonly loading: ReadonlySet<string>;
    readonly failed: ReadonlySet<string>;
  };
  readonly updateStatus: (
    cardId: string,
    statusOptionId: string,
    onSuccess?: () => void,
  ) => void;
  readonly error: unknown;
  readonly updatedAt: number;
  /** A card of the read, for writes that need the raw card (due, assignees). */
  readonly cardOf: (cardId: string) => Card | undefined;
}

/**
 * The board of the screen: Status lanes (list and Kanban read the same lanes),
 * or the items due in one month for the calendar, with the writes a lane needs.
 */
export function useBoardData(
  boardId: string,
  options: {
    readonly calendar: BoardCalendarMonth | null;
    readonly onWriteError: (failure: KanbanWriteFailure) => void;
  },
): BoardData {
  const { workspaceId, now } = useWorkHost();
  const access = useBoardAccess(boardId, workspaceId);
  const isOverdue = useCallback(
    (card: Card) => {
      const due = card.dueAt ?? card.dueDate;
      return (
        Boolean(due) &&
        card.statusCategory !== "done" &&
        dayKeyOf(new Date(due!)) < dayKeyOf(new Date(now()))
      );
    },
    [now],
  );
  const dateWindow = useMemo(
    () =>
      options.calendar
        ? {
            basis: "due",
            ...monthWindow(options.calendar.year, options.calendar.month),
          }
        : undefined,
    [options.calendar?.year, options.calendar?.month],
  );
  const kanban = useBoardKanban(boardId, workspaceId, {
    filter: NO_FILTER,
    isOverdue,
    dateWindow,
    onWriteError: options.onWriteError,
  });
  const [updatedAt, setUpdatedAt] = useState(() => now());

  const lanes = useMemo(
    () => toLaneViews(kanban.lanes, now()),
    [kanban.lanes, now],
  );
  const statuses = useMemo(
    () => toLaneViews(kanban.allLanes, now()),
    [kanban.allLanes, now],
  );
  const cards = useMemo(() => {
    const byId = new Map<string, Card>();
    for (const lane of kanban.allLanes)
      for (const card of lane.cards) byId.set(card.id, card);
    return byId;
  }, [kanban.allLanes]);

  const { mutate: updateStatus } = kanban.updateStatus;

  return {
    state: itemScreenState({
      hasData: Boolean(kanban.board),
      isLoading: kanban.isLoading,
      error: kanban.error,
    }),
    boardTitle: kanban.board?.title ?? "",
    members: (kanban.board?.members ?? []).map((m) => ({
      userId: m.userId,
      name: m.name,
      role: m.role,
    })),
    statuses,
    lanes,
    capability: capabilityOf(access.access?.myLevel),
    total: kanban.boardTotals.total,
    refetch: async () => {
      await kanban.refetch();
      setUpdatedAt(now());
    },
    search: {
      query: kanban.search.query,
      setQuery: kanban.search.setQuery,
    },
    loadMoreLane: kanban.loadMoreLane,
    lanePages: kanban.lanePages,
    updateStatus: (cardId, statusOptionId, onSuccess) =>
      updateStatus({ cardId, statusOptionId }, { onSuccess }),
    error: kanban.error,
    updatedAt,
    cardOf: (cardId) => cards.get(cardId),
  };
}
