import React from "react";
import { Pressable, View } from "react-native";
import {
  Avatar,
  ErrorState,
  Pill,
  Sheet,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import type { PageComment } from "@notrelix/docs-core";
import {
  timeAgoVi,
  type CommentThread,
  type TocEntry,
  type TreeRow,
} from "../model/reader-model";
import { READER_COPY as copy } from "../render/doc-reader-copy";

export function TocSheet({
  visible,
  entries,
  onClose,
  onPick,
}: {
  readonly visible: boolean;
  readonly entries: readonly TocEntry[];
  readonly onClose: () => void;
  readonly onPick: (id: string) => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Sheet
      visible={visible}
      onClose={onClose}
      title={copy.toc}
      closeLabel={copy.close}
    >
      {entries.length === 0 ? (
        <Text variant="body" tone="muted" style={{ padding: theme.spacing[4] }}>
          {copy.tocEmpty}
        </Text>
      ) : (
        entries.map((entry) => (
          <Pressable
            key={entry.id}
            accessibilityRole="button"
            accessibilityLabel={entry.text}
            onPress={() => {
              onClose();
              onPick(entry.id);
            }}
            style={({ pressed }) => ({
              minHeight: theme.sizes.touchTarget + 4,
              justifyContent: "center",
              paddingVertical: theme.spacing[2],
              paddingRight: theme.spacing[4],
              paddingLeft:
                theme.spacing[4] + (entry.level - 1) * theme.spacing[4],
              backgroundColor: pressed ? theme.colors.hover : "transparent",
            })}
          >
            <Text
              variant={entry.level === 1 ? "subheading" : "body"}
              numberOfLines={2}
            >
              {entry.text}
            </Text>
          </Pressable>
        ))
      )}
    </Sheet>
  );
}

export function TreeSheet({
  visible,
  rows,
  loading,
  failed,
  onRetry,
  onClose,
  onPick,
}: {
  readonly visible: boolean;
  readonly rows: readonly TreeRow[];
  readonly loading: boolean;
  readonly failed: boolean;
  readonly onRetry: () => void;
  readonly onClose: () => void;
  readonly onPick: (id: string) => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Sheet
      visible={visible}
      onClose={onClose}
      title={copy.tree}
      closeLabel={copy.close}
    >
      {loading ? (
        <View style={{ padding: theme.spacing[4], gap: theme.spacing[3] }}>
          <Skeleton height={20} />
          <Skeleton height={20} width="70%" />
          <Skeleton height={20} width="80%" />
        </View>
      ) : failed ? (
        <ErrorState title={copy.commentsError} onRetry={onRetry} />
      ) : rows.length <= 1 ? (
        <Text variant="body" tone="muted" style={{ padding: theme.spacing[4] }}>
          {copy.treeEmpty}
        </Text>
      ) : (
        rows.map((row) => (
          <Pressable
            key={row.id}
            accessibilityRole="button"
            accessibilityLabel={row.title}
            accessibilityState={{ selected: row.current }}
            onPress={() => {
              onClose();
              if (!row.current) onPick(row.id);
            }}
            style={({ pressed }) => ({
              minHeight: theme.sizes.touchTarget + 4,
              justifyContent: "center",
              paddingRight: theme.spacing[4],
              paddingLeft: theme.spacing[4] + row.depth * theme.spacing[5],
              backgroundColor: row.current
                ? theme.colors.accentSoft
                : pressed
                  ? theme.colors.hover
                  : "transparent",
            })}
          >
            <Text
              variant={row.depth === 0 ? "subheading" : "body"}
              tone={row.current ? "accent" : "default"}
              numberOfLines={2}
            >
              {row.title}
            </Text>
          </Pressable>
        ))
      )}
    </Sheet>
  );
}

function CommentItem({
  comment,
  author,
  now,
  nested,
}: {
  readonly comment: PageComment;
  readonly author: string;
  readonly now: number;
  readonly nested?: boolean;
}): React.ReactNode {
  const theme = useTheme();
  const reactions = comment.reactions ?? [];
  return (
    <View
      accessible
      accessibilityLabel={`${author}, ${timeAgoVi(comment.createdAt, now)}. ${comment.body}`}
      style={{
        flexDirection: "row",
        gap: theme.spacing[3],
        paddingVertical: theme.spacing[2],
        paddingLeft: nested ? theme.spacing[8] : 0,
      }}
    >
      <Avatar name={author} size={32} />
      <View style={{ flex: 1, gap: 2 }}>
        <View
          style={{
            flexDirection: "row",
            gap: theme.spacing[2],
            alignItems: "baseline",
          }}
        >
          <Text
            variant="subheading"
            numberOfLines={1}
            style={{ flexShrink: 1 }}
          >
            {author}
          </Text>
          <Text variant="metadata" tone="muted">
            {timeAgoVi(comment.createdAt, now)}
          </Text>
        </View>
        <Text variant="body">{comment.body}</Text>
        {comment.resolved && !nested ? (
          <View
            style={{ alignSelf: "flex-start", marginTop: theme.spacing[1] }}
          >
            <Pill label={copy.commentsResolved} tone="success" />
          </View>
        ) : null}
        {reactions.length ? (
          <View
            style={{
              flexDirection: "row",
              flexWrap: "wrap",
              gap: theme.spacing[2],
              marginTop: theme.spacing[1],
            }}
          >
            {reactions.map((reaction) => (
              <View
                key={reaction.emoji}
                style={{
                  flexDirection: "row",
                  gap: theme.spacing[1],
                  paddingHorizontal: theme.spacing[2],
                  height: 28,
                  alignItems: "center",
                  borderRadius: theme.radius.full,
                  backgroundColor: reaction.reactedByMe
                    ? theme.colors.accentSoft
                    : theme.colors.subtle,
                }}
              >
                <Text variant="metadata">{reaction.emoji}</Text>
                <Text variant="metadata" tone="muted">
                  {reaction.count}
                </Text>
              </View>
            ))}
          </View>
        ) : null}
      </View>
    </View>
  );
}

export function CommentsSheet({
  visible,
  state,
  threads,
  now,
  onRetry,
  onClose,
}: {
  readonly visible: boolean;
  readonly state: "loading" | "error" | "ready";
  readonly threads: readonly CommentThread[];
  readonly now: number;
  readonly onRetry: () => void;
  readonly onClose: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Sheet
      visible={visible}
      onClose={onClose}
      title={copy.comments}
      closeLabel={copy.close}
    >
      <View
        style={{
          paddingHorizontal: theme.spacing[4],
          paddingBottom: theme.spacing[3],
        }}
      >
        {state === "loading" ? (
          <View
            style={{ gap: theme.spacing[3], paddingVertical: theme.spacing[3] }}
          >
            <Skeleton height={40} />
            <Skeleton height={40} />
          </View>
        ) : state === "error" ? (
          <ErrorState title={copy.commentsError} onRetry={onRetry} />
        ) : threads.length === 0 ? (
          <Text
            variant="body"
            tone="muted"
            style={{ paddingVertical: theme.spacing[3] }}
          >
            {copy.commentsEmpty}
          </Text>
        ) : (
          threads.map((thread) => (
            <View key={thread.comment.id}>
              <CommentItem
                comment={thread.comment}
                author={thread.author}
                now={now}
              />
              {thread.replies.map((reply) => (
                <CommentItem
                  key={reply.comment.id}
                  comment={reply.comment}
                  author={reply.author}
                  now={now}
                  nested
                />
              ))}
            </View>
          ))
        )}
        <Text
          variant="metadata"
          tone="meta"
          style={{ marginTop: theme.spacing[2] }}
        >
          {copy.commentsReadOnly}
        </Text>
      </View>
    </Sheet>
  );
}
