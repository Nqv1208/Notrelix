import { useEffect, useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  buildFilterFields,
  filterLanesByCompound,
  findStatusField,
  groupableFields,
  groupCardsByField,
  groupCardsByStatus,
  countCardsByLane,
  laneSizes,
  NO_STATUS_LANE,
  withLoadedBeside,
  selectOptionValue,
  dropStaleConditions,
  type BoardGroup,
  type BoardPaging,
  type Card,
  type DateBucket,
  type FieldDefinition,
  type FilterFieldInput,
  type KanbanStatusLane,
  type ViewState,
} from "@notrelix/work-management-core";
import { findBoardCard } from "../cache/card-restore";
import { wmQueryKeys } from "../queries/keys";
import { isVersionConflict } from "../queries/use-item-conflict";
import { useFullBoard } from "../queries/use-full-board";
import {
  useBoardReadNeed,
  useLanePager,
  WINDOW_LANE_PAGE,
} from "../queries/board-read";
import { useWorkManagementServices } from "../services";
import { useBoardLabels } from "../queries/use-board-labels";
import { laneKeyOf } from "../cache/lane-pages";
import { useDebounce } from "./use-debounce";
import {
  dateWindowCondition,
  searchMembersOf,
  serverFilterOf,
} from "./server-view-criteria";
import {
  dropUnknownFilterIds,
  kanbanFilterChoices,
  useKanbanFilters,
  type KanbanLaneFilter,
} from "./use-kanban-filters";
import { useDropItemInLane } from "../mutations/use-drop-item-in-lane";
import { useMoveCard } from "../mutations/use-move-card";
import { useUpdateFieldValue } from "../mutations/use-update-field-value";
import {
  useCreateItemInLane,
  useUpdateItemStatus,
} from "../mutations/use-update-item-status";

/** A field the Kanban can be grouped by ("Nhóm theo"). */
export interface KanbanGroupByField {
  readonly id: string;
  readonly name: string;
  readonly kind: "status" | "select";
}

/** The member's own view state and what the hook needs to name things (copy stays with the view). */
export interface UseBoardKanbanView {
  readonly state: ViewState;
  readonly names: FilterFieldInput["names"];
  /** The label of a date bucket key ("Tuần 12/10 – 18/10/2026"). */
  readonly bucketLabel: (key: string, bucket: DateBucket) => string;
  readonly timeZone?: string;
  /** False for the Kanban: its lanes are columns of a Status or Select field, never a person or date split. */
  readonly flatGroups?: boolean;
}

export interface UseBoardKanbanOptions {
  /** The compound filter, grouping by person or date and the sort levels; absent: only the legacy `filter`. */
  readonly view?: UseBoardKanbanView;
  /** Field id from the route `groupBy` parameter; unknown ids fall back to Status. */
  readonly groupBy?: string;
  readonly filter: KanbanLaneFilter;
  /**
   * The view lays cards out by something the server's Status lanes cannot serve (a calendar, a timeline): the
   * board is read whole, not in pages.
   */
  readonly allCards?: boolean;
  /**
   * The view shows the items whose dates touch a window (a calendar month, a timeline range): the server keeps
   * those, and every page of them is read, so a large board stays paged. `basis` is `span` (start to due),
   * `due`, or a Date field id. Wins over `allCards` while the server can say the rest of the filter.
   */
  readonly dateWindow?: {
    readonly basis: string;
    readonly from: string;
    readonly to: string;
  };
  /** Whether a card is overdue (same calendar rule as the card's due wording). */
  readonly isOverdue: (card: Card) => boolean;
  /**
   * Called for every failed write, also when a later write of the same kind
   * has started or the view has unmounted (hook-level, not per call).
   */
  readonly onWriteError?: (failure: KanbanWriteFailure) => void;
}

/** A failed Kanban write; the card is already back where it was. */
export interface KanbanWriteFailure {
  readonly kind: "status" | "field" | "move" | "create" | "place";
  /** The card, or `null` for an item that was being created. */
  readonly cardId: string | null;
  /** The title of the item being created. */
  readonly title?: string;
  readonly error: unknown;
  /**
   * Set when the write lost to someone else's change (a stale version): the
   * card as the board read now holds it, so the view can say who moved it and
   * where it is.
   */
  readonly conflict?: { readonly card: Card } | undefined;
}

/**
 * Lanes for a Select field: one lane per option in option order, then a lane
 * for cards without a value when there are any. Same lane model and card rules
 * as the Status lanes (child, archived and deleted items are left out). A read
 * paged by this field gives each lane the server's sizes.
 */
