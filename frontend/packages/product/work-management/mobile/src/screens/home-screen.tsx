import React, { useCallback, useMemo, useState } from "react";
import { Pressable, RefreshControl, ScrollView, View } from "react-native";
import {
  Avatar,
  Banner,
  Button,
  EmptyState,
  ErrorState,
  Fab,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { DueSheet } from "../components/sheets";
import { QuickAddSheet, addableBoards } from "../components/quick-add-sheet";
import { RowsSkeleton, SectionLabel, clockText } from "../components/states";
import { WorkRowItem } from "../components/work-row-item";
import { copy } from "../copy";
import {
  useBoardEntries,
  useBoardNames,
  useHomeFeed,
  useMyWork,
} from "../data/feed-queries";
import { useCreateItem } from "../data/use-create-item";
import { useRowWrites } from "../data/use-row-writes";
import { useWorkHost } from "../host/work-host";
import { agoText, dateLine, givenName, greetingFor } from "../model/format";
import { toWorkRows, type WorkRow } from "../model/my-work-model";
import { isOffline } from "../model/row-writes";

export interface HomeScreenProps {
  readonly onOpenItem: (itemId: string, boardId: string) => void;
  /** "Xem tất cả" and the attention cards. */
  readonly onOpenMyWork: () => void;
  readonly onOpenBoard: (boardId: string) => void;
  readonly onOpenSpaces: () => void;
  readonly header?: React.ReactNode;
  readonly fabBottomOffset?: number;
}

/** Rows of "Hôm nay" shown on Home. */
export const HOME_TODAY_LIMIT = 5;

function AttentionCard({
  count,
  label,
  tone,
  onPress,
}: {
  readonly count: number;
  readonly label: string;
  readonly tone: "danger" | "default";
  readonly onPress: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${label}, ${count}`}
      onPress={onPress}
      style={({ pressed }) => ({
        flex: 1,
        minHeight: 96,
        padding: theme.spacing[3],
        gap: theme.spacing[1],
        justifyContent: "flex-end",
        borderRadius: theme.radius.xl,
        borderWidth: theme.borderWidth.hairline,
        borderColor: theme.colors.line,
        backgroundColor: pressed ? theme.colors.hover : theme.colors.raised,
      })}
    >
      <Text variant="display" tone={count > 0 ? tone : "default"}>
        {count}
      </Text>
      <Text variant="metadata" tone="muted" numberOfLines={1}>
        {label}
      </Text>
    </Pressable>
  );
}

/** "Trang chủ": what needs the member today and who is waiting for an answer. */
export function HomeScreen({
  onOpenItem,
  onOpenMyWork,
  onOpenBoard,
  onOpenSpaces,
  header,
  fabBottomOffset = 0,
}: HomeScreenProps): React.ReactNode {
  const theme = useTheme();
  const { now, viewer } = useWorkHost();
  const feed = useMyWork();
  const home = useHomeFeed();
  const boards = useBoardEntries();
  const names = useBoardNames(boards.data);
  const writes = useRowWrites();
  const { create, submitting } = useCreateItem();
  const [adding, setAdding] = useState(false);
  const [rescheduling, setRescheduling] = useState<WorkRow | null>(null);

  const rows = useMemo(
    () => toWorkRows(feed.data, names, now()),
    [feed.data, names, now],
  );
  const overdue = rows.filter((r) => r.window === "overdue").length;
  const today = rows.filter((r) => r.window === "today");
  const replies = home.data?.replies ?? [];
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
    void home.refetch();
    void boards.refetch();
  }, [feed, home, boards]);
  const offline =
    feed.isError && isOffline(feed.error) && feed.data !== undefined;
  const addable = useMemo(() => addableBoards(boards.data), [boards.data]);
  const recentBoards = (boards.data ?? [])
    .filter((b) => !b.archived)
    .slice(0, 4);

  let content: React.ReactNode;
  if (feed.isPending) content = <RowsSkeleton />;
  else if (feed.isError && feed.data === undefined)
    content = (
      <ErrorState
        title={copy.common.errorTitle}
        description={copy.common.errorHint}
        onRetry={refresh}
        retryLabel={copy.common.retry}
      />
    );
  else
    content = (
      <>
        <View
          style={{
            flexDirection: "row",
            gap: theme.spacing[3],
            paddingHorizontal: theme.spacing[4],
            paddingTop: theme.spacing[4],
          }}
        >
          <AttentionCard
            count={overdue}
            label={copy.home.overdue}
            tone="danger"
            onPress={onOpenMyWork}
          />
          <AttentionCard
            count={today.length}
            label={copy.home.today}
            tone="default"
            onPress={onOpenMyWork}
          />
          <AttentionCard
            count={replies.length}
            label={copy.home.needReply}
            tone="default"
            onPress={onOpenMyWork}
          />
        </View>

        <SectionHeaderWithAction
          title={copy.home.today}
          count={today.length}
          actionLabel={copy.home.seeAll}
          onAction={onOpenMyWork}
        />
        {today.length === 0 ? (
          <EmptyState
            title={copy.home.emptyTodayTitle}
            description={copy.home.emptyTodayHint}
          />
        ) : (
          <View
            style={{
              marginHorizontal: theme.spacing[4],
              borderRadius: theme.radius.xl,
              borderWidth: theme.borderWidth.hairline,
              borderColor: theme.colors.line,
              backgroundColor: theme.colors.raised,
              overflow: "hidden",
            }}
          >
            {today.slice(0, HOME_TODAY_LIMIT).map((row) => (
              <WorkRowItem
                key={row.id}
                row={row}
                raised
                handlers={handlers}
                write={writes.ledger[row.id]}
                onRetry={(r) => void writes.retry(r)}
                onReload={(r) => void writes.reload(r)}
              />
            ))}
          </View>
        )}

        {replies.length > 0 ? (
          <>
            <SectionLabel title={copy.home.needYou} count={replies.length} />
            <View
              style={{
                marginHorizontal: theme.spacing[4],
                borderRadius: theme.radius.xl,
                borderWidth: theme.borderWidth.hairline,
                borderColor: theme.colors.line,
                backgroundColor: theme.colors.raised,
                overflow: "hidden",
              }}
            >
              {replies.map((reply) => {
                const sentence =
                  reply.kind === "approval"
                    ? copy.home.sentApproval(reply.actor.name)
                    : copy.home.mentioned(reply.actor.name);
                const target = reply.target;
                const open = () =>
                  target.boardId && onOpenItem(target.id, target.boardId);
                return (
                  <Pressable
                    key={reply.id}
                    accessibilityRole="button"
                    accessibilityLabel={`${sentence} ${target.title ?? ""}`}
                    onPress={open}
                    style={({ pressed }) => ({
                      flexDirection: "row",
                      alignItems: "center",
                      gap: theme.spacing[3],
                      padding: theme.spacing[3],
                      backgroundColor: pressed
                        ? theme.colors.hover
                        : "transparent",
                    })}
                  >
                    <Avatar name={reply.actor.name} size={40} />
                    <View style={{ flex: 1, gap: 2 }}>
                      <Text variant="body" numberOfLines={2}>
                        {sentence} “{target.title ?? ""}”
                      </Text>
                      <Text variant="metadata" tone="meta">
                        {[agoText(reply.createdAt, now()), target.key]
                          .filter(Boolean)
                          .join(" · ")}
                      </Text>
                    </View>
                    {reply.kind === "approval" ? (
                      <Button title={copy.home.approve} onPress={open} />
                    ) : null}
                  </Pressable>
                );
              })}
            </View>
          </>
        ) : null}

        {recentBoards.length > 0 ? (
          <>
            <SectionHeaderWithAction
              title={copy.home.recentBoards}
              actionLabel={copy.home.spaces}
              onAction={onOpenSpaces}
            />
            <View
              style={{
                flexDirection: "row",
                flexWrap: "wrap",
                gap: theme.spacing[3],
                paddingHorizontal: theme.spacing[4],
              }}
            >
              {recentBoards.map((board) => (
                <Pressable
                  key={board.id}
                  accessibilityRole="button"
                  accessibilityLabel={board.title}
                  onPress={() => onOpenBoard(board.id)}
                  style={({ pressed }) => ({
                    width: "47%",
                    minHeight: 64,
                    justifyContent: "center",
                    padding: theme.spacing[3],
                    borderRadius: theme.radius.xl,
                    borderWidth: theme.borderWidth.hairline,
                    borderColor: theme.colors.line,
                    backgroundColor: pressed
                      ? theme.colors.hover
                      : theme.colors.raised,
                  })}
                >
                  <Text variant="subheading" numberOfLines={2}>
                    {board.title}
                  </Text>
                </Pressable>
              ))}
            </View>
          </>
        ) : null}
      </>
    );

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      {header}
      {offline ? (
        <Banner
          tone="offline"
          message={`${copy.common.offlineBanner} · ${copy.common.staleSince(clockText(feed.dataUpdatedAt))}`}
        />
      ) : null}
      <ScrollView
        refreshControl={
          <RefreshControl refreshing={feed.isRefetching} onRefresh={refresh} />
        }
        contentContainerStyle={{ paddingBottom: 96 + fabBottomOffset }}
      >
        <View
          style={{
            paddingHorizontal: theme.spacing[4],
            paddingTop: theme.spacing[2],
            gap: 2,
          }}
        >
          <Text variant="page-title">
            {`${greetingFor(now())}, ${givenName(viewer.name)}`}
          </Text>
          <Text variant="body" tone="muted">
            {dateLine(now())}
          </Text>
        </View>
        {content}
      </ScrollView>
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

function SectionHeaderWithAction({
  title,
  count,
  actionLabel,
  onAction,
}: {
  readonly title: string;
  readonly count?: number;
  readonly actionLabel: string;
  readonly onAction: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
      }}
    >
      <SectionLabel title={title} count={count} />
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`${actionLabel} ${title}`}
        hitSlop={12}
        onPress={onAction}
        style={{
          paddingHorizontal: theme.spacing[4],
          paddingTop: theme.spacing[3],
        }}
      >
        <Text variant="label" tone="accent">
          {actionLabel}
        </Text>
      </Pressable>
    </View>
  );
}
