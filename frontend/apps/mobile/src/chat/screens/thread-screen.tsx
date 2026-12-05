import React, { useRef, useState } from "react";
import {
  KeyboardAvoidingView,
  Platform,
  RefreshControl,
  ScrollView,
  View,
} from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { FlashList, type FlashListRef } from "@shopify/flash-list";
import type { ChatMessage } from "@notrelix/features-chat/core";
import {
  EmptyState,
  ErrorState,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { Composer, type ComposerSend } from "../components/composer";
import { MessageRow } from "../components/message-row";
import { NavBar } from "../components/timeline-parts";
import { SwitchRow } from "../components/switch-row";
import { copy } from "../copy";
import { useMessageMenu } from "../data/use-message-menu";
import { useThread } from "../data/use-thread";
import { useChatHost } from "../host/host-context";
import { useChannelStream } from "../host/use-chat-realtime";
import { pendingReply } from "../model/thread-model";

export interface ThreadScreenProps {
  /** The message the thread hangs from. */
  readonly rootId: string;
  readonly onBack: () => void;
  readonly backLabel?: string;
}

/** A thread: the parent message pinned on top, its replies below, a composer with "Gửi cả vào kênh". */
export function ThreadScreen({
  rootId,
  onBack,
  backLabel,
}: ThreadScreenProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const { hooks, workspaceId, viewer, nameOf, now, people, pickFiles } =
    useChatHost();
  const thread = useThread(rootId);
  const spaceId = thread.root?.spaceId ?? "";
  useChannelStream(spaceId);
  const channelRead = hooks.useChannel(workspaceId, spaceId || undefined);
  const channel = channelRead.data?.channel;
  const archived = channel?.isArchived ?? false;
  const canPost = !archived && channel?.capabilities?.canPost !== false;
  const mentionables = hooks.useMentionables(
    workspaceId,
    spaceId || undefined,
  ).data;
  const reply = hooks.useReplyInThread(workspaceId, rootId);
  const [alsoToChannel, setAlsoToChannel] = useState(false);
  const [editing, setEditing] = useState<ChatMessage | null>(null);
  const edit = hooks.useEditMessage(workspaceId, spaceId);
  const listRef = useRef<FlashListRef<ChatMessage> | null>(null);

  const menu = useMessageMenu({
    spaceId,
    archived,
    capabilities: channel?.capabilities,
    allowReply: false,
    onEdit: setEditing,
  });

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
    reply.mutate({
      content: composed.content,
      alsoSendToChannel: alsoToChannel,
      mentions: composed.mentions.length > 0 ? composed.mentions : undefined,
      files: composed.files.length > 0 ? composed.files : undefined,
    });
    setTimeout(() => listRef.current?.scrollToEnd({ animated: true }), 0);
  };

  const ghost = pendingReply(reply.status, reply.variables?.content);
  const replies = thread.items;
  const count = Math.max(replies.length, thread.summary?.replyCount ?? 0);

  let body: React.ReactNode;
  if (thread.failed)
    body = (
      <ErrorState
        title={copy.thread.notFoundTitle}
        description={copy.common.errorHint}
        onRetry={thread.refetch}
        retryLabel={copy.common.retry}
      />
    );
  else if (thread.loading)
    body = (
      <View
        accessibilityLabel={copy.common.loading}
        accessibilityRole="progressbar"
        style={{ padding: theme.spacing[4], gap: theme.spacing[4] }}
      >
        <Skeleton width="60%" height={14} />
        <Skeleton width="90%" height={14} />
      </View>
    );
  else
    body = (
      <View style={{ flex: 1 }}>
        {thread.root ? (
          <ScrollView
            style={{
              maxHeight: 240,
              flexGrow: 0,
              backgroundColor: theme.colors.subtle,
              borderBottomWidth: theme.borderWidth.hairline,
              borderBottomColor: theme.colors.line,
            }}
            contentContainerStyle={{ paddingBottom: theme.spacing[3] }}
          >
            <MessageRow
              message={thread.root}
              viewerId={viewer.id}
              authorName={nameOf(thread.root.authorId)}
              now={now()}
              continued={false}
              showThreadSummary={false}
              actions={menu.rotorActionsOf(thread.root)}
              onOpenMenu={menu.openMenu}
              onOpenThread={() => {}}
              onToggleReaction={menu.toggleReaction}
            />
          </ScrollView>
        ) : null}
        <Text
          variant="label"
          tone="muted"
          accessibilityRole="header"
          style={{ padding: theme.spacing[4], paddingBottom: theme.spacing[1] }}
        >
          {copy.thread.replies(count)}
        </Text>
        {replies.length === 0 && !ghost ? (
          <EmptyState title={copy.thread.emptyHint} />
        ) : (
          <FlashList
            ref={listRef}
            data={replies}
            keyExtractor={(message) => message.id}
            keyboardShouldPersistTaps="handled"
            onEndReached={thread.loadMore}
            refreshControl={
              <RefreshControl
                refreshing={thread.refreshing}
                onRefresh={thread.refetch}
              />
            }
            renderItem={({ item: message, index }) => (
              <MessageRow
                message={message}
                viewerId={viewer.id}
                authorName={nameOf(message.authorId)}
                now={now()}
                continued={
                  index > 0 &&
                  replies[index - 1]!.authorId === message.authorId &&
                  Date.parse(message.createdAt) -
                    Date.parse(replies[index - 1]!.createdAt) <=
                    5 * 60_000
                }
                showThreadSummary={false}
                actions={menu.rotorActionsOf(message)}
                onOpenMenu={menu.openMenu}
                onOpenThread={() => {}}
                onToggleReaction={menu.toggleReaction}
              />
            )}
            ListFooterComponent={
              ghost ? (
                <View
                  accessibilityLiveRegion="polite"
                  style={{
                    paddingHorizontal: theme.spacing[4],
                    paddingVertical: theme.spacing[3],
                  }}
                >
                  <View style={{ opacity: ghost.failed ? 1 : 0.6 }}>
                    <Text variant="prose" style={{ lineHeight: 22 }}>
                      {ghost.content}
                    </Text>
                  </View>
                  <View style={{ flexDirection: "row", gap: theme.spacing[3] }}>
                    <Text
                      variant="metadata"
                      tone={ghost.failed ? "danger" : "muted"}
                    >
                      {ghost.failed
                        ? copy.message.failed
                        : copy.message.sending}
                    </Text>
                    {ghost.failed ? (
                      <>
                        <Text
                          variant="label"
                          tone="accent"
                          accessibilityRole="button"
                          accessibilityLabel={copy.message.retry}
                          onPress={() =>
                            reply.variables && reply.mutate(reply.variables)
                          }
                        >
                          {copy.message.retry}
                        </Text>
                        <Text
                          variant="label"
                          tone="danger"
                          accessibilityRole="button"
                          accessibilityLabel={copy.message.discard}
                          onPress={() => reply.reset()}
                        >
                          {copy.message.discard}
                        </Text>
                      </>
                    ) : null}
                  </View>
                </View>
              ) : null
            }
          />
        )}
      </View>
    );

  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === "ios" ? "padding" : undefined}
      style={{ flex: 1, backgroundColor: theme.colors.canvas }}
    >
      <NavBar
        backLabel={
          backLabel ?? (channel ? `# ${channel.name}` : copy.common.back)
        }
        onBack={onBack}
        title={copy.thread.title}
        subtitle={channel ? `# ${channel.name}` : null}
        topInset={insets.top}
      />
      <View style={{ flex: 1, backgroundColor: theme.colors.panel }}>
        {body}
      </View>
      {canPost ? (
        <Composer
          placeholder={copy.composer.threadPlaceholder}
          viewerId={viewer.id}
          people={people}
          mentionables={mentionables}
          onSend={submit}
          editing={
            editing ? { id: editing.id, text: editing.content ?? "" } : null
          }
          onCancelEdit={() => setEditing(null)}
          pickFiles={pickFiles}
          footer={
            editing ? null : (
              <SwitchRow
                label={copy.thread.alsoToChannel}
                value={alsoToChannel}
                onChange={setAlsoToChannel}
              />
            )
          }
        />
      ) : (
        <View
          style={{
            padding: theme.spacing[4],
            paddingBottom: theme.spacing[4] + insets.bottom,
            backgroundColor: theme.colors.panel,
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
