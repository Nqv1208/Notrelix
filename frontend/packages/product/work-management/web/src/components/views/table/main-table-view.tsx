import { useItemRemoval } from "../../item-lifecycle/use-item-removal";
import {
  tableCollapsedGroupsKey,
  useCollapsedSet,
} from "../kanban/use-kanban-collapsed-lanes";
import {
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { toast } from "sonner";
import { cn, useIsMobile } from "@notrelix/ui-web";
import {
  useArchiveCard,
  useBulkUpdateItems,
  bulkFailedItemId,
  useAddFieldOption,
  useBoardTable,
  useMoveFieldOption,
  useUpdateFieldValue,
  useMoveItemToBoard,
  usePeopleDirectory,
  useRemoveFieldOption,
  useUpdateCard,
  useWorkspaceBoards,
  useBoardView,
  assigneeRefusalOf,
  changedByNameOf,
  isVersionConflict,
  type KanbanWriteFailure,
  type BulkItemChange,
} from "@notrelix/work-management-state";
import {
  dueOnDay,
  generatePosition,
  isOptimisticOptionId,
  orderByKey,
  groupableFields,
  NONE_VALUE,
  BULK_ITEM_LIMIT,
  personInitials,
  projectTableLanes,
  serializeCompoundFilter,
  sortCardsByLevels,
  zonedInstant,
  type Card,
  type FieldContext,
  type KanbanStatusLane,
  type UpdateFieldValueInput,
} from "@notrelix/work-management-core";
import type { ItemSheetGroup } from "../../card-detail/task-detail-types";
import { findItemFields } from "../../card-detail/item-field-editors";
import { useBoardCapabilities } from "../../shared/board-capabilities";
import {
  emptyKanbanFilter,
  isKanbanCardOverdue,
} from "../kanban/kanban-filter";
import { useBoardViewState } from "../../filters/use-board-view-state";
import { headerSortOf } from "./header-sort";
import { fillFiltersCopy } from "../../filters/filters.copy";
import { ViewStateBar } from "../../filters/view-state-bar";
import { KanbanSelectedItem } from "../kanban/kanban-view";
import { buildCardLink } from "../kanban/kanban-view-helpers";
import { useKanbanLaneCopy } from "../kanban/use-kanban-lane-copy";
import { CardCreatePopup } from "../../card-popup/create/card-create-popup";
import { MainTableError } from "./main-table-error";
import { useLimitMessage } from "../../shared/use-limit-message";
import { BoardHeaderDataContext } from "../../board-layout/board-header-data-context";
import { fillTableCopy, pluralTableCopy } from "./main-table.copy";
import { MainTableSkeleton } from "./main-table-skeleton";
import { MainTableSurface } from "./main-table-surface";
import { useNoGroupNotice } from "../../card-popup/create/use-no-group-notice";
import { TableSubItems } from "./table-sub-items";
import { useViewportTableLayout } from "./table-layout";
import { TableSplitDivider, useSplitPaneWidth } from "./table-split-divider";
import type { SystemCellColumn, TableEditors } from "./table-cell-editors";
import type { TableFieldEditing } from "./table-field-cell";
import {
  buildTableGroup,
  tableStatusOptions,
  type TableGroupModel,
  type TableStatusOption,
} from "./table-model";
import { useAddGroup } from "../../status-option/use-add-group";
import { SavedFiltersControl } from "../../saved-filters/saved-filters-control";
import { useStatusOptionFormCopy } from "../../status-option/use-status-option-form-copy";
import type { TableGroupMenuModel } from "./table-group-menu";
import { useMainTableCopy } from "./use-main-table-copy";
import { useFieldCellWrites } from "./use-field-cell-writes";
import { useSystemCellConflicts } from "./use-system-cell-conflicts";
import { itemDueState } from "../../shared/item-display";
import { useArchiveUndoWindow } from "./use-archive-undo-window";

type ParamChange = (
  value: string | undefined,
  options?: { replace?: boolean },
) => void;

export { ARCHIVE_UNDO_MS } from "./use-archive-undo-window";

export interface MainTableViewProps {
  boardId: string;
  workspaceId: string;
  /** Card id from the `item` search parameter; unknown ids show nothing. */
  selectedItemId?: string;
  /** The signed-in member (from the host's session): offers "Giao cho tôi". */
  currentUserId?: string | null;
  onSelectedItemChange?: (
    id: string | undefined,
    options?: { replace?: boolean },
  ) => void;
  /** Opens an item of any board (the toast after a move, the item that blocks a move); absent: only this board's items open, through `onSelectedItemChange`. */
  onOpenItem?: (boardId: string, itemId: string) => void;
  /** The route `filter` parameter (`serializeKanbanFilter` form). */
  filter?: string;
  /** Writes the route `filter` parameter; without it the view keeps the filter. */
  onFilterChange?: ParamChange;
  /** The route `groupBy` parameter: a field id (Status by default). */
  groupBy?: string;
  onGroupByChange?: (fieldId: string) => void;
}

/** The board group a new item of a group goes into. */
/**
 * The people the table's person editor offers: the board's members, then the grant holders the people
 * directory names on this board, each once (UC-WM-C13).
 */
function mergeBoardPeople(
  members: readonly { userId: string; name: string; initials: string }[],
  directory: readonly { userId: string; name: string; onBoard: boolean }[],
): { userId: string; name: string; initials: string }[] {
  const listed = new Set(members.map((member) => member.userId));
  const granted = directory
    .filter((person) => person.onBoard && !listed.has(person.userId))
    .map((person) => ({
      userId: person.userId,
      name: person.name,
      initials: personInitials(person.name),
    }));
  return [...members, ...granted];
}

function listForNewItem(
  cards: readonly Card[],
  groups: readonly { id: string; position: number }[],
): string | undefined {
  const last = cards.at(-1)?.listId;
  if (last) return last;
  return [...groups].sort((a, b) => a.position - b.position)[0]?.id;
}

/** The server refused the write for the due day coming before the start day. */
function isRefusedRange(error: unknown, hasStart: boolean): boolean {
  const e = error as {
    status?: unknown;
    kind?: unknown;
    ruleCode?: unknown;
  } | null;
  return (
    e?.ruleCode === "WorkManagement_Item_DueDateMustBeAfterStartDate" ||
    (hasStart && (e?.status === 400 || e?.kind === "validation"))
  );
}

/** The server refused the write as invalid (a 400): the person fixes the value, a toast cannot help. */
function isRefusedValue(error: unknown): boolean {
  const e = error as { status?: unknown; kind?: unknown } | null;
  return e?.status === 400 || e?.kind === "validation";
}

/** "YYYY-MM-DD" as the moment `time` ("HH:MM", 17:00 when none) of that day is in the board's time zone. */
function dueInstant(
  day: string,
  time: string | undefined,
  timeZone: string | undefined,
): string {
  if (!time) return dueOnDay(day, timeZone);
  const [hour = 0, minute = 0] = time.split(":").map(Number);
  return zonedInstant(day, hour, minute, timeZone);
}

/**
 * The table of a board: status groups (or groups of the Select field named
 * by `groupBy`) with the route filter, search, sort, hidden columns and row
 * height applied, inline status edit, bulk actions and the item side sheet.
 * What the viewer may do comes from the board access read. Archiving waits
 * for "Hoàn tác" to run out (the board has no restore write), then sends the
 * archive.
 */
/** The key of a status or field write in flight for one item (the in-cell write bookkeeping). */
const inCellKey = (kind: string, cardId: string) => `${kind}\u0000${cardId}`;

export function MainTableView({
  boardId,
  workspaceId,
  selectedItemId,
  currentUserId,
  onSelectedItemChange,
  onOpenItem,
  filter: filterParam,
  onFilterChange,
  groupBy: groupByParam,
  onGroupByChange,
}: MainTableViewProps) {
  // Read once so every row judges "overdue" and "updated" against one instant.
  const [now] = useState(() => new Date());
  const copy = useMainTableCopy();
  const laneCopy = useKanbanLaneCopy();

  const [localFilter, setLocalFilter] = useState<string | undefined>();
  const [localGroupBy, setLocalGroupBy] = useState<string | undefined>();
  const filterValue = onFilterChange ? filterParam : localFilter;
  const groupByValue = onGroupByChange ? groupByParam : localGroupBy;
  const setFilterValue: ParamChange = useCallback(
    (value, options) => {
      if (onFilterChange) onFilterChange(value, options);
      else setLocalFilter(value);
    },
    [onFilterChange],
  );
  const isOverdue = useCallback(
    (card: Card) => isKanbanCardOverdue(card, now),
    [now],
  );
  const setGroupByValue = useCallback(
    (fieldId: string) => {
      if (onGroupByChange) onGroupByChange(fieldId);
      else setLocalGroupBy(fieldId);
    },
    [onGroupByChange],
  );
  const noLegacyFilter = useMemo(() => emptyKanbanFilter(), []);
  const {
    copy: filtersCopy,
    view,
    kanbanView,
    timeZone,
    timeZoneIsDefault,
  } = useBoardViewState({
    boardId,
    workspaceId,
    routeFilter: filterValue,
    onRouteFilterChange: setFilterValue,
    routeGroupBy: groupByValue,
    onRouteGroupByChange: setGroupByValue,
  });

  const [showDone, setShowDone] = useState(false);
  const [createOpen, setCreateOpen] = useState(false);
  const [selection, setSelection] = useState<ReadonlySet<string>>(
    () => new Set(),
  );
  // Collapsed groups are the member's own, per workspace and Table view, kept on this device (D38).
  const { viewId: tableViewId } = useBoardView(boardId, workspaceId);
  const [collapsed, setCollapsed] = useCollapsedSet(
    tableCollapsedGroupsKey(workspaceId, tableViewId ?? boardId),
  );

  // The route gives Share only to people who may grant board access.
  const openShare = useContext(BoardHeaderDataContext)?.onOpenShare;
  const titles = useRef(new Map<string, string>());
  // Each failure toast takes its own id: reusing one id swallows the next result toast.
  const toastAttempt = useRef(0);
  // A write over a published board limit (D78.8) names the limit and its max, not the generic failure.
  const limitMessage = useLimitMessage();
  // Status, assignee and priority cell writes in flight, by kind and item: a lost race there opens the cell's
  // in-cell choice instead of a toast (UC-WM-B33).
  const inCellWrites = useRef(new Map<string, number>());
  const onWriteError = useCallback(
    (failure: KanbanWriteFailure) => {
      const title =
        failure.title ?? titles.current.get(failure.cardId ?? "") ?? "";
      if (
        failure.cardId &&
        isVersionConflict(failure.error) &&
        (inCellWrites.current.get(inCellKey(failure.kind, failure.cardId)) ??
          0) > 0
      )
        return;
      // Lost to someone else's change: the board is read again, so the row now shows theirs; name who.
      if (failure.conflict) {
        toast.error(
          fillTableCopy(copy.failed.conflict, {
            actor:
              changedByNameOf(failure.error) ??
              failure.conflict.card.updatedByName ??
              copy.failed.someone,
            title,
          }),
          {
            id: `table-write-${failure.cardId ?? "create"}-${++toastAttempt.current}`,
          },
        );
        return;
      }
      // The server named why this person cannot be given the work: say it, and offer Share to who may grant access.
      const refusal = assigneeRefusalOf(failure.error);
      if (refusal) {
        toast.error(
          fillTableCopy(
            refusal === "viewer"
              ? copy.failed.assigneeViewer
              : copy.failed.assigneeNotShared,
            { title },
          ),
          {
            id: `table-write-${failure.cardId ?? "create"}-${++toastAttempt.current}`,
            action:
              refusal === "board-not-shared" && openShare
                ? { label: copy.failed.shareBoard, onClick: openShare }
                : undefined,
          },
        );
        return;
      }
      const limited = limitMessage(failure.error);
      if (limited) {
        toast.error(limited, {
          id: `table-write-${failure.cardId ?? "create"}-${++toastAttempt.current}`,
        });
        return;
      }
      const message =
        failure.kind === "create"
          ? copy.failed.create
          : failure.kind === "status" || failure.kind === "move"
            ? copy.failed.status
            : copy.failed.save;
      toast.error(fillTableCopy(message, { title }), {
        id: `table-write-${failure.cardId ?? "create"}-${++toastAttempt.current}`,
      });
    },
    [copy, limitMessage, openShare],
  );

  // The people who can see the board: the board's members, plus the grant holders the directory names
  // (a Guest reads the directory, not the workspace members, UC-WM-C13).
  const { directory } = usePeopleDirectory(boardId, workspaceId);
  const table = useBoardTable(boardId, workspaceId, {
    groupBy: view.applied.group?.fieldId,
    filter: noLegacyFilter,
    view: kanbanView,
    isOverdue,
    onWriteError,
  });
  const { capabilities } = useBoardCapabilities(boardId, workspaceId);
  // A title or due-date write that failed: the row is already back; say if someone else got there first.
  const reportCardWriteFailure = (error: unknown, cardId: string) => {
    const title = titles.current.get(cardId) ?? "";
    toast.error(
      isVersionConflict(error)
        ? fillTableCopy(copy.failed.conflict, {
            actor:
              changedByNameOf(error) ??
              table.lastEditorOf(cardId) ??
              copy.failed.someone,
            title,
          })
        : fillTableCopy(copy.failed.save, { title }),
      { id: `table-write-${cardId}-${++toastAttempt.current}` },
    );
  };
  const addOption = useAddFieldOption(boardId, workspaceId);
  const noGroupNotice = useNoGroupNotice(boardId, workspaceId);
  const { addGroup, isPending: addingGroup } = useAddGroup(
    boardId,
    workspaceId,
  );
  const optionFormCopy = useStatusOptionFormCopy();
  // The group a move or delete is about, named in the failure message.
  const optionWriteName = useRef("");
  const moveOption = useMoveFieldOption(boardId, workspaceId, {
    onError: () =>
      toast.error(
        fillTableCopy(copy.failed.moveGroup, { name: optionWriteName.current }),
        { id: `table-option-write-${++toastAttempt.current}` },
      ),
  });
  const removeOption = useRemoveFieldOption(boardId, workspaceId, {
    onError: () =>
      toast.error(
        fillTableCopy(copy.failed.deleteGroup, {
          name: optionWriteName.current,
        }),
        { id: "table-option-write" },
      ),
  });
  const updateCard = useUpdateCard(boardId, workspaceId);
  // Custom field cells keep their own saving, error and conflict state, so no toast here.
  const cellFieldValue = useUpdateFieldValue(boardId, workspaceId);
  const archiveCard = useArchiveCard(boardId, workspaceId, {
    onError: (_error, { cardId }) =>
      toast.error(
        fillTableCopy(copy.failed.archive, {
          title: titles.current.get(cardId) ?? "",
        }),
        { id: `table-write-${cardId}` },
      ),
  });
  const openItem = (targetBoardId: string, itemId: string) => {
    if (onOpenItem) onOpenItem(targetBoardId, itemId);
    else if (targetBoardId === boardId) onSelectedItemChange?.(itemId);
  };
  const removal = useItemRemoval({
    workspaceId,
    boardId,
    titleOf: (itemId) =>
      allCards.find((candidate) => candidate.id === itemId)?.title ??
      titles.current.get(itemId) ??
      "",
    onGone: (itemId) => {
      if (selectedItemId === itemId)
        onSelectedItemChange?.(undefined, { replace: true });
    },
    onOpenItem: openItem,
  });
  const bulkUpdate = useBulkUpdateItems(boardId, workspaceId);
  const [bulkFailure, setBulkFailure] = useState<{
    picked: string;
    change: BulkItemChange;
    detail: string;
    /** Over the published bulk limit: the same change is refused again, so no Retry. */
    limited?: boolean;
  } | null>(null);
  const bulkMutate = bulkUpdate.mutate;
  const moveItem = useMoveItemToBoard(boardId, workspaceId, {
    onError: (_error, { cardId }) =>
      toast.error(
        fillTableCopy(copy.failed.move, {
          title: titles.current.get(cardId) ?? "",
        }),
        { id: `table-write-${cardId}-${++toastAttempt.current}` },
      ),
  });
  const workspaceBoards = useWorkspaceBoards(workspaceId);
  const isNarrow = useIsMobile();
  const layout = useViewportTableLayout();
  const boardCovered = Boolean(selectedItemId) && isNarrow;
  // On the tablet the open item is a pane beside the table (`Final-T-Table` chia-doi), not a dialog over it.
  const split = layout === "tablet" && Boolean(selectedItemId);
  // The pane's width is the person's, kept in this browser (the grip on the divider sets it).
  const splitPane = useSplitPaneWidth();

  const { board } = table;

  // Archive waits for the undo window (`useArchiveUndoWindow`): the rows
  // leave the table at once and the write goes out when the window ends.
  const archiveMutate = archiveCard.mutate;
  const {
    pendingIds: pendingArchive,
    start: startArchive,
    undo: undoArchive,
    flush: flushArchive,
  } = useArchiveUndoWindow((ids, done) => {
    if (ids.length > 1) {
      // Several rows go in one request; they stay hidden until it answers.
      bulkMutate(
        { itemIds: ids, change: { type: "archive" } },
        {
          onError: (error) =>
            toast.error(limitMessage(error) ?? copy.failed.bulk, {
              id: `table-bulk-${++toastAttempt.current}`,
            }),
          onSettled: done,
        },
      );
      return;
    }
    for (const id of ids) archiveMutate({ cardId: id });
    done();
  });

  const statusField = table.statusField;
  const statusOptions = useMemo<TableStatusOption[]>(
    () =>
      statusField
        ? tableStatusOptions(
            orderByKey(statusField.options, (option) => option.position),
          )
        : [],
    [statusField],
  );
  const statusById = useMemo(
    () => new Map(statusOptions.map((option) => [option.id, option])),
    [statusOptions],
  );
  const statusRank = useCallback(
    (card: Card) =>
      statusOptions.findIndex((option) => option.id === card.statusOptionId),
    [statusOptions],
  );

  const isStatusGrouping =
    !table.flatGroupField &&
    (!table.groupByField || table.groupByField.id === table.statusField?.id);
  const groupField = table.groupByField ?? table.statusField;
  // The groups that are options of the grouped field, in the field's order
  // (search, filter and "hide finished" do not change which options exist).
  const optionLanes = useMemo(
    () => table.allLanes.filter((lane) => lane.optionId !== null),
    [table.allLanes],
  );
  const groupMenu = (
    group: TableGroupModel,
  ): TableGroupMenuModel | undefined => {
    if (!capabilities.canEditFields || !groupField || table.flatGroupField)
      return undefined;
    if (group.id === "none" || isOptimisticOptionId(group.id)) return undefined;
    const index = optionLanes.findIndex((lane) => lane.optionId === group.id);
    if (index < 0) return undefined;
    const subject = isStatusGrouping ? "status" : "value";
    const required = group.category === "todo" || group.category === "done";
    const hasSibling = optionLanes.some(
      (lane) => lane.optionId !== group.id && lane.category === group.category,
    );
    const blockedReason =
      subject === "value"
        ? optionLanes.length <= 1
          ? optionFormCopy.removeBlockedValue
          : undefined
        : required && !hasSibling
          ? optionFormCopy.removeBlockedStatus
          : undefined;
    return {
      formCopy: optionFormCopy,
      subject,
      canMoveUp: index > 0,
      canMoveDown: index < optionLanes.length - 1,
      pending: moveOption.isPending || removeOption.isPending,
      blockedReason,
      choices: optionLanes
        .filter((lane) => lane.optionId !== group.id)
        .map((lane) => ({
          id: lane.optionId!,
          name: lane.name,
          color: lane.color,
        })),
      itemCount: group.total,
      onMove: (direction) => {
        optionWriteName.current = group.name;
        moveOption.mutate({
          fieldId: groupField.id,
          optionId: group.id,
          direction,
        });
      },
      onDelete: (replacementOptionId) => {
        optionWriteName.current = group.name;
        removeOption.mutate({
          fieldId: groupField.id,
          optionId: group.id,
          replacementOptionId,
        });
      },
    };
  };
  const hiddenByArchive = useMemo(
    () => new Set(pendingArchive),
    [pendingArchive],
  );
  const lanes = useMemo<KanbanStatusLane[]>(
    () =>
      table.lanes.map((lane) => {
        const cards = lane.cards.filter(
          (card) => !hiddenByArchive.has(card.id),
        );
        const removed = lane.cards.length - cards.length;
        return { ...lane, cards, total: lane.total - removed };
      }),
    [table.lanes, hiddenByArchive],
  );
  // The header marks what orders the rows: the member's first sort level when
  // they have one (none when it is a field without a column), else the shared sort.
  const personalSorts = view.applied.sorts;
  const effectiveSort =
    personalSorts.length > 0
      ? headerSortOf(
          personalSorts[0]!,
          table.filterFields,
          new Set(table.customFields.map((field) => field.id)),
        )
      : table.sort;
  const sharedSortSummary = fillFiltersCopy(
    table.sort.direction === "asc"
      ? filtersCopy.sort.summaryAsc
      : filtersCopy.sort.summaryDesc,
    {
      field:
        table.customFields.find((field) => field.id === table.sort.key)?.name ??
        copy.columns[table.sort.key as keyof typeof copy.columns],
    },
  );
  const sortableFields = useMemo(() => {
    const people = table.board?.members ?? [];
    return new Map<string, FieldContext>(
      table.customFields.map((field) => [
        field.id,
        {
          field,
          memberName: (userId: string) =>
            people.find((member) => member.userId === userId)?.name ?? userId,
        },
      ]),
    );
  }, [table.customFields, table.board?.members]);
  const projection = useMemo(
    () =>
      projectTableLanes({
        lanes,
        sort: table.sort,
        hideDone: !showDone,
        statusRank,
        isOverdue,
        narrowed: table.filterActive,
        customFields: sortableFields,
        ...(view.applied.sorts.length > 0
          ? {
              orderCards: (cards: Card[]) =>
                sortCardsByLevels(
                  cards,
                  view.applied.sorts,
                  table.filterFields,
                  table.memberName,
                ),
            }
          : {}),
      }),
    [
      lanes,
      table.sort,
      showDone,
      statusRank,
      isOverdue,
      table.filterActive,
      sortableFields,
      view.applied.sorts,
      table.filterFields,
      table.memberName,
    ],
  );
  const groups = useMemo(
    () =>
      projection.groups.map((lane) =>
        buildTableGroup(
          lane,
          lane.name ||
            (isStatusGrouping ? copy.group.noStatus : copy.group.noValue),
          {
            now,
            copy,
            timeZone,
            statuses: statusById,
            customFields: table.customFields,
          },
        ),
      ),
    [
      projection.groups,
      isStatusGrouping,
      copy,
      now,
      timeZone,
      statusById,
      table.customFields,
    ],
  );

  const allCards = useMemo(
    () => table.allLanes.flatMap((lane) => lane.cards),
    [table.allLanes],
  );
  const visibleIds = useMemo(
    () => new Set(groups.flatMap((group) => group.rows.map((row) => row.id))),
    [groups],
  );
  const selectedIds = useMemo(
    () => new Set([...selection].filter((id) => visibleIds.has(id))),
    [selection, visibleIds],
  );
  // Items picked and then deleted by someone else: the board reloads without them, they leave the pick and the bar says so.
  const [goneNotice, setGoneNotice] = useState<{
    count: number;
    left: number;
  } | null>(null);
  // What the last bulk change did, for a few seconds.
  const [doneNotice, setDoneNotice] = useState<{
    text: string;
    onUndo?: () => void;
  } | null>(null);
  useEffect(() => {
    if (!doneNotice) return;
    const timer = setTimeout(() => setDoneNotice(null), 6000);
    return () => clearTimeout(timer);
  }, [doneNotice]);
  const boardLoaded = !table.isLoading && groups.every((g) => !g.hasMore);
  useEffect(() => {
    if (!boardLoaded) return;
    const present = new Set(allCards.map((card) => card.id));
    const gone = [...selection].filter((id) => !present.has(id));
    if (gone.length === 0) return;
    setSelection(
      (current) => new Set([...current].filter((id) => present.has(id))),
    );
    setGoneNotice({ count: gone.length, left: selection.size - gone.length });
  }, [allCards, boardLoaded, selection]);
  useEffect(() => {
    if (selection.size === 0) setGoneNotice(null);
  }, [selection]);
  // "Chọn cả nhóm": the rows of one group up to the limit; a group read in pages is read on until it holds enough.
  const [groupPick, setGroupPick] = useState<{
    groupId: string;
    reading: boolean;
  } | null>(null);
  const loadMoreLane = table.loadMoreLane;
  const laneLoading = table.lanePages.loading;
  const laneFailed = table.lanePages.failed;
  useEffect(() => {
    if (!groupPick?.reading) return;
    const group = groups.find(
      (candidate) => candidate.id === groupPick.groupId,
    );
    if (!group) {
      setGroupPick(null);
      return;
    }
    const want = Math.min(
      group.filteredTotal ?? group.rows.length,
      BULK_ITEM_LIMIT,
    );
    if (
      group.rows.length < want &&
      group.hasMore &&
      !laneFailed.has(group.id)
    ) {
      if (!laneLoading.has(group.id))
        void loadMoreLane(group.id === "none" ? null : group.id);
      return;
    }
    setSelection(
      new Set(group.rows.slice(0, BULK_ITEM_LIMIT).map((row) => row.id)),
    );
    setGroupPick({ groupId: group.id, reading: false });
  }, [groupPick, groups, laneFailed, laneLoading, loadMoreLane]);
  useEffect(() => {
    if (selection.size === 0) setGroupPick(null);
  }, [selection]);
  const pickedGroup = groupPick
    ? groups.find((group) => group.id === groupPick.groupId)
    : undefined;
  const pickedInGroup = pickedGroup
    ? pickedGroup.rows.filter((row) => selectedIds.has(row.id)).length
    : 0;
  const pickedGroupTotal = pickedGroup
    ? (pickedGroup.filteredTotal ?? pickedGroup.rows.length)
    : 0;
  const noteTitle = (cardId: string) => {
    const card = allCards.find((candidate) => candidate.id === cardId);
    if (card) titles.current.set(cardId, card.title);
  };

  const orderedGroupIds = useMemo(
    () =>
      [...table.groups]
        .sort((a, b) => a.position - b.position)
        .map((group) => ({ id: group.id, title: group.title })),
    [table.groups],
  );

  // A title or due date write lost to someone else's save keeps the typed value in the cell's choice (UC-WM-B33).
  const cellConflicts = useSystemCellConflicts(table.refetch);
  const sendCellValue = cellFieldValue.mutateAsync;
  const cellWrites = useFieldCellWrites(
    useCallback(
      (cardId: string, fieldDefinitionId: string, value: unknown) =>
        sendCellValue({ cardId, fieldDefinitionId, value }),
      [sendCellValue],
    ),
    table.refetch,
  );

  const tableRef = useRef<HTMLDivElement>(null);
  const restoreFocus = useCallback((cardId: string) => {
    const root = tableRef.current;
    if (!root) return;
    const opener = Array.from(
      root.querySelectorAll<HTMLElement>("[data-row-id]"),
    ).find((element) => element.dataset.rowId === cardId);
    (opener ?? root).focus();
  }, []);

  if (table.isLoading) return <MainTableSkeleton copy={copy} />;
  if (table.error || !board)
    return <MainTableError copy={copy} onRetry={() => void table.refetch()} />;

  // A status, assignee or priority cell write: a lost race opens the cell's choice with the value written (UC-WM-B33).
  const cellWrite = (
    kind: "status" | "field",
    cardId: string,
    column: SystemCellColumn,
    mine: string,
    send: () => Promise<unknown>,
    resend: () => void,
  ) => {
    const key = inCellKey(kind, cardId);
    const count = (delta: number) =>
      inCellWrites.current.set(
        key,
        Math.max(0, (inCellWrites.current.get(key) ?? 0) + delta),
      );
    count(1);
    send()
      .catch((error: unknown) => {
        if (!isVersionConflict(error)) return;
        cellConflicts.open(cardId, column, {
          mine,
          byName: changedByNameOf(error) ?? table.lastEditorOf(cardId) ?? null,
          resend: async () => resend(),
        });
      })
      .finally(() => count(-1));
  };
  const writeStatus = (
    cardId: string,
    statusOptionId: string,
    inCell = false,
  ) => {
    noteTitle(cardId);
    if (!inCell) {
      table.updateStatus.mutate({ cardId, statusOptionId });
      return;
    }
    cellWrite(
      "status",
      cardId,
      "status",
      statusOptions.find((option) => option.id === statusOptionId)?.name ?? "",
      () => table.updateStatus.mutateAsync({ cardId, statusOptionId }),
      () => writeStatus(cardId, statusOptionId, true),
    );
  };

  const selectedList = [...selectedIds];
  const writeToSelected = (write: (cardId: string) => void) => {
    for (const id of selectedList) write(id);
    setSelection(new Set());
  };
  // The change that takes a status or due-date edit back, when every picked item held the same value before it; otherwise none.
  const inverseBulkChange = (
    change: BulkItemChange,
    ids: readonly string[],
  ): BulkItemChange | null => {
    const rows = groups.flatMap((group) => group.rows);
    const picked = ids.map((id) => rows.find((row) => row.id === id));
    if (picked.some((row) => !row)) return null;
    const same = <T,>(
      read: (row: (typeof rows)[number]) => T,
    ): T | undefined => {
      const first = read(picked[0]!);
      return picked.every((row) => read(row!) === first) ? first : undefined;
    };
    if (change.type === "set-status") {
      const prev = same((row) => row.status?.id ?? null);
      return prev ? { type: "set-status", statusOptionId: prev } : null;
    }
    if (change.type === "set-due-date" || change.type === "clear-due-date") {
      const prev = same((row) => row.dueAt);
      if (prev === undefined) return null;
      return prev
        ? { type: "set-due-date", dueDate: prev }
        : { type: "clear-due-date" };
    }
    return null;
  };
  // After the server took a status, due-date or priority change: the count, and "Hoàn tác" where the inverse is one request.
  const announceBulk = (
    change: BulkItemChange,
    ids: readonly string[],
    inverse: BulkItemChange | null,
  ) => {
    const b = copy.bulk;
    const text =
      change.type === "set-status"
        ? pluralTableCopy(
            { one: b.doneStatus_one, other: b.doneStatus_other },
            ids.length,
          )
        : change.type === "set-due-date" || change.type === "clear-due-date"
          ? pluralTableCopy(
              { one: b.doneDue_one, other: b.doneDue_other },
              ids.length,
            )
          : change.type === "set-priority"
            ? pluralTableCopy(
                { one: b.donePriority_one, other: b.donePriority_other },
                ids.length,
              )
            : null;
    if (!text) return;
    setDoneNotice({
      text,
      onUndo: inverse
        ? () => {
            setDoneNotice(null);
            bulkMutate({ itemIds: [...ids], change: inverse });
          }
        : undefined,
    });
  };
  // Status, due date and assignee of the selected rows: one request, all or none.
  const bulkWrite = (change: BulkItemChange) => {
    for (const id of selectedList) noteTitle(id);
    const picked = [...selectedList].sort().join();
    const inverse = inverseBulkChange(change, selectedList);
    setBulkFailure(null);
    // The selection is spent only once the server took the change; a refusal keeps it, names the item and offers a retry.
    bulkMutate(
      { itemIds: selectedList, change },
      {
        onSuccess: () => {
          setSelection(new Set());
          announceBulk(change, selectedList, inverse);
        },
        onError: (error) => {
          const failed = bulkFailedItemId(error);
          const title = failed ? titles.current.get(failed) : undefined;
          const limited = limitMessage(error);
          setBulkFailure({
            picked,
            change,
            limited: limited !== null,
            detail:
              limited ??
              (title
                ? fillTableCopy(copy.failed.bulkItem, { title })
                : copy.failed.bulk),
          });
        },
      },
    );
  };
  // The banner belongs to the pick it refused: another pick drops it.
  const failure =
    bulkFailure && bulkFailure.picked === [...selectedList].sort().join()
      ? bulkFailure
      : null;

  const itemFields = findItemFields(board);
  const members = mergeBoardPeople(
    board.members.map((member) => ({
      userId: member.userId,
      name: member.name,
      initials: member.initials,
    })),
    directory?.people ?? [],
  );
  const writeAssignee = (
    cardId: string,
    userId: string | null,
    inCell = false,
  ) => {
    const person = itemFields.person;
    if (!person) return;
    noteTitle(cardId);
    const payload = {
      cardId,
      fieldDefinitionId: person.id,
      value: userId ? [userId] : [],
    };
    if (!inCell) {
      table.updateFieldValue.mutate(payload);
      return;
    }
    cellWrite(
      "field",
      cardId,
      "assignee",
      members.find((member) => member.userId === userId)?.name ?? "",
      () => table.updateFieldValue.mutateAsync(payload),
      () => writeAssignee(cardId, userId, true),
    );
  };
  const writeDue = async (
    cardId: string,
    day: string | null,
    time?: string,
  ): Promise<boolean> => {
    noteTitle(cardId);
    const dueDate = day ? dueInstant(day, time, timeZone) : null;
    try {
      await updateCard.mutateAsync({ cardId, patch: { dueDate } });
      return true;
    } catch (error) {
      if (isVersionConflict(error)) {
        cellConflicts.open(cardId, "due", {
          mine: dueDate
            ? (itemDueState(dueDate, new Date(), timeZone)?.text ?? "")
            : "",
          byName: changedByNameOf(error) ?? table.lastEditorOf(cardId) ?? null,
          resend: () => writeDue(cardId, day, time),
        });
        return true;
      }
      // A due day before the start is said in the picker, not as a generic toast.
      const hasStart = allCards.some(
        (candidate) => candidate.id === cardId && candidate.startDate,
      );
      if (isRefusedRange(error, hasStart)) return false;
      reportCardWriteFailure(error, cardId);
      return true;
    }
  };
  const writeTitle = async (
    cardId: string,
    title: string,
  ): Promise<boolean> => {
    noteTitle(cardId);
    try {
      await updateCard.mutateAsync({ cardId, patch: { title } });
    } catch (error) {
      // A refused title is told under the editor, with the typed text kept; the row is already back.
      if (isRefusedValue(error)) return false;
      // Someone saved first: the cell keeps the typed title in its choice instead of a toast.
      if (isVersionConflict(error)) {
        cellConflicts.open(cardId, "title", {
          mine: title,
          byName: changedByNameOf(error) ?? table.lastEditorOf(cardId) ?? null,
          resend: () => writeTitle(cardId, title),
        });
        return true;
      }
      reportCardWriteFailure(error, cardId);
    }
    return true;
  };
  const writePriority = (cardId: string, optionId: string, inCell = false) => {
    const priority = itemFields.priority;
    if (!priority) return;
    noteTitle(cardId);
    const payload = {
      cardId,
      fieldDefinitionId: priority.id,
      value: optionId,
    };
    if (!inCell) {
      table.updateFieldValue.mutate(payload);
      return;
    }
    cellWrite(
      "field",
      cardId,
      "priority",
      priority.options.find((option) => option.id === optionId)?.label ?? "",
      () => table.updateFieldValue.mutateAsync(payload),
      () => writePriority(cardId, optionId, true),
    );
  };
  const editors: TableEditors | undefined = itemFields.person
    ? {
        timeZone,
        members,
        priorities: (itemFields.priority?.options ?? []).map((option) => ({
          id: option.id,
          label: option.label,
        })),
        onAssignee: writeAssignee,
        onDue: writeDue,
        onPriority: (cardId, optionId, inCell) =>
          writePriority(cardId, optionId, inCell),
      }
    : undefined;
  const fieldEditing: TableFieldEditing = {
    canEdit: capabilities.canEditFields,
    members,
    writeOf: cellWrites.writeOf,
    refusedFieldIds: cellWrites.refusedFieldIds,
    onWrite: (cardId, fieldDefinitionId, value, stale) => {
      noteTitle(cardId);
      cellWrites.write(cardId, fieldDefinitionId, value, stale);
    },
    onRetry: cellWrites.retry,
    onKeepMine: cellWrites.keepMine,
    onUseTheirs: cellWrites.takeTheirs,
    onReloadSchema: cellWrites.reloadSchema,
    systemConflictOf: cellConflicts.conflictOf,
    onSystemKeepMine: cellConflicts.keepMine,
    onSystemUseTheirs: cellConflicts.takeTheirs,
  };
  const moveTargets = (workspaceBoards.data ?? [])
    .filter(
      (candidate) =>
        candidate.id !== boardId &&
        !candidate.isArchived &&
        candidate.canAddItems !== false,
    )
    .map((candidate) => ({ id: candidate.id, title: candidate.title }));

  const personFieldId = table.filterFields.find(
    (candidate) => candidate.field.fieldType === "person",
  )?.id;
  const assigneeCondition = view.applied.filter.conditions.find(
    (condition) =>
      condition.fieldId === personFieldId &&
      condition.operator === "has_any" &&
      condition.values.length === 1 &&
      condition.values[0] !== NONE_VALUE,
  );
  const singleAssigneeName = assigneeCondition
    ? table.filterChoices.assignees.find(
        (choice) => choice.id === assigneeCondition.values[0],
      )?.name
    : undefined;

  const handleCreate = (groupId: string, title: string) => {
    if (!capabilities.canCreateCard) {
      noGroupNotice.noPermission();
      return;
    }
    const lane = table.lanes.find(
      (candidate) => (candidate.optionId ?? "none") === groupId,
    );
    const listId = lane ? listForNewItem(lane.cards, table.groups) : undefined;
    if (!lane || !listId) {
      noGroupNotice.noGroup();
      return;
    }
    const fieldValue =
      !isStatusGrouping &&
      !table.flatGroupField &&
      table.groupByField &&
      lane.optionId
        ? { fieldDefinitionId: table.groupByField.id, value: lane.optionId }
        : null;
    table.createItemInLane.mutate({
      listId,
      title,
      statusOptionId: isStatusGrouping ? lane.optionId : null,
      fieldValue,
    });
  };

  const handleSheetFieldValue = (payload: UpdateFieldValueInput) => {
    noteTitle(payload.cardId);
    if (
      payload.fieldDefinitionId === table.statusField?.id &&
      typeof payload.value === "string"
    ) {
      return table.updateStatus.mutateAsync({
        cardId: payload.cardId,
        statusOptionId: payload.value,
      });
    }
    return table.updateFieldValue.mutateAsync(payload);
  };

  const handleMoveToGroup = (cardId: string, groupId: string) => {
    const target = table.groups.find((group) => group.id === groupId);
    if (!target) return;
    const last = [...target.cards]
      .filter((card) => card.id !== cardId)
      .sort((a, b) => a.position - b.position)
      .at(-1);
    noteTitle(cardId);
    return table.moveCard.mutateAsync({
      cardId,
      listId: groupId,
      position: generatePosition(last?.position, undefined),
      previousSiblingId: last?.id ?? null,
      nextSiblingId: null,
    });
  };

  const handleCopyLink = (cardId: string) => {
    const link = buildCardLink(window.location, cardId);
    void Promise.resolve()
      .then(() => navigator.clipboard.writeText(link))
      .then(
        () => toast.success(laneCopy.linkCopied),
        () => toast.error(laneCopy.linkCopyFailed),
      );
  };

  const sheetGroups: ItemSheetGroup[] = orderedGroupIds;

  return (
    <div
      ref={tableRef}
      data-main-table=""
      tabIndex={-1}
      className={cn(
        "relative h-full min-h-0 focus:outline-hidden",
        split && "flex",
      )}
    >
      <div
        className={cn("h-full", split && "min-w-0 flex-1")}
        inert={boardCovered || undefined}
        aria-hidden={boardCovered || undefined}
      >
        <MainTableSurface
          layout={layout}
          onNoGroup={noGroupNotice.noGroup}
          noBoardGroup={table.groups.length === 0}
          renderSubItems={(rowId) => (
            <TableSubItems
              itemId={rowId}
              workspaceId={workspaceId}
              boardId={boardId}
              copy={copy}
              onOpen={(id) => onSelectedItemChange?.(id)}
            />
          )}
          boardTitle={board.title}
          toolbar={{
            copy,
            searchQuery: table.search.query,
            onSearchChange: table.search.setQuery,
            hideDone: !showDone,
            onShowDone: () => setShowDone(true),
            sort: effectiveSort,
            viewBar: (
              <ViewStateBar
                canSave={capabilities.canEditFields}
                copy={filtersCopy}
                view={view}
                fields={table.filterFields}
                memberName={table.memberName}
                people={table.filterChoices.assignees}
                counts={{
                  shown: table.visibleCount,
                  total: table.totalCount,
                }}
                now={now}
                timeZone={timeZone}
                timeZoneIsDefault={timeZoneIsDefault}
                sort
                sortFallback={sharedSortSummary}
                groupFields={groupableFields(table.filterFields)}
                groupFallback={
                  table.groupByField
                    ? { fieldId: table.groupByField.id }
                    : undefined
                }
                savedFilters={(save) => (
                  <SavedFiltersControl
                    workspaceId={workspaceId}
                    boardId={boardId}
                    filter={serializeCompoundFilter(view.applied.filter)}
                    groupBy={view.state.group?.fieldId ?? null}
                    canEdit={capabilities.canEditFields}
                    onApply={view.applyCriteria}
                    compact
                    {...save}
                  />
                )}
              />
            ),
            customFields: table.customFields,
            columnOrder: table.columnOrder,
            onColumnOrderChange: table.setColumnOrder,
            columnState: {
              personal: table.columnsPersonal,
              canSaveToView: capabilities.canEditFields,
              savingToView: table.savingColumnsToView,
              onSaveToView: table.saveColumnsToView,
              onReset: table.resetColumns,
              saveFailed: table.columnsSaveFailed,
              onRetrySave: table.retryColumnsSave,
              saveToViewFailed: table.saveColumnsToViewFailed,
              saveToViewConflict: table.saveColumnsToViewConflict,
              saveToViewConflictBy: table.saveColumnsToViewConflictBy,
              savedToView: table.columnsSavedToView,
            },
            hiddenColumnIds: table.hiddenColumnIds,
            onColumnVisibleChange: table.setColumnVisible,
            density: table.density,
            onDensityChange: table.setDensity,
            canAdd: capabilities.canCreateCard,
          }}
          groups={groups}
          statusOptions={statusOptions}
          addGroup={
            capabilities.canEditFields && groupField && !table.flatGroupField
              ? {
                  formCopy: optionFormCopy,
                  kind: isStatusGrouping ? "status" : "value",
                  existingNames: groupField.options.map(
                    (option) => option.label,
                  ),
                  pending: addOption.isPending,
                  onSubmit: async (draft) => {
                    try {
                      await addOption.mutateAsync({
                        fieldId: groupField.id,
                        name: draft.name,
                        color: draft.color,
                        category: isStatusGrouping ? draft.category : undefined,
                      });
                    } catch (error) {
                      toast.error(
                        fillTableCopy(copy.failed.addGroup, {
                          name: draft.name,
                        }),
                      );
                      throw error;
                    }
                  },
                  boardGroup: capabilities.canCreateCard
                    ? {
                        existingTitles: table.groups.map(
                          (group) => group.title,
                        ),
                        pending: addingGroup,
                        onSubmit: (draft) => addGroup(draft),
                      }
                    : undefined,
                }
              : undefined
          }
          groupMenu={groupMenu}
          columnWidths={table.columnWidths}
          onColumnWidthChange={table.setColumnWidth}
          onColumnWidthReset={table.resetColumnWidth}
          selectedIds={selectedIds}
          collapsedGroupIds={collapsed}
          openItemId={selectedItemId}
          split={split}
          canEdit={capabilities.canEditFields}
          editors={editors}
          fieldEditing={fieldEditing}
          onRename={
            capabilities.canEditFields
              ? (cardId, title) => writeTitle(cardId, title)
              : undefined
          }
          canCreate={capabilities.canCreateCard}
          onOpenCreateDialog={() => setCreateOpen(true)}
          canArchive={capabilities.canDelete}
          paging={
            table.paging
              ? {
                  boardTotal: table.boardTotals.total,
                  boardFiltered:
                    table.boardTotals.filtered < table.boardTotals.total
                      ? projection.visibleCount
                      : null,
                  loadMore: (groupId) =>
                    void table.loadMoreLane(
                      groupId === "none" ? null : groupId,
                    ),
                  loading: table.lanePages.loading,
                  failed: table.lanePages.failed,
                }
              : undefined
          }
          shown={projection.visibleCount}
          hidden={projection.hiddenCount}
          canShowDone={!showDone && projection.doneHiddenCount > 0}
          noResults={groups.length === 0 && projection.totalCount > 0}
          noResultsAssignee={singleAssigneeName}
          archivedNotice={
            pendingArchive.length > 0
              ? {
                  count: pendingArchive.length,
                  onUndo: undoArchive,
                  onClose: flushArchive,
                }
              : null
          }
          onRowSelectedChange={(id, selected) =>
            setSelection((current) => {
              const next = new Set(current);
              if (selected) next.add(id);
              else next.delete(id);
              return next;
            })
          }
          onSelectAllChange={(selectAll) =>
            setSelection(
              selectAll
                ? new Set([...visibleIds].slice(0, BULK_ITEM_LIMIT))
                : new Set(),
            )
          }
          onClearSelection={() => setSelection(new Set())}
          onGroupToggle={(groupId) => {
            const next = new Set(collapsed);
            if (next.has(groupId)) next.delete(groupId);
            else next.add(groupId);
            setCollapsed(next);
          }}
          onOpenItem={(id) => onSelectedItemChange?.(id)}
          onStatusChange={writeStatus}
          onCreateItem={handleCreate}
          onClearFilter={() => {
            view.setFilter({ ...view.state.filter, conditions: [] });
            table.search.setQuery("");
            setShowDone(true);
          }}
          onShowDone={() => setShowDone(true)}
          onSelectGroup={(groupId) => setGroupPick({ groupId, reading: true })}
          groupPickNote={
            groupPick && !groupPick.reading && pickedGroupTotal > pickedInGroup
              ? {
                  groupId: groupPick.groupId,
                  picked: pickedInGroup,
                  total: pickedGroupTotal,
                  onClear: () => {
                    const rows = new Set(
                      pickedGroup?.rows.map((row) => row.id) ?? [],
                    );
                    setSelection(
                      (current) =>
                        new Set([...current].filter((id) => !rows.has(id))),
                    );
                    setGroupPick(null);
                  },
                }
              : null
          }
          bulkSaving={bulkUpdate.isPending}
          bulkDone={doneNotice}
          goneNotice={
            goneNotice
              ? { ...goneNotice, onClose: () => setGoneNotice(null) }
              : null
          }
          bulkFailure={
            failure
              ? {
                  detail: failure.detail,
                  onRetry: failure.limited
                    ? undefined
                    : () => bulkWrite(failure.change),
                }
              : null
          }
          onBulkStatus={(optionId) =>
            bulkWrite({ type: "set-status", statusOptionId: optionId })
          }
          onBulkDue={(day) =>
            bulkWrite(
              day
                ? { type: "set-due-date", dueDate: dueOnDay(day, timeZone) }
                : { type: "clear-due-date" },
            )
          }
          rowActions={{
            onDuplicate: capabilities.canCreateCard
              ? removal.requestDuplicate
              : undefined,
            onCopyLink: handleCopyLink,
            // A row archives with the table's own undo window, not a dialog.
            onArchive: capabilities.canDelete
              ? (id) => {
                  noteTitle(id);
                  startArchive([id]);
                  setSelection(new Set());
                }
              : undefined,
            onDelete: capabilities.canDelete
              ? removal.requestDelete
              : undefined,
            onMoveToBoard: capabilities.canMoveCard
              ? removal.requestMove
              : undefined,
          }}
          bulkAssign={
            editors
              ? {
                  members,
                  onAssign: (userId) =>
                    bulkWrite(
                      userId
                        ? { type: "assign", userId }
                        : { type: "unassign-all" },
                    ),
                }
              : undefined
          }
          bulkMove={
            capabilities.canEditFields
              ? {
                  boards: moveTargets,
                  onMove: (targetBoardId) =>
                    writeToSelected((id) => {
                      noteTitle(id);
                      moveItem.mutate({ cardId: id, targetBoardId });
                    }),
                }
              : undefined
          }
          onBulkDelete={
            capabilities.canDelete
              ? () => bulkWrite({ type: "delete" })
              : undefined
          }
          bulkPriority={
            itemFields.priority
              ? {
                  options: itemFields.priority.options.map((option) => ({
                    id: option.id,
                    label: option.label,
                  })),
                  onPriority: (optionId) =>
                    bulkWrite({
                      type: "set-priority",
                      priorityOptionId: optionId,
                    }),
                }
              : undefined
          }
          onBulkArchive={() => {
            for (const id of selectedList) noteTitle(id);
            startArchive(selectedList);
            setSelection(new Set());
          }}
        />
      </div>

      {board && capabilities.canCreateCard ? (
        <CardCreatePopup
          open={createOpen}
          onOpenChange={setCreateOpen}
          workspaceId={workspaceId}
          board={board}
          groups={table.groups}
          defaultGroupId={table.groups[0]?.id ?? ""}
          defaultStatusId={null}
          currentUserId={currentUserId}
          onOpenItem={(id) => onSelectedItemChange?.(id)}
        />
      ) : null}
      {selectedItemId && split ? (
        <>
          <TableSplitDivider
            containerRef={tableRef}
            paneId="table-split-pane"
            width={splitPane.width}
            onPreview={splitPane.preview}
            onCommit={splitPane.commit}
            label={copy.header.splitGrip}
          />
          <div
            id="table-split-pane"
            data-slot="table-split-pane"
            style={{ width: `${(splitPane.width * 100).toFixed(2)}%` }}
            className="h-full min-w-0 flex-none"
          >
            <KanbanSelectedItem
              presentation="pane"
              board={board}
              onOpenItem={openItem}
              cardId={selectedItemId}
              capabilities={capabilities}
              groups={sheetGroups}
              groupField={table.groupByField}
              onClose={() =>
                onSelectedItemChange?.(undefined, { replace: true })
              }
              onRestoreFocus={restoreFocus}
              onCopyLink={handleCopyLink}
              onMoveToGroup={handleMoveToGroup}
              onUpdateFieldValue={handleSheetFieldValue}
              onDuplicate={removal.requestDuplicate}
            />
          </div>
        </>
      ) : selectedItemId ? (
        <KanbanSelectedItem
          board={board}
          onOpenItem={openItem}
          cardId={selectedItemId}
          capabilities={capabilities}
          groups={sheetGroups}
          groupField={table.groupByField}
          onClose={() => onSelectedItemChange?.(undefined, { replace: true })}
          onRestoreFocus={restoreFocus}
          onCopyLink={handleCopyLink}
          onMoveToGroup={handleMoveToGroup}
          onUpdateFieldValue={handleSheetFieldValue}
          onDuplicate={removal.requestDuplicate}
        />
      ) : null}
      {removal.dialogs}
    </div>
  );
}
