import React, { useCallback, useMemo, useRef, useState } from "react";
import {
  FlatList,
  Pressable,
  RefreshControl,
  ScrollView,
  View,
  useWindowDimensions,
  type NativeScrollEvent,
  type NativeSyntheticEvent,
} from "react-native";
import {
  Banner,
  Chip,
  EmptyState,
  ErrorState,
  Fab,
  Icon,
  IconButton,
  LaneTabs,
  SegmentedControl,
  Text,
  TextField,
  useToast,
  useTheme,
} from "@notrelix/ui-mobile";
import { BoardCalendar } from "../components/board-calendar";
import { BoardListRow, KanbanCard } from "../components/board-card";
import {
  BoardMembersSheet,
  BoardOptionsSheet,
  BoardShareSheet,
} from "../components/board-sheets";
import { QuickAddSheet, addableBoards } from "../components/quick-add-sheet";
import { AssigneeSheet, DueSheet, StatusSheet } from "../components/sheets";
import { StatusGlyph } from "../components/glyphs";
import { RowsSkeleton, clockText } from "../components/states";
import { copy } from "../copy";
import { useBoardEntries } from "../data/feed-queries";
import { useBoardData } from "../data/use-board";
import { useCardLedger, useCardWrites } from "../data/use-board-writes";
import { useBoardSharingRead } from "../data/use-board-sharing";
import { useCreateItem } from "../data/use-create-item";
import { useSpaceTree } from "../data/use-spaces";
import { useWorkHost } from "../host/work-host";
import type { CardHandlers } from "../model/board-actions";
import {
  BOARD_FILTER_IDS,
  BOARD_VIEW_MODES,
  applyFilters,
  doneLane,
  filterCounts,
  nextSort,
  sortCards,
  type BoardCardView,
  type BoardFilterId,
  type BoardLaneView,
  type BoardSortId,
  type BoardViewMode,
} from "../model/board-model";
import type { PersonChoice, StatusChoice } from "../model/item-model";
import { isOffline } from "../model/row-writes";
import { buildSpaceRows, spaceNameOfBoard } from "../model/spaces-model";

export interface BoardScreenProps {
  readonly boardId: string;
  readonly onBack: () => void;
  readonly onOpenItem: (itemId: string, boardId: string) => void;
  /** Copies the board's link; absent: the option is left out. */
  readonly onCopyBoardLink?: (boardId: string) => void;
  readonly onCopyItemLink?: (itemId: string) => void;
  /** Opens the web app on board setup or automation (they are not built on the phone). */
  readonly onOpenOnWeb?: (
    target: "settings" | "automation" | "sharing",
    boardId: string,
  ) => void;
  readonly initialView?: BoardViewMode;
  readonly initialSheet?: "options" | "share" | "members" | "quick-add";
  /** Distance of the "Thêm công việc" button above the screen's bottom edge. */
  readonly fabBottomOffset?: number;
}

const VIEW_LABEL: Record<BoardViewMode, string> = {
  list: copy.board.list,
  kanban: copy.board.kanban,
  calendar: copy.board.calendar,
};

const FILTER_LABEL: Record<BoardFilterId, string> = copy.board.filters;

function Bar({
  backLabel,
  onBack,
  searching,
  onToggleSearch,
  onOptions,
}: {
  readonly backLabel: string;
  readonly onBack: () => void;
  readonly searching: boolean;
  readonly onToggleSearch: () => void;
  readonly onOptions: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        minHeight: 48,
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        paddingHorizontal: theme.spacing[2],
        borderBottomWidth: theme.borderWidth.hairline,
        borderBottomColor: theme.colors.line,
        backgroundColor: theme.colors.panel,
      }}
    >
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`${copy.board.back} ${backLabel}`}
        onPress={onBack}
        hitSlop={8}
        style={{
          minHeight: theme.sizes.touchTarget,
          flexDirection: "row",
          alignItems: "center",
          flexShrink: 1,
        }}
      >
        <Icon name="ChevronLeft" size={24} tone="accent" />
        <Text variant="body" tone="accent" numberOfLines={1}>
          {backLabel}
        </Text>
      </Pressable>
      <View style={{ flexDirection: "row" }}>
        <IconButton
          icon={searching ? "X" : "Search"}
          accessibilityLabel={
            searching ? copy.board.searchClose : copy.board.search
          }
          onPress={onToggleSearch}
        />
        <IconButton
          icon="MoreHorizontal"
          accessibilityLabel={copy.board.options}
          onPress={onOptions}
        />
      </View>
    </View>
  );
}

