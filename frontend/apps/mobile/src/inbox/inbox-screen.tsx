import React, { useCallback, useMemo, useState } from "react";
import { FlatList, RefreshControl, View } from "react-native";
import {
  ActionSheet,
  Banner,
  ErrorState,
  IconButton,
  SectionHeader,
  SegmentedControl,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { useWorkHost } from "@notrelix/work-management-mobile";
import {
  InboxRowItem,
  type InboxRowHandlers,
} from "./components/inbox-row-item";
import { InboxEmpty, InboxSkeleton } from "./components/inbox-states";
import { SnoozeSheet } from "./components/snooze-sheet";
import { copy } from "./copy";
import { useBoardTitles, useInbox, useInboxUnread } from "./data/inbox-queries";
import { useInboxWrites } from "./data/use-inbox-writes";
import {
  INBOX_FILTER_IDS,
  clock,
  filterRows,
  flatten,
  toInboxRows,
  toSections,
  unreadCount,
  type InboxFilterId,
  type InboxOpenTarget,
  type InboxRow,
} from "./model/inbox-model";

export interface InboxScreenProps {
  /** Opens what a notification is about (an item, a doc, a board, a chat). */
  readonly onOpenTarget: (target: InboxOpenTarget) => void;
  /** Opens the workspace drawer, when other workspaces have unread entries. */
  readonly onOpenOtherWorkspaces?: () => void;
  /** Shown above the title (the app's root header). */
  readonly header?: React.ReactNode;
  readonly initialFilter?: InboxFilterId;
  /** Opens "Nhắc lại sau" for this entry as the screen appears (previews). */
  readonly initialSnoozeId?: string;
}

const isOffline = (error: unknown) =>
  (error as { kind?: unknown } | null)?.kind === "network";

/** "Hộp thư": filters, day sections, swipe read and snooze, mark-all-read, pull to refresh. */
export function InboxScreen({
  onOpenTarget,
  onOpenOtherWorkspaces,
  header,
  initialFilter = "all",
  initialSnoozeId,
}: InboxScreenProps): React.ReactNode {
  const theme = useTheme();
  const { now } = useWorkHost();
  const inbox = useInbox();
  const titles = useBoardTitles();
  const unread = useInboxUnread();
  const writes = useInboxWrites();
  const [filter, setFilter] = useState<InboxFilterId>(initialFilter);
  const [snoozing, setSnoozing] = useState<string | null>(
    initialSnoozeId ?? null,
  );
  const [changesFor, setChangesFor] = useState<InboxRow | null>(null);

  const rows = useMemo(
    () => toInboxRows(inbox.data?.items ?? [], titles, now()),
    [inbox.data, titles, now],
  );
  const shown = useMemo(() => filterRows(rows, filter), [rows, filter]);
  const entries = useMemo(
    () => flatten(toSections(shown, now())),
    [shown, now],
  );
  const unreadRows = unreadCount(rows);
  const snoozingRow = rows.find((row) => row.id === snoozing) ?? null;

  const handlers = useMemo<InboxRowHandlers>(
    () => ({
      onOpen: (row) => {
        void writes.markRead(row);
        onOpenTarget(row.target);
      },
      onToggleRead: (row) =>
        void (row.unread ? writes.markRead(row) : writes.markUnread(row)),
      onSnooze: (row) => setSnoozing(row.id),
      onApprove: (row) => void writes.decide(row, "approve"),
      onRequestChanges: (row) => setChangesFor(row),
    }),
    [onOpenTarget, writes],
  );
  const refresh = useCallback(() => {
    void inbox.refetch();
  }, [inbox]);

  const offline =
    inbox.isError && isOffline(inbox.error) && inbox.data !== undefined;

  const filterOptions = INBOX_FILTER_IDS.map((id) => ({
    value: id,
    label:
      id === "unread" && unreadRows > 0
        ? `${copy.filters.unread} ${unreadRows}`
        : copy.filters[id],
  }));

  let body: React.ReactNode;
  if (inbox.isPending) body = <InboxSkeleton />;
  else if (inbox.isError && inbox.data === undefined)
    body = (
      <ErrorState
        title={copy.error.title}
        description={copy.error.hint}
        onRetry={refresh}
        retryLabel={copy.error.retry}
      />
    );
  else if (shown.length === 0)
    body =
      filter === "mentions" ? (
        <InboxEmpty
          title={copy.empty.mentionsTitle}
          hint={copy.empty.mentionsHint}
          action={{
            label: copy.empty.showAll,
            onPress: () => setFilter("all"),
          }}
        />
      ) : (
        <InboxEmpty
          title={copy.empty.title}
          hint={copy.empty.hint}
          action={
            filter === "unread"
              ? { label: copy.empty.showAll, onPress: () => setFilter("all") }
              : undefined
          }
        />
      );
  else
    body = (
      <FlatList
        data={entries}
        keyExtractor={(entry) =>
          entry.kind === "section" ? `s-${entry.section.key}` : entry.row.id
        }
        renderItem={({ item: entry }) =>
          entry.kind === "section" ? (
            <SectionHeader title={entry.section.title} />
          ) : (
            <InboxRowItem
              row={entry.row}
              handlers={handlers}
              pending={writes.pending.has(entry.row.id)}
            />
          )
        }
        refreshControl={
          <RefreshControl
            refreshing={inbox.isRefetching}
            onRefresh={refresh}
            accessibilityLabel={copy.refreshing}
          />
        }
        onEndReached={() => {
          if (inbox.hasNextPage && !inbox.isFetchingNextPage)
            void inbox.fetchNextPage();
        }}
        onEndReachedThreshold={0.5}
        contentContainerStyle={{ paddingBottom: theme.spacing[8] }}
      />
    );

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.raised }}>
      {header}
      <View
        style={{
          flexDirection: "row",
          alignItems: "center",
          justifyContent: "space-between",
          paddingLeft: theme.spacing[4],
          paddingRight: theme.spacing[1],
          paddingTop: theme.spacing[1],
        }}
      >
        <Text variant="page-title">{copy.title}</Text>
        <IconButton
          icon="Check"
          accessibilityLabel={copy.markAllRead}
          disabled={unread.current === 0 && unreadRows === 0}
          onPress={() => void writes.readAll()}
        />
      </View>
      <View
        style={{
          paddingHorizontal: theme.spacing[4],
          paddingTop: theme.spacing[2],
          paddingBottom: theme.spacing[2],
        }}
      >
        <SegmentedControl
          options={filterOptions}
          value={filter}
          onChange={setFilter}
          accessibilityLabel={copy.filtersLabel}
        />
      </View>
      {offline ? (
        <Banner
          tone="offline"
          message={`${copy.offline} · ${copy.staleSince(clock(inbox.dataUpdatedAt))}`}
        />
      ) : null}
      {unread.others > 0 && onOpenOtherWorkspaces ? (
        <Banner
          tone="info"
          message={copy.otherWorkspaces(unread.others)}
          action={{ label: copy.actions.view, onPress: onOpenOtherWorkspaces }}
        />
      ) : null}
      {body}
      <SnoozeSheet
        visible={snoozingRow !== null}
        onClose={() => setSnoozing(null)}
        now={now()}
        onSubmit={(until) => {
          if (snoozingRow) void writes.snooze(snoozingRow, until);
        }}
      />
      <ActionSheet
        visible={changesFor !== null}
        onClose={() => setChangesFor(null)}
        title={copy.confirmChanges}
        actions={[
          {
            key: "request-changes",
            label: copy.actions.requestChanges,
            onPress: () => {
              if (changesFor) void writes.decide(changesFor, "reject");
            },
          },
        ]}
      />
    </View>
  );
}