export function groupCardsBySelectField(
  field: FieldDefinition,
  groups: readonly BoardGroup[],
  paging?: BoardPaging,
): KanbanStatusLane[] {
  const byOption = new Map<string, Card[]>(
    field.options.map((option) => [option.id, []]),
  );
  const withoutValue: Card[] = [];
  for (const group of groups) {
    for (const card of group.cards) {
      if (card.parentItemId || card.isArchived || card.isDeleted) continue;
      const optionId = selectOptionValue(card.fieldValues[field.id]);
      const lane = optionId ? byOption.get(optionId) : undefined;
      if (lane) lane.push(card);
      else withoutValue.push(card);
    }
  }
  const lanes: KanbanStatusLane[] = field.options.map((option) => {
    const cards = byOption.get(option.id) ?? [];
    return {
      optionId: option.id,
      name: option.label,
      category: null,
      color: option.color || null,
      cards,
      ...laneSizes(paging, option.id, cards.length),
    };
  });
  if (
    withoutValue.length > 0 ||
    (paging?.lanes[NO_STATUS_LANE]?.total ?? 0) > 0
  ) {
    lanes.push({
      optionId: null,
      name: "",
      category: null,
      color: null,
      cards: withoutValue,
      ...laneSizes(paging, NO_STATUS_LANE, withoutValue.length),
    });
  }
  return lanes;
}

/** The groups of a read with those of the tray read beside it (a card in both stays once). */
function mergeGroups(
  groups: readonly BoardGroup[],
  extra: readonly BoardGroup[] | undefined,
): BoardGroup[] {
  if (!extra || extra.length === 0) return [...groups];
  const known = new Set(groups.flatMap((g) => g.cards.map((c) => c.id)));
  const byId = new Map(groups.map((g) => [g.id, g] as const));
  const merged = [...groups];
  for (const group of extra) {
    const fresh = group.cards.filter((card) => !known.has(card.id));
    if (fresh.length === 0) continue;
    const own = byId.get(group.id);
    if (own) {
      const at = merged.indexOf(own);
      merged[at] = { ...own, cards: [...own.cards, ...fresh] };
    } else merged.push({ ...group, cards: fresh });
  }
  return merged;
}

/** The Status field first, then the other Select fields. */
export function kanbanGroupByFields(
  fields: readonly FieldDefinition[],
): KanbanGroupByField[] {
  const status = findStatusField(fields);
  const selects = fields.filter(
    (field) =>
      field.id !== status?.id &&
      field.fieldType === "select" &&
      field.options.length > 0,
  );
  return [
    ...(status
      ? [{ id: status.id, name: status.name, kind: "status" as const }]
      : []),
    ...selects.map((field) => ({
      id: field.id,
      name: field.name,
      kind: "select" as const,
    })),
  ];
}

/**
 * The Kanban of a board: lanes by the grouping field (Status unless the
 * route names another Select field), the view filter and search applied, and
 * the writes a lane needs (status or field value, reorder, create in lane).
 */
