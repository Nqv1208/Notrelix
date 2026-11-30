import React, { useMemo, useState } from "react";
import {
  KeyboardAvoidingView,
  Platform,
  Pressable,
  RefreshControl,
  ScrollView,
  View,
  type NativeScrollEvent,
  type NativeSyntheticEvent,
} from "react-native";
import {
  Banner,
  Button,
  EmptyState,
  ErrorState,
  Icon,
  IconButton,
  SegmentedControl,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { CommentComposer } from "../components/comment-composer";
import {
  Attachments,
  CommentThread,
  HistoryList,
  ItemHead,
  Links,
  PropertyRows,
  SectionTitle,
} from "../components/item-parts";
import { AssigneeSheet, DueSheet, StatusSheet } from "../components/sheets";
import { clockText } from "../components/states";
import { copy } from "../copy";
import { useSpaceTree } from "../data/use-spaces";
import { useBoardEntries } from "../data/feed-queries";
import { useCommentComposer } from "../data/use-comment-composer";
import { useItem } from "../data/use-item";
import { useItemWrites } from "../data/use-item-writes";
import { useWorkHost } from "../host/work-host";

export interface ItemDetailScreenProps {
  readonly itemId: string;
  readonly onBack: () => void;
  readonly onOpenItem: (itemId: string, boardId: string) => void;
  /** Shown as a link button in the bar when the host can copy a link. */
  readonly onCopyLink?: (itemId: string) => void;
  /** Opens a picker as the screen appears (a link into "Đổi trạng thái" and the like). */
  readonly initialSheet?: "status" | "assignee" | "due";
}

/** Scroll distance after which the bar shows the key and status instead of the board. */
export const BAR_COLLAPSE_AT = 96;

function Bar({
  backLabel,
  onBack,
  center,
  onCopyLink,
}: {
  readonly backLabel: string;
  readonly onBack: () => void;
  readonly center?: {
    readonly key: string | null;
    readonly status: string | null;
  };
  readonly onCopyLink?: () => void;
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
        backgroundColor: theme.colors.canvas,
      }}
    >
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`${copy.item.back}, ${backLabel}`}
        onPress={onBack}
        hitSlop={8}
        style={{
          minHeight: theme.sizes.touchTarget,
          flexDirection: "row",
          alignItems: "center",
          maxWidth: "45%",
        }}
      >
        <Icon name="ChevronLeft" size={24} tone="accent" />
        <Text variant="body" tone="accent" numberOfLines={1}>
          {backLabel}
        </Text>
      </Pressable>
      {center ? (
        <View style={{ alignItems: "center" }}>
          <Text variant="label">{center.key ?? ""}</Text>
          <Text variant="metadata" tone="muted">
            {center.status ?? ""}
          </Text>
        </View>
      ) : null}
      <View style={{ minWidth: theme.sizes.touchTarget }}>
        {onCopyLink ? (
          <IconButton
            icon="Link"
            accessibilityLabel={copy.item.copyLink}
            onPress={onCopyLink}
          />
        ) : null}
      </View>
    </View>
  );
}

function Loading(): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityRole="progressbar"
      accessibilityLabel={copy.item.loadingLabel}
      style={{ padding: theme.spacing[4], gap: theme.spacing[4] }}
    >
      <Skeleton width="30%" height={12} />
      <Skeleton width="90%" height={28} />
      <Skeleton width="60%" height={28} />
      <View style={{ flexDirection: "row", gap: theme.spacing[2] }}>
        <Skeleton width={110} height={36} radius={18} />
        <Skeleton width={150} height={36} radius={18} />
      </View>
      <Skeleton width="100%" height={48} />
      <Skeleton width="100%" height={48} />
      <Skeleton width="100%" height={96} />
    </View>
  );
}

/**
 * "Chi tiết việc": status, assignee and due as sheets, properties, description,
 * files, links, comments and history, with every drawn state (loading, offline,
 * forbidden, not found, error) and optimistic writes.
 */
