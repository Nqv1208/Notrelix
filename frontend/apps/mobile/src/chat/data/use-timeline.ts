import { useEffect, useMemo, useRef } from "react";
import {
  buildChatRows,
  chatFailureOf,
  firstUnreadSequence,
  unconfirmedPending,
  type ChatMessage,
  type ChatRow,
} from "@notrelix/features-chat/core";
import { flattenPages } from "@notrelix/features-chat/state";
import { useChatHost } from "../host/host-context";

const LATEST = { kind: "latest" } as const;

/**
 * Everything the conversation draws for one space: the stored messages, the
 * sends still on their way, the rows (days, groups, unread divider) and the
 * read marker that follows the end of the list.
 */
export function useTimeline(spaceId: string, atEnd: boolean) {
  const { hooks, workspaceId, viewer } = useChatHost();
  const history = hooks.useMessages(workspaceId, spaceId, LATEST);
  const pendingQuery = hooks.usePendingSends(workspaceId, spaceId);
  const unread = hooks.useUnreadSummary(workspaceId);
  const markRead = hooks.useMarkRead(workspaceId);

  const messages = useMemo(() => flattenPages(history.data), [history.data]);
  const pending = useMemo(
    () => unconfirmedPending(pendingQuery.data ?? [], messages),
    [pendingQuery.data, messages],
  );
  const readSequence =
    unread.data?.spaces.find((row) => row.spaceId === spaceId)?.readSequence ??
    0;
  // The divider is fixed when the screen opens: reading must not make it jump.
  const dividerAt = useRef<number | null | undefined>(undefined);
  if (dividerAt.current === undefined && history.data && unread.data) {
    dividerAt.current = firstUnreadSequence(messages, readSequence, viewer.id);
  }
  const divider = dividerAt.current ?? null;
  const rows = useMemo<ChatRow[]>(
    () => buildChatRows({ messages, pending, firstUnread: divider }),
    [messages, pending, divider],
  );

  const lastSequence = messages.length
    ? messages[messages.length - 1]!.sequence
    : 0;
  // Reading follows the end of the list: seen when the newest message is on screen.
  // (The hook sends what it queued when the screen unmounts or the app leaves the foreground.)
  const reportRef = useRef(markRead.markRead);
  reportRef.current = markRead.markRead;
  useEffect(() => {
    if (atEnd && lastSequence > 0) reportRef.current(spaceId, lastSequence);
  }, [atEnd, lastSequence, spaceId]);

  return {
    messages,
    rows,
    pending,
    lastSequence,
    loading: history.isPending && !history.data,
    failed: history.isError && !history.data,
    failureKind: history.error ? chatFailureOf(history.error).kind : null,
    refreshing: history.isRefetching && !history.isFetchingPreviousPage,
    hasOlder: history.hasPreviousPage,
    loadingOlder: history.isFetchingPreviousPage,
    loadOlder: () => {
      if (history.hasPreviousPage && !history.isFetchingPreviousPage)
        void history.fetchPreviousPage();
    },
    refetch: () => void history.refetch(),
  };
}

export type Timeline = ReturnType<typeof useTimeline>;
export type { ChatMessage };
