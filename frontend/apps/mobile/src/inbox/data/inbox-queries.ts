import { useEffect, useMemo } from "react";
import {
  useInfiniteQuery,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { useAccountId } from "@notrelix/query";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import {
  inboxChangedInvalidation,
  inboxQueryKey,
  inboxSummaryQueryKey,
} from "@notrelix/features-workspace/query/keys";
import {
  INBOX_CHANGED_EVENT,
  inboxListUrl,
  inboxPath,
  toInboxDto,
  toInboxSummary,
  type InboxListView,
  type WorkspaceInboxResponse,
} from "@notrelix/features-workspace/core";
import { useWorkHost } from "@notrelix/work-management-mobile";

/** The pages of the Inbox loaded so far, newest first, as one list. */
export function useInbox(view: InboxListView = "inbox") {
  const { client, workspaceId } = useWorkHost();
  const query = useInfiniteQuery({
    queryKey: [...inboxQueryKey(workspaceId), view] as const,
    enabled: Boolean(workspaceId),
    staleTime: 15_000,
    initialPageParam: "",
    queryFn: ({ pageParam }) =>
      client.api.get<WorkspaceInboxResponse | null>(
        inboxListUrl(workspaceId, view, pageParam),
      ),
    getNextPageParam: (last) => last?.nextCursor || undefined,
  });
  const data = useMemo(
    () =>
      query.data
        ? toInboxDto(
            workspaceId,
            { items: query.data.pages.flatMap((page) => page?.items ?? []) },
            view,
          )
        : undefined,
    [query.data, view, workspaceId],
  );
  return {
    data,
    isPending: query.isPending,
    isError: query.isError,
    isRefetching: query.isRefetching && !query.isFetchingNextPage,
    error: query.error,
    dataUpdatedAt: query.dataUpdatedAt,
    refetch: query.refetch,
    hasNextPage: query.hasNextPage,
    isFetchingNextPage: query.isFetchingNextPage,
    fetchNextPage: query.fetchNextPage,
  };
}

/** Unread entries per workspace and in total (tab badge, workspace rail). */
export function useInboxSummary() {
  const { client } = useWorkHost();
  const accountId = useAccountId();
  return useQuery({
    queryKey: inboxSummaryQueryKey(accountId),
    enabled: Boolean(accountId),
    staleTime: 15_000,
    queryFn: async () =>
      toInboxSummary(
        await client.api.get<Parameters<typeof toInboxSummary>[0]>(
          inboxPath.summary,
        ),
      ),
  });
}

/**
 * The numbers the shell draws: unread of the open workspace (the "Hộp thư" tab
 * badge) and of every other workspace (the dot on the workspace tile). Stays
 * fresh through `useInboxRealtime`.
 */
export function useInboxUnread(): {
  readonly current: number;
  readonly others: number;
} {
  const { workspaceId } = useWorkHost();
  const summary = useInboxSummary();
  const perWorkspace = summary.data?.perWorkspace ?? [];
  const current =
    perWorkspace.find((row) => row.workspaceId === workspaceId)?.unread ?? 0;
  return {
    current,
    others: Math.max(0, (summary.data?.total ?? 0) - current),
  };
}

/**
 * Marks the Inbox reads stale when the person's own stream says their Inbox
 * changed. Mount once under the signed-in workspace (the tab layout does).
 */
export function useInboxRealtime(): void {
  const { workspaceId } = useWorkHost();
  const accountId = useAccountId();
  const queryClient = useQueryClient();
  const { realtime } = useMobileRuntime();
  useEffect(() => {
    if (!workspaceId) return;
    let active = true;
    const unsubscribe = realtime.subscribe({ workspaceId }, (envelope) => {
      if (!active || envelope.eventType !== INBOX_CHANGED_EVENT) return;
      for (const queryKey of inboxChangedInvalidation({
        accountId,
        frameWorkspaceId: envelope.workspaceId,
        openWorkspaceId: workspaceId,
      }))
        void queryClient.invalidateQueries({ queryKey });
    });
    return () => {
      active = false;
      unsubscribe();
    };
  }, [accountId, queryClient, realtime, workspaceId]);
}

type BoardListResponse = ReadonlyArray<{
  id?: string | null;
  title?: string | null;
}> | null;

/** Board names by id, for the "Board · KEY" line of a row. */
export function useBoardTitles(): ReadonlyMap<string, string> {
  const { client, workspaceId } = useWorkHost();
  const boards = useQuery({
    queryKey: ["inbox-mobile", workspaceId, "boards"] as const,
    enabled: Boolean(workspaceId),
    staleTime: 60_000,
    queryFn: () =>
      client.api.get<BoardListResponse>(
        client.endpoints.boards.listByWorkspaceId(workspaceId),
      ),
  });
  return useMemo(
    () =>
      new Map(
        (boards.data ?? []).flatMap((board) =>
          board.id ? [[board.id, board.title ?? ""] as const] : [],
        ),
      ),
    [boards.data],
  );
}
