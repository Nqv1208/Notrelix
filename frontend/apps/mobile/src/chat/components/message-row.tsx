import React from "react";
import { Pressable, View } from "react-native";
import type { ChatMessage, PendingMessage } from "@notrelix/features-chat/core";
import {
  Icon,
  Text,
  accessibilityActionsFor,
  hapticMenu,
  useTheme,
  type MenuAction,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import {
  contentSegments,
  displayText,
  pendingStatus,
} from "../model/timeline-model";
import { agoText, clockText } from "../model/time";
import { ChatAvatar } from "./chat-avatar";
import { ReactionChips } from "./reaction-chips";

export const AVATAR = 36;
const GUTTER = 12;

function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/** The text of a message with its mentions in the accent colour; a message that mentions the viewer is tinted. */
function Content({
  message,
  viewerId,
}: {
  readonly message: ChatMessage;
  readonly viewerId: string;
}): React.ReactNode {
  const theme = useTheme();
  const { segments, mentionsMe } = contentSegments(message, viewerId);
  const gone = message.deleted;
  return (
    <View
      style={
        mentionsMe
          ? {
              backgroundColor: theme.colors.accentSoft,
              borderRadius: theme.radius.md,
              paddingHorizontal: theme.spacing[2],
              marginLeft: -theme.spacing[2],
            }
          : undefined
      }
    >
      <Text
        variant="prose"
        tone={gone ? "muted" : "default"}
        style={{ lineHeight: 22, fontStyle: gone ? "italic" : "normal" }}
      >
        {segments.map((segment, index) =>
          segment.type === "mention" ? (
            <Text
              key={index}
              variant="prose"
              tone="accent"
              style={{
                lineHeight: 22,
                fontFamily: theme.text.subheading.fontFamily,
              }}
            >
              {segment.text}
            </Text>
          ) : (
            segment.text
          ),
        )}
        {message.edited && !gone ? (
          <Text
            variant="metadata"
            tone="meta"
          >{` (${copy.message.edited})`}</Text>
        ) : null}
      </Text>
    </View>
  );
}

function Attachments({
  message,
}: {
  readonly message: ChatMessage;
}): React.ReactNode {
  const theme = useTheme();
  if (!message.attachments?.length || message.deleted) return null;
  return (
    <View style={{ gap: theme.spacing[2], marginTop: theme.spacing[2] }}>
      {message.attachments.map((file) => (
        <View
          key={file.id}
          accessible
          accessibilityLabel={copy.message.attachment(file.fileName)}
          style={{
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[3],
            padding: theme.spacing[3],
            borderRadius: theme.radius.lg,
            borderWidth: theme.borderWidth.control,
            borderColor: theme.colors.line,
            backgroundColor: theme.colors.panel,
          }}
        >
          <View
            style={{
              width: 40,
              height: 40,
              borderRadius: theme.radius.md,
              alignItems: "center",
              justifyContent: "center",
              backgroundColor: theme.colors.successSoft,
            }}
          >
            <Icon
              name="FileText"
              size={20}
              color={theme.colors.onSuccessSoft}
            />
          </View>
          <View style={{ flex: 1 }}>
            <Text variant="subheading" numberOfLines={1}>
              {file.fileName}
            </Text>
            <Text variant="metadata" tone="muted">
              {formatSize(file.sizeBytes)}
            </Text>
          </View>
        </View>
      ))}
    </View>
  );
}

export interface MessageRowProps {
  readonly message: ChatMessage;
  readonly viewerId: string;
  readonly authorName: string;
  readonly now: number;
  /** True when the row above is the same author within a few minutes (no avatar, no name). */
  readonly continued: boolean;
  /** The "3 trả lời" line under a thread root; off inside the thread itself. */
  readonly showThreadSummary: boolean;
  /** The long-press menu entries (also the screen reader's actions); empty opens nothing. */
  readonly actions: readonly MenuAction[];
  readonly onOpenMenu: (message: ChatMessage) => void;
  readonly onOpenThread: (message: ChatMessage) => void;
  readonly onToggleReaction: (message: ChatMessage, emoji: string) => void;
}

/** One stored message: avatar and name on the first of a group, then the text, files, thread line and reactions. */
export function MessageRow({
  message,
  viewerId,
  authorName,
  now,
  continued,
  showThreadSummary,
  actions,
  onOpenMenu,
  onOpenThread,
  onToggleReaction,
}: MessageRowProps): React.ReactNode {
  const theme = useTheme();
  if (message.kind === "system") {
    return (
      <View style={{ alignItems: "center", paddingVertical: theme.spacing[2] }}>
        <Text variant="caption" tone="muted">
          {displayText(message)}
        </Text>
      </View>
    );
  }
  const time = clockText(message.createdAt);
  const replies = message.threadReplyCount ?? 0;
  const menuAvailable = actions.length > 0;
  return (
    <View
      style={{
        flexDirection: "row",
        gap: GUTTER,
        paddingHorizontal: theme.spacing[4],
        paddingTop: continued ? 2 : theme.spacing[3],
      }}
    >
      <View style={{ width: AVATAR }}>
        {continued ? null : <ChatAvatar name={authorName} size={AVATAR} />}
      </View>
      <View style={{ flex: 1 }}>
        <Pressable
          accessibilityLabel={`${authorName}, ${time}. ${displayText(message)}`}
          accessibilityHint={
            menuAvailable ? "Nhấn giữ để mở thao tác" : undefined
          }
          onLongPress={
            menuAvailable
              ? () => {
                  hapticMenu();
                  onOpenMenu(message);
                }
              : undefined
          }
          delayLongPress={350}
          {...(menuAvailable ? accessibilityActionsFor(actions) : {})}
        >
          {continued ? null : (
            <View
              style={{
                flexDirection: "row",
                alignItems: "baseline",
                gap: theme.spacing[2],
              }}
            >
              <Text
                variant="subheading"
                numberOfLines={1}
                style={{ flexShrink: 1 }}
              >
                {authorName}
              </Text>
              <Text variant="metadata" tone="muted">
                {time}
              </Text>
            </View>
          )}
          <Content message={message} viewerId={viewerId} />
        </Pressable>
        <Attachments message={message} />
        {showThreadSummary && replies > 0 && !message.deleted ? (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={copy.message.openThread(replies)}
            onPress={() => onOpenThread(message)}
            hitSlop={{ top: 8, bottom: 8 }}
            style={{
              minHeight: theme.sizes.touchTarget,
              flexDirection: "row",
              alignItems: "center",
              gap: theme.spacing[2],
            }}
          >
            <Text variant="label" tone="accent">
              {copy.message.replies(replies)}
            </Text>
            {message.threadLastReplyAt ? (
              <Text
                variant="metadata"
                tone="muted"
                numberOfLines={1}
                style={{ flexShrink: 1 }}
              >
                {copy.message.latestReply(
                  agoText(message.threadLastReplyAt, now),
                )}
              </Text>
            ) : null}
            <Icon name="ChevronRight" size={16} tone="muted" />
          </Pressable>
        ) : null}
        {message.deleted ? null : (
          <ReactionChips
            reactions={message.reactions}
            onToggle={(emoji) => onToggleReaction(message, emoji)}
          />
        )}
      </View>
    </View>
  );
}

export interface PendingRowProps {
  readonly pending: PendingMessage;
  readonly viewerName: string;
  readonly continued: boolean;
  readonly onRetry: (pending: PendingMessage) => void;
  readonly onDiscard: (pending: PendingMessage) => void;
}

/** A send on its way, or one that failed with Retry and Delete: it is the viewer's own and sits at the end. */
export function PendingRow({
  pending,
  viewerName,
  continued,
  onRetry,
  onDiscard,
}: PendingRowProps): React.ReactNode {
  const theme = useTheme();
  const status = pendingStatus(pending);
  return (
    <View
      style={{
        flexDirection: "row",
        gap: GUTTER,
        paddingHorizontal: theme.spacing[4],
        paddingTop: continued ? 2 : theme.spacing[3],
      }}
    >
      <View style={{ width: AVATAR }}>
        {continued ? null : <ChatAvatar name={viewerName} size={AVATAR} />}
      </View>
      <View style={{ flex: 1 }}>
        {continued ? null : (
          <View
            style={{
              flexDirection: "row",
              alignItems: "baseline",
              gap: theme.spacing[2],
            }}
          >
            <Text variant="subheading">{viewerName}</Text>
            <Text variant="metadata" tone="muted">
              {clockText(pending.createdAt)}
            </Text>
          </View>
        )}
        <View style={{ opacity: status.failed ? 1 : 0.6 }}>
          <Text variant="prose" style={{ lineHeight: 22 }}>
            {pending.content}
          </Text>
        </View>
        <View
          accessibilityLiveRegion="polite"
          style={{
            flexDirection: "row",
            alignItems: "center",
            flexWrap: "wrap",
            gap: theme.spacing[3],
          }}
        >
          <Text variant="metadata" tone={status.failed ? "danger" : "muted"}>
            {status.note}
          </Text>
          {status.retryable ? (
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={copy.message.retry}
              onPress={() => onRetry(pending)}
              style={{
                minHeight: theme.sizes.touchTarget,
                justifyContent: "center",
              }}
            >
              <Text variant="label" tone="accent">
                {copy.message.retry}
              </Text>
            </Pressable>
          ) : null}
          {status.failed ? (
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={copy.message.discard}
              onPress={() => onDiscard(pending)}
              style={{
                minHeight: theme.sizes.touchTarget,
                justifyContent: "center",
              }}
            >
              <Text variant="label" tone="danger">
                {copy.message.discard}
              </Text>
            </Pressable>
          ) : null}
        </View>
      </View>
    </View>
  );
}