export function ItemDetailScreen({
  itemId,
  onBack,
  onOpenItem,
  onCopyLink,
  initialSheet,
}: ItemDetailScreenProps): React.ReactNode {
  const theme = useTheme();
  const { now } = useWorkHost();
  const item = useItem(itemId);
  const spaces = useSpaceTree();
  const boards = useBoardEntries();
  const writes = useItemWrites(itemId, item.refetch);
  const composer = useCommentComposer(itemId);
  const [expanded, setExpanded] = useState(false);
  const [tab, setTab] = useState<"comments" | "history">("comments");
  const [sheet, setSheet] = useState<"status" | "assignee" | "due" | null>(
    initialSheet ?? null,
  );
  const [collapsed, setCollapsed] = useState(false);

  const view = item.view;
  const spaceName = useMemo(() => {
    const spaceId = boards.data?.find((b) => b.id === view?.boardId)?.spaceId;
    return spaces.data?.find((s) => s.id === spaceId)?.name ?? null;
  }, [boards.data, spaces.data, view?.boardId]);
  const comments = item.comments.data ?? [];
  const history = item.activity.data ?? [];
  const memberNames = useMemo(
    () => item.people.map((p) => p.name),
    [item.people],
  );

  const onScroll = (event: NativeSyntheticEvent<NativeScrollEvent>) => {
    const next = event.nativeEvent.contentOffset.y > BAR_COLLAPSE_AT;
    if (next !== collapsed) setCollapsed(next);
  };

  if (item.state === "loading")
    return (
      <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
        <Bar backLabel={copy.item.back} onBack={onBack} />
        <Loading />
      </View>
    );
  if (item.state !== "ready" || !view) {
    const copyFor = {
      forbidden: {
        title: copy.item.forbiddenTitle,
        description: copy.item.forbiddenHint,
        icon: "Lock" as const,
      },
      "not-found": {
        title: copy.item.notFoundTitle,
        description: copy.item.notFoundHint,
        icon: "FileQuestion" as const,
      },
    }[item.state as "forbidden" | "not-found"];
    return (
      <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
        <Bar backLabel={copy.item.back} onBack={onBack} />
        {copyFor ? (
          <View style={{ flex: 1, justifyContent: "center" }}>
            <EmptyState
              title={copyFor.title}
              description={copyFor.description}
              icon={copyFor.icon}
              action={{ label: copy.item.back, onPress: onBack }}
            />
          </View>
        ) : (
          <ErrorState
            title={copy.item.errorTitle}
            description={copy.common.errorHint}
            onRetry={item.refetch}
            retryLabel={copy.common.retry}
          />
        )}
      </View>
    );
  }

  const write = writes.state;
  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === "ios" ? "padding" : undefined}
      style={{ flex: 1, backgroundColor: theme.colors.canvas }}
    >
      <Bar
        backLabel={view.boardTitle || copy.item.back}
        onBack={onBack}
        center={
          collapsed
            ? { key: view.key, status: view.status?.label ?? null }
            : undefined
        }
        onCopyLink={onCopyLink ? () => onCopyLink(itemId) : undefined}
      />
      {item.offline ? (
        <Banner
          tone="offline"
          message={`${copy.item.offline} · ${copy.item.offlineSince(clockText(item.updatedAt))}`}
        />
      ) : null}
      {write.status === "failed" || write.status === "conflict" ? (
        <Banner
          tone="danger"
          message={
            write.status === "conflict"
              ? copy.write.conflict
              : copy.write.failed
          }
          action={{
            label:
              write.status === "conflict"
                ? copy.actions.reload
                : copy.actions.retry,
            onPress:
              write.status === "conflict" ? writes.dismiss : writes.retry,
          }}
        />
      ) : null}
      <ScrollView
        onScroll={onScroll}
        scrollEventThrottle={64}
        keyboardShouldPersistTaps="handled"
        refreshControl={
          <RefreshControl
            refreshing={item.refreshing}
            onRefresh={item.refetch}
          />
        }
      >
        <ItemHead
          view={view}
          spaceName={spaceName}
          locked={view.archived || write.status === "pending"}
          onStatus={() => setSheet("status")}
          onAssignee={() => setSheet("assignee")}
          onDue={() => setSheet("due")}
        />
        <PropertyRows
          view={view}
          expanded={expanded}
          onToggle={() => setExpanded(!expanded)}
        />
        <SectionTitle title={copy.item.description} />
        <Text
          variant="item-prose"
          tone={view.description ? "default" : "muted"}
          style={{ paddingHorizontal: theme.spacing[4] }}
          selectable
        >
          {view.description || copy.item.noDescription}
        </Text>
        <Attachments files={item.files.data ?? []} />
        <Links
          links={item.links.data ?? []}
          onOpen={(id) => onOpenItem(id, view.boardId)}
        />
        <SectionTitle title={copy.item.activity} />
        <View
          style={{
            paddingHorizontal: theme.spacing[4],
            paddingBottom: theme.spacing[2],
          }}
        >
          <SegmentedControl
            accessibilityLabel={copy.item.activity}
            value={tab}
            onChange={setTab}
            options={[
              {
                value: "comments",
                label: `${copy.item.comments} ${comments.length}`,
              },
              { value: "history", label: copy.item.history },
            ]}
          />
        </View>
        {tab === "comments" ? (
          <CommentThread
            comments={comments}
            memberNames={memberNames}
            now={now()}
          />
        ) : (
          <HistoryList events={history} now={now()} />
        )}
        {(
          tab === "comments"
            ? item.comments.hasNextPage
            : item.activity.hasNextPage
        ) ? (
          <View style={{ padding: theme.spacing[4] }}>
            <Button
              title={copy.item.loadMore}
              variant="secondary"
              onPress={() =>
                void (tab === "comments"
                  ? item.comments.fetchNextPage()
                  : item.activity.fetchNextPage())
              }
            />
          </View>
        ) : null}
        {composer.outbox.map((c) => (
          <Text
            key={c.key}
            variant="body"
            tone="muted"
            style={{ padding: theme.spacing[4] }}
          >
            {c.body}
          </Text>
        ))}
      </ScrollView>
      {view.archived ? null : (
        <CommentComposer
          people={item.people}
          outbox={composer.outbox}
          onSend={composer.send}
          onRetry={composer.retry}
        />
      )}
      <StatusSheet
        visible={sheet === "status"}
        onClose={() => setSheet(null)}
        choices={item.statuses}
        selectedId={view.status?.optionId ?? null}
        onPick={(choice) => void writes.run({ field: "status", choice })}
      />
      <AssigneeSheet
        visible={sheet === "assignee"}
        onClose={() => setSheet(null)}
        people={item.people}
        selectedIds={view.assignees.map((a) => a.userId)}
        onSubmit={(people) => void writes.run({ field: "assignee", people })}
      />
      <DueSheet
        visible={sheet === "due"}
        onClose={() => setSheet(null)}
        value={view.dueAt}
        now={now()}
        onSubmit={(dueAt) => void writes.run({ field: "due", dueAt })}
      />
    </KeyboardAvoidingView>
  );
}
