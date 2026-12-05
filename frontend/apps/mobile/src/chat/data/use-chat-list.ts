import { useMemo } from "react";
import { chatFailureOf } from "@notrelix/features-chat/core";
import { useChatHost } from "../host/host-context";
import { buildChatList, unreadConversationCount } from "../model/list-model";

/** The Chat list: three sections, the state the screen is in, and a refresh of everything it reads. */
export function useChatList(query: string) {
  const { hooks, workspaceId, viewer, nameOf, now } = useChatHost();
  const channels = hooks.useChannels(workspaceId);
  const conversations = hooks.useConversations(workspaceId);
  const unread = hooks.useUnreadSummary(workspaceId);

  const sections = useMemo(
    () =>
      buildChatList({
        channels: channels.data,
        conversations: conversations.data,
        unread: unread.data,
        viewerId: viewer.id,
        nameOf,
        now: now(),
        query,
      }),
    [
      channels.data,
      conversations.data,
      unread.data,
      viewer.id,
      nameOf,
      now,
      query,
    ],
  );
  const hasData =
    channels.data !== undefined || conversations.data !== undefined;
  const failed = channels.isError && conversations.isError;
  const error = channels.error ?? conversations.error;
  return {
    sections,
    empty:
      (channels.data?.length ?? 0) + (conversations.data?.length ?? 0) === 0,
    loading: !hasData && (channels.isPending || conversations.isPending),
    failed: failed && !hasData,
    /** A read failed for lack of a connection while an earlier copy is on screen. */
    offline: hasData && failed && chatFailureOf(error).kind === "network",
    updatedAt: Math.max(channels.dataUpdatedAt, conversations.dataUpdatedAt),
    refreshing: channels.isRefetching || conversations.isRefetching,
    refetch: () => {
      void channels.refetch();
      void conversations.refetch();
      void unread.refetch();
    },
  };
}

/** How many conversations have unread messages: the Chat tab badge. */
export function useUnreadConversations(): number {
  const { hooks, workspaceId } = useChatHost();
  const channels = hooks.useChannels(workspaceId);
  const conversations = hooks.useConversations(workspaceId);
  const unread = hooks.useUnreadSummary(workspaceId);
  return useMemo(
    () =>
      unreadConversationCount({
        channels: channels.data,
        conversations: conversations.data,
        unread: unread.data,
      }),
    [channels.data, conversations.data, unread.data],
  );
}
