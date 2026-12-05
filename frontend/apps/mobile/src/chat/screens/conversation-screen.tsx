import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import {
  KeyboardAvoidingView,
  Platform,
  RefreshControl,
  View,
  type NativeScrollEvent,
  type NativeSyntheticEvent,
} from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { FlashList, type FlashListRef } from "@shopify/flash-list";
import {
  conversationTitle,
  type ChatMessage,
  type ChatRow,
} from "@notrelix/features-chat/core";
import {
  useChatEphemeral,
  useTypingPeople,
  useTypingSignal,
} from "@notrelix/features-chat/state";
import {
  Banner,
  EmptyState,
  ErrorState,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { CallBanner } from "../components/call-banner";
import { Composer, type ComposerSend } from "../components/composer";
import { MessageRow, PendingRow } from "../components/message-row";
import {
  DaySeparator,
  JumpToLatest,
  NavBar,
  TimeSeparator,
  TypingLine,
  UnreadDivider,
} from "../components/timeline-parts";
import { copy } from "../copy";
import { useActiveCall } from "../data/use-active-call";
import { useMessageMenu } from "../data/use-message-menu";
import { useTimeline } from "../data/use-timeline";
import { useChatHost } from "../host/host-context";
import { useChannelStream, useChatConnection } from "../host/use-chat-realtime";
import { clockText } from "../model/time";
import {
  AT_END_THRESHOLD,
  countNewFromOthers,
  distanceFromEnd,
} from "../model/timeline-model";

export interface ConversationScreenProps {
  /** The channel or conversation (both are spaces). */
  readonly spaceId: string;
  /** What the route knows; otherwise the lists decide. */
  readonly kind?: "channel" | "conversation";
  readonly onBack: () => void;
  readonly onOpenThread: (rootId: string) => void;
  readonly backLabel?: string;
}

function MessagesSkeleton(): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityLabel={copy.common.loading}
      accessibilityRole="progressbar"
      style={{ padding: theme.spacing[4], gap: theme.spacing[5] }}
    >
      {Array.from({ length: 5 }, (_, i) => (
        <View key={i} style={{ flexDirection: "row", gap: theme.spacing[3] }}>
          <Skeleton width={36} height={36} radius={18} />
          <View style={{ flex: 1, gap: theme.spacing[2] }}>
            <Skeleton width="40%" height={14} />
            <Skeleton width="85%" height={14} />
          </View>
        </View>
      ))}
    </View>
  );
}

/**
 * One channel or conversation: the messages from the oldest loaded to the
 * newest with the end kept in view as messages arrive, the composer with
 * "@" suggestions, long-press actions and the thread entry of each message.
 */
