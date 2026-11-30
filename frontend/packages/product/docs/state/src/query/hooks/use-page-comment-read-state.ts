import { useEffect, useRef } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import type { PageComment } from "@notrelix/docs-core";
import type { DocsApiClient, PageApiEndpoints } from "../../api/page.api";
import { createPageReadStateApi } from "../../api/page-read-state.api";
import { docsQueryKeys } from "../keys";

export interface PageCommentReadState {
  /** Where the viewer had read up to when the page opened: `undefined` while read, `null` when never. */
  readonly boundary: string | null | undefined;
  /** Comments by someone else arrived after that boundary and the panel has not shown them yet. */
  readonly hasUnread: boolean;
}

/** The newest comment or reply, the one reading the panel reads up to. */
export function newestPageComment(
  comments: readonly PageComment[] | undefined,
): PageComment | null {
  let newest: PageComment | null = null;
  for (const comment of comments ?? []) {
    if (!newest || Date.parse(comment.createdAt) > Date.parse(newest.createdAt))
      newest = comment;
  }
  return newest;
}

/**
 * Where the viewer had read a page's comments when the page opened, and reading
 * them once the Comments panel shows (UC-COL-G14, artboard
 * Col-Unread-Page-Comments). The boundary is read once per opening, so the
 * "read up to here" line stays put while the page is open.
 */
export function createUsePageCommentReadState(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  const readStateApi = createPageReadStateApi(api, endpoints);
  return function usePageCommentReadState(args: {
    readonly workspaceId: string;
    readonly pageId: string;
    readonly comments: readonly PageComment[] | undefined;
    /** The Comments panel is on screen: what it lists is read. */
    readonly showing: boolean;
  }): PageCommentReadState {
    const { workspaceId, pageId, comments, showing } = args;
    const opened = useQuery({
      queryKey: docsQueryKeys.commentReadState(workspaceId, pageId),
      queryFn: () => readStateApi.get(pageId),
      enabled: Boolean(workspaceId && pageId),
      // One read per opening: the line must not move while the page is open.
      staleTime: Infinity,
      gcTime: 0,
      refetchOnWindowFocus: false,
      refetchOnReconnect: false,
      retry: false,
    });
    const { mutate } = useMutation({
      mutationFn: (commentId: string) =>
        readStateApi.markRead(pageId, commentId),
    });
    const newest = newestPageComment(comments);
    const markedUpTo = useRef<string | null>(null);

    useEffect(() => {
      if (!showing || !opened.isSuccess || !newest) return;
      const readAt = markedUpTo.current ?? opened.data.lastReadAt;
      if (readAt && Date.parse(newest.createdAt) <= Date.parse(readAt)) return;
      markedUpTo.current = newest.createdAt;
      mutate(newest.id);
    }, [showing, opened.isSuccess, opened.data, newest, mutate]);

    const boundary = opened.isSuccess
      ? opened.data.lastReadAt
      : opened.isError
        ? null
        : undefined;
    return {
      boundary,
      hasUnread:
        opened.isSuccess &&
        opened.data.unreadCount > 0 &&
        markedUpTo.current === null &&
        !showing,
    };
  };
}