export function useBoardKanban(
  boardId: string,
  workspaceId: string,
  {
    groupBy,
    filter,
    isOverdue,
    onWriteError,
    view,
    allCards = false,
    dateWindow,
  }: UseBoardKanbanOptions,
) {
  const { board, groups, paging, isLoading, error, refetch } = useFullBoard(
    boardId,
    workspaceId,
  );
  const [query, setQuery] = useState("");
  const debouncedQuery = useDebounce(query, 250);

  const fields = board?.fieldDefinitions;
  const statusField = useMemo(
    () => (fields ? findStatusField(fields) : undefined),
    [fields],
  );
  const groupByFields = useMemo(
    () => (fields ? kanbanGroupByFields(fields) : []),
    [fields],
  );
  // The cards hold only some of the board's labels (a page, or none that use a label): the filter offers the
  // board's own list, and a label of it that was deleted is told apart from one no loaded card holds.
  const boardLabels = useBoardLabels(boardId, workspaceId);
  const pagedLabels = useMemo(
    () =>
      boardLabels.data
        ? boardLabels.data.map((label) => ({ id: label.id, name: label.name }))
        : undefined,
    [boardLabels.data],
  );
  const labelChoices = useMemo(
    () =>
      pagedLabels ?? (board ? kanbanFilterChoices(board, groups).labels : []),
    [board, groups, pagedLabels],
  );
  const filterFields = useMemo(
    () =>
      board && view
        ? buildFilterFields({
            fieldDefinitions: board.fieldDefinitions,
            members: board.members,
            labels: labelChoices,
            labelsComplete: pagedLabels !== undefined,
            names: view.names,
            isOverdue,
          })
        : [],
    [board, view, labelChoices, pagedLabels, isOverdue],
  );
  const memberName = useMemo(() => {
    const names = new Map<string, string>();
    for (const member of board?.members ?? [])
      names.set(member.userId, member.name);
    for (const group of groups)
      for (const card of group.cards)
        for (const member of card.members)
          if (!names.has(member.userId)) names.set(member.userId, member.name);
    return (userId: string) => names.get(userId) ?? userId;
  }, [board, groups]);
  /** The field a view can group by besides the Status and Select fields: a person or a date field. */
  const flatGroupField = useMemo(
    () =>
      groupBy &&
      view?.flatGroups !== false &&
      !groupByFields.some((field) => field.id === groupBy)
        ? groupableFields(filterFields).find((field) => field.id === groupBy)
        : undefined,
    [filterFields, groupBy, groupByFields, view?.flatGroups],
  );
  const groupByField = useMemo(() => {
    const named = groupBy
      ? groupByFields.find((field) => field.id === groupBy)
      : undefined;
    const chosen = named ?? groupByFields[0];
    return chosen ? fields?.find((field) => field.id === chosen.id) : undefined;
  }, [fields, groupBy, groupByFields]);

  const filterChoices = useMemo(() => {
    if (!board) return { statuses: [], assignees: [], labels: [] };
    const choices = kanbanFilterChoices(board, groups);
    return pagedLabels ? { ...choices, labels: pagedLabels } : choices;
  }, [board, groups, pagedLabels]);
  // Ids the board no longer has never narrow the board (a stale URL).
  const appliedFilter = useMemo(
    () => (board ? dropUnknownFilterIds(filter, filterChoices) : filter),
    [board, filter, filterChoices],
  );

  // Pages of lanes serve a view that lays the board out by Status or by a Select field and filters by what the
  // server can evaluate: the toolbar facets and the member's own filter go as `filter`, the search box as `q`
  // (with the people whose name holds it), the Select field as `groupBy`. A person or date grouping, a
  // swimlane, or a filter the server cannot say (overdue) reads the whole board.
  const compoundFilter = view?.state.filter;
  const serverFilter = useMemo(
    () =>
      fields
        ? serverFilterOf(
            appliedFilter,
            compoundFilter
              ? dropStaleConditions(compoundFilter, filterFields)
              : undefined,
            fields,
            dateWindow &&
              dateWindowCondition(
                dateWindow.basis,
                dateWindow.from,
                dateWindow.to,
              ),
          )
        : "",
    [fields, appliedFilter, compoundFilter, filterFields, dateWindow],
  );
  const serverGroupBy =
    groupByField && groupByField.id !== statusField?.id
      ? groupByField.id
      : undefined;
  const needsWholeBoard =
    (allCards && !dateWindow) ||
    Boolean(flatGroupField) ||
    Boolean(view?.state.lane) ||
    serverFilter === null;
  const search = debouncedQuery.trim();
  const searchMembers = useMemo(() => {
    if (!search || !board) return "";
    const people = new Map<string, string>();
    for (const member of board.members) people.set(member.userId, member.name);
    for (const group of groups)
      for (const card of group.cards)
        for (const member of card.members)
          if (!people.has(member.userId))
            people.set(member.userId, member.name);
    return searchMembersOf(search, people);
  }, [search, board, groups]);
  useBoardReadNeed(boardId, workspaceId, {
    full: needsWholeBoard,
    windowed: Boolean(dateWindow) && !needsWholeBoard,
    filter: needsWholeBoard ? "" : (serverFilter ?? ""),
    sort: "",
    search,
    ...(searchMembers ? { searchMembers } : {}),
    ...(serverGroupBy ? { groupBy: serverGroupBy } : {}),
  });
  const lanePager = useLanePager(boardId, workspaceId);
  // The items with no date in the window's basis are not in the window read: the tray of undated items reads
  // them beside it (one page of each lane), under the same filter and search.
  const services = useWorkManagementServices();
  const trayFilter = useMemo(() => {
    if (!dateWindow || !fields) return null;
    const fieldId =
      dateWindow.basis === "span"
        ? "$span"
        : dateWindow.basis === "due"
          ? "$due"
          : dateWindow.basis;
    return serverFilterOf(
      appliedFilter,
      compoundFilter
        ? dropStaleConditions(compoundFilter, filterFields)
        : undefined,
      fields,
      { fieldId, operator: "is_empty", values: [] },
    );
  }, [dateWindow, fields, appliedFilter, compoundFilter, filterFields]);
  const trayOn = Boolean(dateWindow) && !needsWholeBoard && trayFilter !== null;
  const tray = useQuery({
    queryKey: [
      ...wmQueryKeys.fullBoard(workspaceId, boardId),
      "undated",
      trayFilter,
      search,
      searchMembers,
    ],
    queryFn: () =>
      services.boards.getFullBoard(boardId, {
        workspaceId,
        page: {
          size: WINDOW_LANE_PAGE,
          filter: trayFilter ?? "",
          sort: "",
          ...(search ? { search } : {}),
          ...(search && searchMembers ? { searchMembers } : {}),
        },
      }),
    enabled: trayOn,
    staleTime: 10_000,
  });
  const undatedTotal = trayOn ? tray.data?.paging?.filteredTotal : undefined;

  const allLanes = useMemo(() => {
    if (!board) return [];
    const sortedGroups = mergeGroups(groups, tray.data?.groups).sort(
      (a, b) => a.position - b.position,
    );
    // The tray's cards join the cache after the lanes were counted: they must not grow the lane sizes.
    const known = new Set(groups.flatMap((g) => g.cards.map((c) => c.id)));
    const sized = paging
      ? withLoadedBeside(
          paging,
          countCardsByLane(
            {
              fieldDefinitions: board.fieldDefinitions,
              groups: (tray.data?.groups ?? []).map((g) => ({
                ...g,
                cards: g.cards.filter((c) => !known.has(c.id)),
              })),
            },
            paging.criteria.groupBy,
          ),
        )
      : undefined;
    if (flatGroupField && view) {
      const topLevel = sortedGroups.flatMap((group) =>
        group.cards.filter(
          (card) => !card.parentItemId && !card.isArchived && !card.isDeleted,
        ),
      );
      return groupCardsByField(
        topLevel,
        flatGroupField,
        view.state.group?.fieldId === flatGroupField.id
          ? view.state.group.bucket
          : undefined,
        {
          person: memberName,
          bucket: view.bucketLabel,
          ...(view.timeZone ? { timeZone: view.timeZone } : {}),
        },
      );
    }
    if (!groupByField || groupByField.id === statusField?.id) {
      return groupCardsByStatus({
        fieldDefinitions: board.fieldDefinitions,
        groups: sortedGroups,
        paging: sized,
      });
    }
    return groupCardsBySelectField(
      groupByField,
      sortedGroups,
      sized?.criteria.groupBy === groupByField.id ? sized : undefined,
    );
  }, [
    board,
    groups,
    tray.data,
    groupByField,
    statusField,
    flatGroupField,
    view,
    memberName,
    paging,
  ]);

  // A date window shows every item that touches it: the lanes' pages are read to their ends, a big page at a time.
  const windowKey = dateWindow
    ? `${dateWindow.basis}|${dateWindow.from}|${dateWindow.to}`
    : "";
  const windowOpen =
    Boolean(dateWindow) &&
    !needsWholeBoard &&
    paging?.criteria.filter === serverFilter;
  const unreadLanes = windowOpen
    ? Object.entries(paging?.lanes ?? {}).filter(([, lane]) => lane.nextCursor)
    : [];
  const unreadKey = unreadLanes.map(([key]) => key).join(",");
  useEffect(() => {
    for (const key of unreadKey ? unreadKey.split(",") : [])
      if (!lanePager.failed.has(key))
        void lanePager.loadMore(key, WINDOW_LANE_PAGE);
    // loadMore reads the cache itself; a finished page changes `paging`, which changes this key.
  }, [unreadKey, windowKey, paging]);

  const legacyFiltered = useKanbanFilters(allLanes, appliedFilter, {
    query: debouncedQuery,
    isOverdue,
  });
  const compound = view?.state.filter;
  const filtered = useMemo(() => {
    if (!compound || compound.conditions.length === 0) return legacyFiltered;
    const lanes = filterLanesByCompound(
      legacyFiltered.lanes,
      compound,
      filterFields,
      memberName,
      view?.timeZone,
    );
    return {
      ...legacyFiltered,
      lanes,
      visibleCount: lanes.reduce((sum, lane) => sum + lane.cards.length, 0),
      active: true,
    };
  }, [compound, filterFields, legacyFiltered, memberName, view?.timeZone]);

  const queryClient = useQueryClient();
  // A refused stale write has already refetched the board (the write's own
  // cleanup), so the card read from the cache is the other person's version.
  const conflictOf = (error: unknown, cardId: string) => {
    if (!isVersionConflict(error) || !workspaceId) return undefined;
    const card = findBoardCard(
      queryClient.getQueryData(wmQueryKeys.fullBoard(workspaceId, boardId)),
      cardId,
    );
    return card ? { card } : undefined;
  };
  // Who last changed a card, read from the cache after a refetch (the other person once a write lost).
  const lastEditorOf = (cardId: string) =>
    workspaceId
      ? (findBoardCard(
          queryClient.getQueryData(wmQueryKeys.fullBoard(workspaceId, boardId)),
          cardId,
        )?.updatedByName ?? undefined)
      : undefined;
  const updateStatus = useUpdateItemStatus(boardId, workspaceId, {
    onError: (error, input) =>
      onWriteError?.({
        kind: "status",
        cardId: input.cardId,
        error,
        conflict: conflictOf(error, input.cardId),
      }),
  });
  const updateFieldValue = useUpdateFieldValue(boardId, workspaceId, {
    onError: (error, input) =>
      onWriteError?.({
        kind: "field",
        cardId: input.cardId,
        error,
        conflict: conflictOf(error, input.cardId),
      }),
  });
  const moveCard = useMoveCard(boardId, workspaceId, {
    onError: (error, input) =>
      onWriteError?.({
        kind: "move",
        cardId: input.cardId,
        error,
        conflict: conflictOf(error, input.cardId),
      }),
  });
  const dropItemInLane = useDropItemInLane(boardId, workspaceId, {
    onError: (error, input) =>
      onWriteError?.({
        kind: "place",
        cardId: input.cardId,
        error,
        conflict: conflictOf(error, input.cardId),
      }),
  });
  const createItemInLane = useCreateItemInLane(boardId, workspaceId, {
    onError: (error, input) =>
      onWriteError?.({
        kind: "create",
        cardId: null,
        title: input.title,
        error,
      }),
  });

  const boardTotals = {
    total: allLanes.reduce((sum, lane) => sum + lane.total, 0),
    filtered: allLanes.reduce(
      (sum, lane) => sum + (lane.filteredTotal ?? lane.cards.length),
      0,
    ),
  };

  return {
    board,
    groups,
    /** Reads the board again (the "Tải lại" of a conflict). */
    refetch,
    lastEditorOf,
    statusField,
    groupByField,
    /** The person or date field the view is grouped by, when it is one (lanes are then built from card values). */
    flatGroupField,
    groupByFields,
    /** The fields a filter, sort, group or swimlane can name (empty without `view`). */
    filterFields,
    memberName,
    /** Lanes before the filter (lane totals, K/J order without a filter). */
    allLanes,
    /** Lanes with the filter and search applied; `total` is the lane total. */
    lanes: filtered.lanes,
    // A paged read: the server's sizes (items that pass the filter, items of the board), not those of the loaded pages.
    visibleCount:
      paging && !dateWindow ? boardTotals.filtered : filtered.visibleCount,
    totalCount: paging && !dateWindow ? boardTotals.total : filtered.totalCount,
    filterActive: filtered.active,
    /** The status options, people and labels the filter menu offers. */
    filterChoices,
    /** A paged read: the sizes of the board and of each lane; absent when every item is loaded. */
    paging,
    /** Items of the board, and those that pass the server filter (what lanes hold plus what they could still load). */
    boardTotals,
    /** Reads the next page of a lane (`optionId` null: the lane without a value). */
    loadMoreLane: (optionId: string | null) =>
      lanePager.loadMore(laneKeyOf({ optionId })),
    /** Lanes (by option id, `none` for no status) whose next page is being read, or failed to read. */
    lanePages: { loading: lanePager.loading, failed: lanePager.failed },
    /** Items without a date in the window's basis (the tray's size); absent without a date window. */
    undatedTotal,
    /** A date window is read: false while pages of the window are still coming in. */
    windowComplete: !windowOpen || unreadLanes.length === 0,
    isLoading,
    error,
    search: { query, setQuery, debouncedQuery },
    updateStatus,
    updateFieldValue,
    moveCard,
    dropItemInLane,
    createItemInLane,
  };
}