export function ConversationScreen({
  spaceId,
  kind,
  onBack,
  onOpenThread,
  backLabel = copy.common.backToChat,
}: ConversationScreenProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const host = useChatHost();
  const {
    hooks,
    workspaceId,
    viewer,
    nameOf,
    now,
    people,
    ephemeral,
    pickFiles,
  } = host;
  useChannelStream(spaceId);
  const connection = useChatConnection();

  const conversations = hooks.useConversations(workspaceId);
  const conversation = conversations.data?.find(
    (entry) => entry.id === spaceId,
  );
  const isConversation = kind
    ? kind === "conversation"
    : conversation !== undefined;
  const channelRead = hooks.useChannel(
    workspaceId,
    isConversation ? undefined : spaceId,
  );
  const channel = channelRead.data?.channel;
  const archived = channel?.isArchived ?? false;
  const capabilities = channel?.capabilities;
  const canPost = !archived && capabilities?.canPost !== false;
  const mentionables = hooks.useMentionables(workspaceId, spaceId).data;

  const [atEnd, setAtEnd] = useState(true);
  const timeline = useTimeline(spaceId, atEnd);
  const send = hooks.useSendMessage(workspaceId, spaceId, viewer.id);
  const edit = hooks.useEditMessage(workspaceId, spaceId);
  const call = useActiveCall(spaceId);
  const listRef = useRef<FlashListRef<ChatRow> | null>(null);
  const [editing, setEditing] = useState<ChatMessage | null>(null);
  const [unseen, setUnseen] = useState(0);

  const menu = useMessageMenu({
    spaceId,
    archived,
    capabilities,
    allowReply: true,
    onReply: (message) => onOpenThread(message.id),
    onEdit: (message) => setEditing(message),
  });

  // Typing: others' bubble under the last message; ours goes out as the draft changes.
  const { typing } = useChatEphemeral(ephemeral, [spaceId]);
  const newest = timeline.messages[timeline.messages.length - 1];
  const typingIds = useTypingPeople(
    typing,
    spaceId,
    newest ? { id: newest.id, authorId: newest.authorId } : null,
  );
  const typingNames = useMemo(
    () => typingIds.filter((id) => id !== viewer.id).map((id) => nameOf(id)),
    [typingIds, viewer.id, nameOf],
  );
  const typingSignal = useTypingSignal(ephemeral, spaceId);

  const scrollToEnd = useCallback(() => {
    listRef.current?.scrollToEnd({ animated: true });
    setUnseen(0);
  }, []);

  // The end follows new messages (the list's own anchor) and the typing bubble; a reader who scrolled up gets a pill instead.
  const lastSeen = useRef(timeline.lastSequence);
  useEffect(() => {
    const previous = lastSeen.current;
    lastSeen.current = timeline.lastSequence;
    if (timeline.lastSequence <= previous) return;
    if (atEnd) setUnseen(0);
    else
      setUnseen(
        (count) =>
          count + countNewFromOthers(timeline.messages, previous, viewer.id),
      );
  }, [timeline.lastSequence, timeline.messages, atEnd, viewer.id]);
  useEffect(() => {
    if (atEnd) setUnseen(0);
  }, [atEnd]);
  const typingCount = typingNames.length;
  useEffect(() => {
    if (typingCount > 0 && atEnd)
      listRef.current?.scrollToEnd({ animated: true });
  }, [typingCount, atEnd]);

  const onScroll = useCallback(
    (event: NativeSyntheticEvent<NativeScrollEvent>) => {
      setAtEnd(distanceFromEnd(event.nativeEvent) < AT_END_THRESHOLD);
    },
    [],
  );

  const title = isConversation
    ? conversation
      ? conversationTitle(conversation, viewer.id, nameOf) ||
        copy.message.unknownPerson
      : ""
    : channel
      ? `# ${channel.name}`
      : "";
  const subtitle = isConversation
    ? conversation?.kind === "group"
      ? copy.channel.group(conversation.participants.length)
      : null
    : channelRead.data
      ? copy.channel.members(channelRead.data.members.length)
      : null;

  const submit = (composed: ComposerSend) => {
    if (editing) {
      edit.mutate({
        messageId: editing.id,
        content: composed.content,
        expectedVersion: editing.version,
        mentions: composed.mentions,
      });
      setEditing(null);
      return;
    }
    send.send(
      composed.content,
      null,
      composed.mentions.length > 0
        ? { mentions: composed.mentions }
        : undefined,
      composed.files.length > 0 ? composed.files : undefined,
    );
    setTimeout(() => listRef.current?.scrollToEnd({ animated: true }), 0);
  };

  const renderRow = ({ item: row }: { item: ChatRow }) => {
    switch (row.kind) {
      case "day":
        return <DaySeparator dayKey={row.dayKey} now={now()} />;
      case "time":
        return <TimeSeparator at={row.at} />;
      case "unread":
        return <UnreadDivider />;
      case "pending":
        return (
          <PendingRow
            pending={row.pending}
            viewerName={viewer.name}
            continued={row.continued}
            onRetry={(entry) => send.retry(entry)}
            onDiscard={(entry) => send.discard(entry.clientMessageId)}
          />
        );
      case "message":
        return (
          <MessageRow
            message={row.message}
            viewerId={viewer.id}
            authorName={nameOf(row.message.authorId)}
            now={now()}
            continued={row.continued}
            showThreadSummary
            actions={menu.rotorActionsOf(row.message)}
            onOpenMenu={menu.openMenu}
            onOpenThread={(message) => onOpenThread(message.id)}
            onToggleReaction={menu.toggleReaction}
          />
        );
    }
  };

  // A conversation the lists do not know and a read that failed: not there for this person.
  const missing =
    timeline.failed &&
    (timeline.failureKind === "not-found" ||
      timeline.failureKind === "forbidden");

  let body: React.ReactNode;
  if (missing)
    body = (
      <EmptyState
        title={copy.channel.notFoundTitle}
        description={copy.channel.notFoundHint}
        action={{ label: copy.common.backToChat, onPress: onBack }}
      />
    );
  else if (timeline.loading) body = <MessagesSkeleton />;
  else if (timeline.failed)
    body = (
      <ErrorState
        title={copy.common.errorTitle}
        description={copy.common.errorHint}
        onRetry={timeline.refetch}
        retryLabel={copy.common.retry}
      />
    );
  else if (timeline.rows.length === 0)
    body = (
      <EmptyState
        title={copy.channel.emptyTitle}
        description={copy.channel.emptyHint}
      />
    );
  else
    body = (
      <View style={{ flex: 1 }}>
        <FlashList
          ref={listRef}
          data={timeline.rows}
          renderItem={renderRow}
          keyExtractor={(row) => row.key}
          getItemType={(row) => row.kind}
          keyboardShouldPersistTaps="handled"
          keyboardDismissMode="interactive"
          onScroll={onScroll}
          scrollEventThrottle={16}
          onStartReached={timeline.loadOlder}
          onStartReachedThreshold={0.5}
          maintainVisibleContentPosition={{
            autoscrollToBottomThreshold: 0.2,
            startRenderingFromBottom: true,
            animateAutoScrollToBottom: true,
          }}
          ListHeaderComponent={
            timeline.loadingOlder ? (
              <Text
                variant="metadata"
                tone="muted"
                style={{ textAlign: "center", padding: theme.spacing[3] }}
              >
                {copy.channel.loadingOlder}
              </Text>
            ) : null
          }
          ListFooterComponent={<TypingLine names={typingNames} />}
          refreshControl={
            <RefreshControl
              refreshing={timeline.refreshing}
              onRefresh={timeline.refetch}
            />
          }
        />
        {!atEnd ? <JumpToLatest unseen={unseen} onPress={scrollToEnd} /> : null}
      </View>
    );

  const placeholder = isConversation
    ? copy.composer.placeholderDirect(title)
    : copy.composer.placeholder(title);

  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === "ios" ? "padding" : undefined}
      style={{ flex: 1, backgroundColor: theme.colors.canvas }}
    >
      <NavBar
        backLabel={backLabel}
        onBack={onBack}
        title={title}
        subtitle={subtitle}
        topInset={insets.top}
      />
      {call ? (
        <CallBanner call={call} nameOf={nameOf} viewerId={viewer.id} />
      ) : null}
      {connection === "reconnecting" ? (
        <Banner
          tone="offline"
          message={`${copy.common.offline} · ${copy.common.staleSince(clockText(new Date(now()).toISOString()))}`}
        />
      ) : null}
      <View style={{ flex: 1, backgroundColor: theme.colors.panel }}>
        {body}
      </View>
      {canPost ? (
        <Composer
          placeholder={placeholder}
          viewerId={viewer.id}
          people={people}
          mentionables={mentionables}
          onSend={submit}
          onTyping={typingSignal.start}
          onStopTyping={typingSignal.stop}
          editing={
            editing ? { id: editing.id, text: editing.content ?? "" } : null
          }
          onCancelEdit={() => setEditing(null)}
          pickFiles={pickFiles}
        />
      ) : (
        <View
          style={{
            padding: theme.spacing[4],
            paddingBottom: theme.spacing[4] + insets.bottom,
            backgroundColor: theme.colors.panel,
            borderTopWidth: theme.borderWidth.hairline,
            borderTopColor: theme.colors.line,
          }}
        >
          <Text variant="body" tone="muted">
            {archived ? copy.channel.archived : copy.channel.readOnly}
          </Text>
        </View>
      )}
      {menu.sheet}
    </KeyboardAvoidingView>
  );
}
