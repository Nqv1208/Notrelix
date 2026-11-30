import React, { useCallback, useMemo, useState } from "react";
import { FlatList, RefreshControl, ScrollView, View } from "react-native";
import {
  Banner,
  Chip,
  EmptyState,
  ErrorState,
  Fab,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { RowsSkeleton, SectionLabel, clockText } from "../components/states";
import { DueSheet } from "../components/sheets";
import { QuickAddSheet, addableBoards } from "../components/quick-add-sheet";
import { WorkRowItem } from "../components/work-row-item";
import { copy } from "../copy";
import {
  useBoardEntries,
  useBoardNames,
  useMyWork,
} from "../data/feed-queries";
import { useCreateItem } from "../data/use-create-item";
import { useRowWrites } from "../data/use-row-writes";
import { useWorkHost } from "../host/work-host";
import {
  MY_WORK_FILTER_IDS,
  filterCounts,
  toSections,
  toWorkRows,
  type MyWorkFilterId,
  type WorkRow,
  type WorkSection,
} from "../model/my-work-model";
import { isOffline } from "../model/row-writes";

export interface MyWorkScreenProps {
  readonly onOpenItem: (itemId: string, boardId: string) => void;
  /** Shown above the title (the app's root header). */
  readonly header?: React.ReactNode;
  /** Distance of the "Thêm công việc" button above the screen's bottom edge (the tab bar). */
  readonly fabBottomOffset?: number;
  /** Opens "Công việc mới" as the screen appears. */
  readonly initialQuickAdd?: boolean;
}

type ListEntry =
  | { readonly kind: "section"; readonly section: WorkSection }
  | { readonly kind: "row"; readonly row: WorkRow };

const FILTER_LABEL: Record<MyWorkFilterId, string> = {
  all: copy.myWork.all,
  doing: copy.myWork.doing,
  review: copy.myWork.review,
  urgent: copy.myWork.urgent,
};

export function flatten(sections: readonly WorkSection[]): ListEntry[] {
  return sections.flatMap((section) => [
    { kind: "section" as const, section },
    ...section.rows.map((row) => ({ kind: "row" as const, row })),
  ]);
}

/** "Việc của tôi": filters, due sections, swipe and long-press actions, quick add. */
export function MyWorkScreen({
  onOpenItem,
  header,
  fabBottomOffset = 0,
  initialQuickAdd = false,
}: MyWorkScreenProps): React.ReactNode {
  const theme = useTheme();
  const { now } = useWorkHost();
  const feed = useMyWork();
  const boards = useBoardEntries();
  const names = useBoardNames(boards.data);
  const writes = useRowWrites();
  const { create, submitting } = useCreateItem();
  const [filter, setFilter] = useState<MyWorkFilterId>("all");
  const [adding, setAdding] = useState(initialQuickAdd);
  const [rescheduling, setRescheduling] = useState<WorkRow | null>(null);

  const rows = useMemo(
    () => toWorkRows(feed.data, names, now()),
    [feed.data, names, now],
  );
  const counts = useMemo(() => filterCounts(rows), [rows]);
  const entries = useMemo(
    () => flatten(toSections(rows, filter)),
    [rows, filter],
  );
  const handlers = useMemo(
    () => ({
      onOpen: (row: WorkRow) => onOpenItem(row.id, row.boardId),
      onDone: (row: WorkRow) => void writes.done(row),
      onSnooze: (row: WorkRow) => void writes.snooze(row),
      onReschedule: (row: WorkRow) => setRescheduling(row),
    }),
    [onOpenItem, writes.done, writes.snooze],
  );
  const refresh = useCallback(() => {
    void feed.refetch();
  }, [feed]);

  const offline =
    feed.isError && isOffline(feed.error) && feed.data !== undefined;
  const addable = useMemo(() => addableBoards(boards.data), [boards.data]);

  const title = (
    <View
      style={{
        paddingHorizontal: theme.spacing[4],
        paddingTop: theme.spacing[2],
      }}
    >
      <Text variant="page-title">{copy.myWork.title}</Text>
    </View>
  );
  const filters = (
    <ScrollView
      horizontal
      showsHorizontalScrollIndicator={false}
      accessibilityLabel={copy.myWork.filtersLabel}
      style={{ flexGrow: 0 }}
      contentContainerStyle={{
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[3],
      }}
    >
      {MY_WORK_FILTER_IDS.map((id) => (
        <Chip
          key={id}
          label={`${FILTER_LABEL[id]} ${counts[id]}`}
          selected={filter === id}
          onPress={() => setFilter(id)}
        />
      ))}
    </ScrollView>
  );

  let body: React.ReactNode;
  if (feed.isPending) body = <RowsSkeleton />;
  else if (feed.isError && feed.data === undefined)
    body = (
      <ErrorState
        title={copy.common.errorTitle}
        description={copy.common.errorHint}
        onRetry={refresh}
        retryLabel={copy.common.retry}
      />
    );
  else if (rows.length === 0)
    body = (
      <EmptyState
        title={copy.myWork.emptyTitle}
        description={copy.myWork.emptyHint}
        action={{ label: copy.home.addWork, onPress: () => setAdding(true) }}
      />
    );
  else if (entries.length === 0)
    body = (
      <EmptyState
        title={copy.myWork.emptyFilterTitle}
        action={{
          label: copy.myWork.clearFilter,
          onPress: () => setFilter("all"),
        }}
      />
    );
  else
    body = (
      <FlatList
        data={entries}
        keyExtractor={(entry) =>
          entry.kind === "section" ? `s-${entry.section.window}` : entry.row.id
        }
        renderItem={({ item: entry }) =>
          entry.kind === "section" ? (
            <SectionLabel
              title={copy.myWork.sections[entry.section.window]}
              count={entry.section.rows.length}
              tone={entry.section.window === "overdue" ? "danger" : "muted"}
            />
          ) : (
            <WorkRowItem
              row={entry.row}
              handlers={handlers}
              write={writes.ledger[entry.row.id]}
              onRetry={(row) => void writes.retry(row)}
              onReload={(row) => void writes.reload(row)}
            />
          )
        }
        refreshControl={
          <RefreshControl refreshing={feed.isRefetching} onRefresh={refresh} />
        }
        contentContainerStyle={{ paddingBottom: 96 + fabBottomOffset }}
      />
    );

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      {header}
      {title}
      {offline ? (
        <Banner
          tone="offline"
          message={`${copy.common.offlineBanner} · ${copy.common.staleSince(clockText(feed.dataUpdatedAt))}`}
        />
      ) : null}
      {filters}
      {body}
      <Fab
        label={copy.home.addWork}
        onPress={() => setAdding(true)}
        bottomOffset={fabBottomOffset}
      />
      <QuickAddSheet
        visible={adding}
        onClose={() => setAdding(false)}
        boards={addable}
        defaultBoardId={rows[0]?.boardId ?? null}
        now={now()}
        submitting={submitting}
        onCreate={create}
      />
      <DueSheet
        visible={rescheduling !== null}
        onClose={() => setRescheduling(null)}
        value={rescheduling?.dueAt ?? null}
        now={now()}
        onSubmit={(dueAt) => {
          if (rescheduling)
            void writes.run(rescheduling, { type: "due", dueAt });
        }}
      />
    </View>
  );
}
