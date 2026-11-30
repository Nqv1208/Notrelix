import { useMemo } from "react";
import { mergeMessages, type ChatMessage } from "@notrelix/features-chat/core";
import { useChatHost } from "../host/host-context";

/** The root and the replies of one thread, with the state the screen is in. */
export function useThread(rootId: string) {
  const { hooks, workspaceId } = useChatHost();
  const replies = hooks.useThreadReplies(workspaceId, rootId);
  const pages = replies.data?.pages;
  const root: ChatMessage | null = pages?.[0]?.root ?? null;
  const items = useMemo(
    () =>
      mergeMessages(
        (pages ?? []).map((page) => ({
          items: page.items,
          hasOlder: false,
          hasNewer: page.hasNewer,
        })),
      ),
    [pages],
  );
  // Thread replies are ordered by their own sequence, which `mergeMessages` (by channel sequence) keeps.
  const summary = pages ? pages[pages.length - 1]!.thread : null;
  return {
    root,
    items,
    summary,
    loading: replies.isPending,
    failed: replies.isError && !replies.data,
    hasMore: replies.hasNextPage,
    loadMore: () => {
      if (replies.hasNextPage && !replies.isFetchingNextPage)
        void replies.fetchNextPage();
    },
    refetch: () => void replies.refetch(),
    refreshing: replies.isRefetching,
  };
}
