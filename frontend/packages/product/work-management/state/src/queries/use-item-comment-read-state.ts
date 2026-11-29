import { useEffect, useRef } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type {
  CardUpdate,
  FullBoardResponse,
} from "@notrelix/work-management-core";
import { wmQueryKeys } from "./keys";
import { useWorkManagementServices } from "../services";
import { updateFullBoardCache } from "../cache/full-board-cache";

/** Whether instant `a` is after `b`; the server and the cache may spell the same instant differently. */
export function isAfter(a: string, b: string): boolean {
  return Date.parse(a) > Date.parse(b);
}

/** The newest live comment or reply on the item, the one opening the item reads up to. */
export function newestComment(
  updates: readonly CardUpdate[] | undefined,
): CardUpdate | null {
  let newest: CardUpdate | null = null;
  for (const update of updates ?? []) {
    if (update.deleted) continue;
    if (!newest || isAfter(update.createdAt, newest.createdAt)) newest = update;
  }
  return newest;
}

/**
 * Where the viewer had read an item's comments when it opened, and reading it now (UC-COL-G14,
 * artboard Col-Unread-Kanban-Popup). The boundary is read once per opening, so the "read up to here"
 * line stays put while the item is open; the comments loaded are then marked read, and the card's
 * unread dot on the board goes out without reading the board again.
 *
 * Returns the boundary: `undefined` while it is being read, `null` when nothing was read before.
 */
export function useItemCommentReadState(args: {
  readonly workspaceId: string;
  readonly boardId: string;
  readonly cardId: string;
  readonly updates: readonly CardUpdate[] | undefined;
  readonly updatesLoaded: boolean;
}): string | null | undefined {
  const { workspaceId, boardId, cardId, updates, updatesLoaded } = args;
  const { itemReadState } = useWorkManagementServices();
  const queryClient = useQueryClient();
  const enabled = Boolean(workspaceId && cardId);

  const opened = useQuery({
    queryKey: wmQueryKeys.cardReadState(workspaceId, cardId),
    queryFn: () => itemReadState.get(cardId),
    enabled,
    // One read per opening: the line must not move while the item is open.
    staleTime: Infinity,
    gcTime: 0,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  });

  const mark = useMutation({
    mutationFn: (commentId: string) =>
      itemReadState.markRead(cardId, commentId),
    onSuccess: () => {
      queryClient.setQueriesData<FullBoardResponse>(
        { queryKey: wmQueryKeys.fullBoard(workspaceId, boardId) },
        (old) =>
          updateFullBoardCache(old, cardId, (card) => ({
            _count: { ...card._count, unreadComments: 0 },
          })),
      );
    },
  });

  const boundary = opened.isSuccess
    ? opened.data.lastReadAt
    : opened.isError
      ? null
      : undefined;
  const newest = updatesLoaded ? newestComment(updates) : null;
  const markedUpTo = useRef<string | null>(null);
  const { mutate } = mark;

  useEffect(() => {
    if (!opened.isSuccess || !newest) return;
    const readAt = markedUpTo.current ?? opened.data.lastReadAt;
    if (readAt && !isAfter(newest.createdAt, readAt)) return;
    markedUpTo.current = newest.createdAt;
    mutate(newest.id);
  }, [opened.isSuccess, opened.data, newest, mutate]);

  return boundary;
}