function SectionHead({
  lane,
  open,
  onToggle,
}: {
  readonly lane: BoardLaneView;
  readonly open: boolean;
  readonly onToggle: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${lane.name}, ${lane.total}`}
      accessibilityState={{ expanded: open }}
      onPress={onToggle}
      style={{
        minHeight: theme.sizes.touchTarget,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[4],
      }}
    >
      <Icon
        name={open ? "ChevronDown" : "ChevronRight"}
        size={18}
        tone="muted"
      />
      <StatusGlyph bucket={lane.bucket} size={18} />
      <Text variant="subheading">{lane.name}</Text>
      <Text variant="label" tone="meta">
        {lane.total}
      </Text>
    </Pressable>
  );
}

function LoadMore({
  lane,
  loading,
  failed,
  onPress,
}: {
  readonly lane: BoardLaneView;
  readonly loading: boolean;
  readonly failed: boolean;
  readonly onPress: () => void;
}): React.ReactNode {
  const theme = useTheme();
  if (!lane.hasMore) return null;
  const rest = Math.max(1, lane.total - lane.cards.length);
  const label = loading
    ? copy.board.loadingMore
    : failed
      ? copy.board.moreFailed
      : copy.board.showMore(rest);
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      disabled={loading}
      onPress={onPress}
      style={{
        minHeight: theme.sizes.touchTarget,
        justifyContent: "center",
        paddingHorizontal: theme.spacing[4],
      }}
    >
      <Text variant="label" tone={failed ? "danger" : "accent"}>
        {label}
      </Text>
    </Pressable>
  );
}

/** One board: List, Kanban lanes or Calendar, with the board options, the card menu and quick add. */
export function BoardScreen({
  boardId,
  onBack,
  onOpenItem,
  onCopyBoardLink,
  onCopyItemLink,
  onOpenOnWeb,
  initialView = "list",
  initialSheet,
  fabBottomOffset = 0,
}: BoardScreenProps): React.ReactNode {
  const theme = useTheme();
  const toast = useToast();
  const { width } = useWindowDimensions();
  const { now, viewer } = useWorkHost();

  const [mode, setMode] = useState<BoardViewMode>(initialView);
  const [filters, setFilters] = useState<readonly BoardFilterId[]>([]);
  const [sort, setSort] = useState<BoardSortId>("lane");
  const [showDone, setShowDone] = useState(false);
  const [searching, setSearching] = useState(false);
  const [openLanes, setOpenLanes] = useState<Record<string, boolean>>({});
  const [activeLane, setActiveLane] = useState<string | null>(null);
  const [selectedDay, setSelectedDay] = useState(() => new Date(now()));
  const [month, setMonth] = useState(() => ({
    year: new Date(now()).getFullYear(),
    month: new Date(now()).getMonth(),
  }));
  const [sheet, setSheet] = useState<
    "options" | "share" | "members" | "quick-add" | null
  >(initialSheet ?? null);
  const [picker, setPicker] = useState<{
    readonly kind: "status" | "due" | "assignee";
    readonly card: BoardCardView;
  } | null>(null);
  const [refreshing, setRefreshing] = useState(false);
  const pager = useRef<React.ComponentRef<typeof ScrollView>>(null);

  const ledger = useCardLedger();
  const data = useBoardData(boardId, {
    calendar: mode === "calendar" ? month : null,
    onWriteError: ledger.onWriteError,
  });
  const writes = useCardWrites(boardId, data, ledger);
  const boards = useBoardEntries();
  const tree = useSpaceTree();
  const { create, submitting } = useCreateItem();
  const sharing = useBoardSharingRead(boardId, sheet === "share");

  const spaceName = useMemo(
    () =>
      spaceNameOfBoard(
        buildSpaceRows(tree.data ?? [], boards.data ?? []),
        boardId,
      ),
    [tree.data, boards.data, boardId],
  );
  // The chips are drawn in the list only, so only the list is filtered.
  const lanes = useMemo(
    () =>
      applyFilters(
        data.lanes,
        mode === "list" ? filters : [],
        viewer.id,
        now(),
      ),
    [data.lanes, filters, mode, viewer.id, now],
  );
  const counts = useMemo(
    () => filterCounts(data.lanes, viewer.id, now()),
    [data.lanes, viewer.id, now],
  );
  const finish = useMemo(() => doneLane(data.statuses), [data.statuses]);
  const edit = data.capability === "edit" || data.capability === "manage";
  const activeKey =
    lanes.find((lane) => lane.key === activeLane)?.key ?? lanes[0]?.key ?? "";

  const handlers: CardHandlers = useMemo(
    () => ({
      onOpen: (card) => onOpenItem(card.id, card.boardId),
      onDone: (card) => {
        if (finish?.optionId) writes.changeStatus(card, finish.optionId);
      },
      onSnooze: writes.snooze,
      onReschedule: (card) => setPicker({ kind: "due", card }),
      onAssign: (card) => setPicker({ kind: "assignee", card }),
      onStatus: (card) => setPicker({ kind: "status", card }),
      onComment: (card) => onOpenItem(card.id, card.boardId),
      onCopyLink: (card) => {
        onCopyItemLink?.(card.id);
        if (onCopyItemLink)
          toast.show({ message: copy.board.linkCopied, tone: "success" });
      },
    }),
    [finish?.optionId, onCopyItemLink, onOpenItem, toast, writes],
  );
  const rowProps = {
    handlers,
    capability: data.capability,
    canFinish: Boolean(finish),
    onRetry: (card: BoardCardView) => ledger.retry(card.id),
    onReload: (card: BoardCardView) => writes.reload(card.id),
  };

  const statusChoices: StatusChoice[] = useMemo(
    () =>
      data.statuses.flatMap((lane) =>
        lane.optionId
          ? [{ optionId: lane.optionId, label: lane.name, bucket: lane.bucket }]
          : [],
      ),
    [data.statuses],
  );
  const assigned = useMemo(
    () => picker?.card.assignees.map((p) => p.userId) ?? [],
    [picker],
  );
  const people: PersonChoice[] = useMemo(
    () => data.members.map((m) => ({ userId: m.userId, name: m.name })),
    [data.members],
  );

  const refresh = useCallback(async () => {
    setRefreshing(true);
    try {
      await Promise.all([data.refetch(), boards.refetch(), tree.refetch()]);
    } finally {
      setRefreshing(false);
    }
  }, [data, boards, tree]);
  const toggleFilter = (id: BoardFilterId) =>
    setFilters((list) =>
      list.includes(id) ? list.filter((x) => x !== id) : [...list, id],
    );
  const goToLane = (key: string) => {
    setActiveLane(key);
    const index = lanes.findIndex((lane) => lane.key === key);
    pager.current?.scrollTo?.({ x: index * width, animated: true });
  };
  const onPage = (event: NativeSyntheticEvent<NativeScrollEvent>) => {
    const index = Math.round(event.nativeEvent.contentOffset.x / width);
    const lane = lanes[index];
    if (lane) setActiveLane(lane.key);
  };
  const loadMore = (lane: BoardLaneView) =>
    void data.loadMoreLane(lane.optionId);
  const laneKey = (lane: BoardLaneView) => lane.optionId ?? "none";
  const pageState = (lane: BoardLaneView) => ({
    loading: data.lanePages.loading.has(laneKey(lane)),
    failed: data.lanePages.failed.has(laneKey(lane)),
  });

  const offline = data.state === "ready" && isOffline(data.error);
  const addable = useMemo(() => addableBoards(boards.data), [boards.data]);
  const canAdd = edit && addable.some((entry) => entry.id === boardId);
  const total = data.total;
  const subtitle = [spaceName, copy.board.count(total)]
    .filter(Boolean)
    .join(" · ");

  // ─── Body ────────────────────────────────────────────────────────────

  const refreshControl = (
    <RefreshControl refreshing={refreshing} onRefresh={() => void refresh()} />
  );
  const row = (card: BoardCardView) => (
    <BoardListRow
      card={card}
      write={ledger.writes[card.id]}
      onChangeStatus={(c) => setPicker({ kind: "status", card: c })}
      {...rowProps}
    />
  );

  const listEntries = lanes.flatMap((lane) => {
    const open =
      openLanes[lane.key] ?? (lane.bucket === "done" ? showDone : true);
    return [
      { kind: "head" as const, lane, open },
      ...(open
        ? sortCards(lane.cards, sort).map((card) => ({
            kind: "card" as const,
            lane,
            card,
          }))
        : []),
      ...(open && lane.hasMore ? [{ kind: "more" as const, lane }] : []),
    ];
  });

  const empty = total === 0 && lanes.every((lane) => lane.cards.length === 0);
  const filteredOut =
    !empty &&
    lanes.every((lane) => lane.cards.length === 0) &&
    mode !== "calendar";

  let body: React.ReactNode;
  if (data.state === "loading") body = <RowsSkeleton />;
  else if (data.state === "forbidden")
    body = (
      <EmptyState
        title={copy.board.forbiddenTitle}
        description={copy.board.forbiddenHint}
      />
    );
  else if (data.state === "not-found")
    body = (
      <EmptyState
        title={copy.board.notFoundTitle}
        description={copy.board.notFoundHint}
      />
    );
  else if (data.state === "error")
    body = (
      <ErrorState
        title={copy.board.errorTitle}
        description={copy.common.errorHint}
        onRetry={() => void refresh()}
        retryLabel={copy.common.retry}
      />
    );
  else if (mode === "calendar")
    body = (
      <ScrollView
        refreshControl={refreshControl}
        contentContainerStyle={{ paddingBottom: 96 + fabBottomOffset }}
      >
        <BoardCalendar
          year={month.year}
          month={month.month}
          onMonthChange={(year, m) => setMonth({ year, month: m })}
          lanes={lanes}
          selected={selectedDay}
          onSelect={setSelectedDay}
          now={now()}
          renderCard={row}
        />
      </ScrollView>
    );
  else if (empty)
    body = (
      <EmptyState
        title={copy.board.emptyTitle}
        description={copy.board.emptyHint}
        action={
          canAdd
            ? { label: copy.home.addWork, onPress: () => setSheet("quick-add") }
            : undefined
        }
      />
    );
  else if (filteredOut)
    body = (
      <EmptyState
        title={copy.board.emptyFilterTitle}
        action={{
          label: copy.board.clearFilter,
          onPress: () => setFilters([]),
        }}
      />
    );
  else if (mode === "list")
    body = (
      <FlatList
        data={listEntries}
        keyExtractor={(entry) =>
          entry.kind === "head"
            ? `h-${entry.lane.key}`
            : entry.kind === "more"
              ? `m-${entry.lane.key}`
              : entry.card.id
        }
        renderItem={({ item: entry }) =>
          entry.kind === "head" ? (
            <SectionHead
              lane={entry.lane}
              open={entry.open}
              onToggle={() =>
                setOpenLanes((current) => ({
                  ...current,
                  [entry.lane.key]: !entry.open,
                }))
              }
            />
          ) : entry.kind === "more" ? (
            <LoadMore
              lane={entry.lane}
              {...pageState(entry.lane)}
              onPress={() => loadMore(entry.lane)}
            />
          ) : (
            row(entry.card)
          )
        }
        refreshControl={refreshControl}
        contentContainerStyle={{ paddingBottom: 96 + fabBottomOffset }}
      />
    );
  else
    body = (
      <View style={{ flex: 1 }}>
        <View
          style={{
            backgroundColor: theme.colors.panel,
            borderBottomWidth: theme.borderWidth.hairline,
            borderBottomColor: theme.colors.line,
          }}
        >
          <LaneTabs
            lanes={lanes.map((lane) => ({
              key: lane.key,
              label: lane.name,
              count: lane.total,
              status: lane.bucket,
            }))}
            activeKey={activeKey}
            onChange={goToLane}
            accessibilityLabel={copy.board.lanesLabel}
          />
        </View>
        <ScrollView
          ref={pager}
          horizontal
          pagingEnabled
          showsHorizontalScrollIndicator={false}
          onMomentumScrollEnd={onPage}
          style={{ flex: 1 }}
        >
          {lanes.map((lane) => (
            <View key={lane.key} testID={`lane-${lane.key}`} style={{ width }}>
              <FlatList
                data={lane.cards}
                keyExtractor={(card) => card.id}
                ListHeaderComponent={
                  <View style={{ height: theme.spacing[3] }} />
                }
                ListEmptyComponent={
                  <Text
                    variant="body"
                    tone="muted"
                    style={{ padding: theme.spacing[4] }}
                  >
                    {copy.board.laneEmpty}
                  </Text>
                }
                ListFooterComponent={
                  <LoadMore
                    lane={lane}
                    {...pageState(lane)}
                    onPress={() => loadMore(lane)}
                  />
                }
                renderItem={({ item: card }) => (
                  <KanbanCard
                    card={card}
                    write={ledger.writes[card.id]}
                    {...rowProps}
                  />
                )}
                refreshControl={refreshControl}
                contentContainerStyle={{ paddingBottom: 96 + fabBottomOffset }}
              />
            </View>
          ))}
        </ScrollView>
      </View>
    );

  const showChips = mode === "list" && data.state === "ready";
  const ready = data.state === "ready";
  const title = data.boardTitle || (ready ? "" : " ");

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      <Bar
        backLabel={spaceName ?? copy.board.back}
        onBack={onBack}
        searching={searching}
        onToggleSearch={() => {
          if (searching) data.search.setQuery("");
          setSearching(!searching);
        }}
        onOptions={() => setSheet("options")}
      />
      {offline ? (
        <Banner
          tone="offline"
          message={`${copy.common.offlineBanner} · ${copy.common.staleSince(clockText(data.updatedAt))}`}
        />
      ) : null}
      <View
        style={{
          backgroundColor: theme.colors.panel,
          paddingHorizontal: theme.spacing[4],
          paddingTop: theme.spacing[3],
          paddingBottom: theme.spacing[3],
          gap: theme.spacing[2],
        }}
      >
        <Text variant="board-title" numberOfLines={2}>
          {title}
        </Text>
        {ready ? (
          <Text variant="metadata" tone="muted">
            {subtitle}
          </Text>
        ) : null}
        {ready ? (
          <SegmentedControl
            options={BOARD_VIEW_MODES.map((value) => ({
              value,
              label: VIEW_LABEL[value],
            }))}
            value={mode}
            onChange={setMode}
            accessibilityLabel={copy.board.viewLabel}
          />
        ) : null}
        {searching ? (
          <TextField
            label={copy.board.searchPlaceholder}
            placeholder={copy.board.searchPlaceholder}
            value={data.search.query}
            onChangeText={data.search.setQuery}
            autoFocus
            returnKeyType="search"
          />
        ) : null}
      </View>
      {showChips ? (
        <ScrollView
          horizontal
          showsHorizontalScrollIndicator={false}
          accessibilityLabel={copy.board.filtersLabel}
          style={{ flexGrow: 0 }}
          contentContainerStyle={{
            gap: theme.spacing[2],
            paddingHorizontal: theme.spacing[4],
            paddingVertical: theme.spacing[3],
          }}
        >
          {BOARD_FILTER_IDS.map((id) => (
            <Chip
              key={id}
              label={
                id === "mine"
                  ? FILTER_LABEL[id]
                  : `${FILTER_LABEL[id]} ${counts[id]}`
              }
              selected={filters.includes(id)}
              onPress={() => toggleFilter(id)}
            />
          ))}
        </ScrollView>
      ) : null}
      <View style={{ flex: 1 }}>{body}</View>
      {ready && canAdd ? (
        <Fab
          label={copy.home.addWork}
          onPress={() => setSheet("quick-add")}
          bottomOffset={fabBottomOffset}
        />
      ) : null}

      <QuickAddSheet
        visible={sheet === "quick-add"}
        onClose={() => setSheet(null)}
        boards={addable}
        defaultBoardId={boardId}
        statuses={statusChoices}
        defaultStatusId={
          mode === "kanban"
            ? (lanes.find((lane) => lane.key === activeKey)?.optionId ?? null)
            : null
        }
        now={now()}
        submitting={submitting}
        onCreate={create}
      />
      <BoardOptionsSheet
        visible={sheet === "options"}
        onClose={() => setSheet(null)}
        title={data.boardTitle}
        subtitle={`${spaceName ? `${spaceName} · ` : ""}${VIEW_LABEL[mode]} · ${copy.board.count(total)}`}
        showDone={showDone}
        onToggleDone={(next) => {
          setShowDone(next);
          setOpenLanes({});
        }}
        sort={sort}
        onNextSort={() => setSort(nextSort(sort))}
        memberCount={data.members.length}
        onCopyLink={
          onCopyBoardLink
            ? () => {
                onCopyBoardLink(boardId);
                toast.show({ message: copy.board.linkCopied, tone: "success" });
              }
            : undefined
        }
        onShare={() => setSheet("share")}
        onMembers={() => setSheet("members")}
        onOpenSettings={
          onOpenOnWeb ? () => onOpenOnWeb("settings", boardId) : undefined
        }
        onOpenAutomation={
          onOpenOnWeb ? () => onOpenOnWeb("automation", boardId) : undefined
        }
      />
      <BoardMembersSheet
        visible={sheet === "members"}
        onClose={() => setSheet(null)}
        members={data.members}
      />
      <BoardShareSheet
        visible={sheet === "share"}
        onClose={() => setSheet(null)}
        state={sharing.state}
        data={sharing.data}
        onRetry={sharing.refetch}
        onManage={
          onOpenOnWeb ? () => onOpenOnWeb("sharing", boardId) : undefined
        }
      />
      <StatusSheet
        visible={picker?.kind === "status"}
        onClose={() => setPicker(null)}
        choices={statusChoices}
        selectedId={picker?.card.laneOptionId ?? null}
        onPick={(choice) => {
          if (picker) writes.changeStatus(picker.card, choice.optionId);
        }}
      />
      <DueSheet
        visible={picker?.kind === "due"}
        onClose={() => setPicker(null)}
        value={picker?.card.dueAt ?? null}
        now={now()}
        onSubmit={(dueAt) => {
          if (picker) writes.changeDue(picker.card, dueAt);
        }}
      />
      <AssigneeSheet
        visible={picker?.kind === "assignee"}
        onClose={() => setPicker(null)}
        people={people}
        selectedIds={assigned}
        onSubmit={(next) => {
          if (picker) writes.changeAssignees(picker.card, next);
        }}
      />
    </View>
  );
}
