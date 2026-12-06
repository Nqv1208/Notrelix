/**
 * The member's work feed (Home, My work, Inbox).
 *
 * The My work read (`WorkManagement.BoardItems.GetMyWorkExtended`), the Home
 * feed (`WorkManagement.BoardItems.GetHomeFeed`) and the inbox summary
 * (`Collaboration.Notifications.GetInboxSummary`) are bound to the generated
 * contract and mapped below into the DTO types the pages draw. Creating an
 * item, changing status or due date, assigning and unfollowing are per-item
 * writes on the Work Management contract (`work-feed-item-writes.ts`). The
 * remaining reads and writes here are still registered gaps
 * (`CTR-GAP-WS-MYWORK-EXT`, `CTR-GAP-WS-HOME-FEED`, `CTR-GAP-WS-INBOX` in
 * `tooling/contracts/enabled-consumer-surface.ts`) served by the mock backend.
 * The DTO types below are the frontend's own and the single place the shapes
 * live.
 *
 * TRANSITION: like `work-management-bridge.ts`, these adapters stay thin
 * (producer calls and cache effects, no business rules) and move to the owning
 * product packages once the producer contract exists.
 */
import { useCallback, useMemo } from "react";
import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
} from "@tanstack/react-query";
import {
  accountQueryKey,
  useAccountId,
  workspaceQueryKey,
} from "@notrelix/query";
import { useAppRuntime } from "@notrelix/runtime-web";
import {
  seenItemVersion,
  toHomeFeed,
  toMyWorkExtended,
  wmQueryKeys,
  type CalendarEventDto,
  type HomeFeedDto,
  type HomeFeedResponse,
  type HomeReplyDto,
  type MyWorkExtendedDto,
  type MyWorkExtendedResponse,
  type MyWorkItemExtDto,
  type MyWorkRelationDto,
  type MyWorkWaitingDto,
  type PersonDto,
  type StatusDto,
  type WorkBucketDto,
  type WorkPriorityDto,
} from "@notrelix/work-management-state";
import { useCurrentUser } from "@notrelix/features-auth";
import {
  inboxQueryKey,
  inboxSummaryQueryKey,
} from "@notrelix/features-workspace/query/keys";
import {
  inboxListUrl,
  inboxPath,
  toInboxDto,
  toInboxSummary,
  type InboxBundleChildDto,
  type InboxDto,
  type InboxEntryDto,
  type InboxListView,
  type InboxSummaryDto,
  type InboxTargetDto,
  type InboxTypeDto,
  type WorkspaceInboxResponse,
} from "@notrelix/features-workspace/core";
import { myWorkQueryKey } from "./work-management-bridge";
import {
  bulkEach,
  createAssignedItem,
  setItemBucket,
  type BulkAction,
  type BulkResult,
} from "./work-feed-item-writes";

// The feed DTOs and the mappers of the My work and Home reads live in the state
// package (host-neutral); they stay importable from here.
export { toHomeFeed, toMyWorkExtended };
// The Inbox read model is host-neutral (the native app reads it too); it stays importable from here.
export { inboxQueryKey, inboxSummaryQueryKey, toInboxDto, toInboxSummary };
export type {
  InboxBundleChildDto,
  InboxDto,
  InboxEntryDto,
  InboxListView,
  InboxSummaryDto,
  InboxTargetDto,
  InboxTypeDto,
};
export type {
  CalendarEventDto,
  HomeFeedDto,
  HomeReplyDto,
  MyWorkExtendedDto,
  MyWorkItemExtDto,
  MyWorkRelationDto,
  MyWorkWaitingDto,
  PersonDto,
  StatusDto,
  WorkBucketDto,
  WorkPriorityDto,
};

// ─── DTOs (frontend-owned; see the BE requirement log for the contract) ──────

export type BulkActionDto = BulkAction;
export type BulkResultDto = BulkResult;

// ─── Paths ───────────────────────────────────────────────────────────────────

const path = {
  myWorkExtended: (workspaceId: string) =>
    `/workspaces/${workspaceId}/my-work/extended`,
  reopen: (itemId: string) => `/board-items/${itemId}/reopen`,
  remind: (itemId: string) => `/board-items/${itemId}/remind`,
  homeFeed: (workspaceId: string) => `/workspaces/${workspaceId}/home/feed`,
  itemComments: (itemId: string) => `/board-items/${itemId}/comments`,
  pageComments: (pageId: string) => `/pages/${pageId}/comments`,
};

export const myWorkExtendedQueryKey = (workspaceId: string) =>
  workspaceQueryKey(workspaceId, "work-management", "my-work-extended");
export const homeFeedQueryKey = (workspaceId: string) =>
  workspaceQueryKey(workspaceId, "workspace-feed", "home");

const QUIET = { skipGlobalErrorToast: true } as const;

// ─── Reads ───────────────────────────────────────────────────────────────────

export function useMyWorkExtended(workspaceId: string) {
  const { api: client } = useAppRuntime();
  return useQuery({
    queryKey: myWorkExtendedQueryKey(workspaceId),
    enabled: Boolean(workspaceId),
    staleTime: 30_000,
    queryFn: async () =>
      toMyWorkExtended(
        await client.api.get<MyWorkExtendedResponse | null>(
          path.myWorkExtended(workspaceId),
        ),
      ),
  });
}

export function useHomeFeed(workspaceId: string) {
  const { api: client } = useAppRuntime();
  return useQuery({
    queryKey: homeFeedQueryKey(workspaceId),
    enabled: Boolean(workspaceId),
    staleTime: 30_000,
    queryFn: async () =>
      toHomeFeed(
        await client.api.get<HomeFeedResponse | null>(
          path.homeFeed(workspaceId),
        ),
      ),
  });
}

/** Unread inbox entries per workspace and in total (rail and sidebar badges). */
export function useInboxSummary() {
  const { api: client } = useAppRuntime();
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

/** The pages of the inbox loaded so far, newest first, as one list. */
export function useWorkspaceInbox(
  workspaceId: string,
  view: InboxListView = "inbox",
) {
  const { api: client } = useAppRuntime();
  const query = useInfiniteQuery({
    queryKey: [...inboxQueryKey(workspaceId), view] as const,
    enabled: Boolean(workspaceId),
    staleTime: 15_000,
    initialPageParam: "",
    queryFn: async ({ pageParam }) =>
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
            {
              items: query.data.pages.flatMap((page) => page?.items ?? []),
            },
            view,
          )
        : undefined,
    [query.data, view, workspaceId],
  );
  return {
    data,
    isPending: query.isPending,
    isError: query.isError,
    isSuccess: query.isSuccess,
    status: query.status,
    error: query.error,
    refetch: query.refetch,
    hasNextPage: query.hasNextPage,
    isFetchingNextPage: query.isFetchingNextPage,
    fetchNextPage: query.fetchNextPage,
  };
}

// ─── Writes ──────────────────────────────────────────────────────────────────

function invalidateFeed(
  queryClient: QueryClient,
  accountId: string,
  workspaceId: string,
  boardIds: readonly string[] = [],
) {
  void queryClient.invalidateQueries({
    queryKey: myWorkExtendedQueryKey(workspaceId),
  });
  void queryClient.invalidateQueries({ queryKey: myWorkQueryKey(workspaceId) });
  void queryClient.invalidateQueries({
    queryKey: homeFeedQueryKey(workspaceId),
  });
  void queryClient.invalidateQueries({ queryKey: inboxQueryKey(workspaceId) });
  void queryClient.invalidateQueries({
    queryKey: accountQueryKey(accountId, "workspace-feed"),
  });
  for (const boardId of new Set(boardIds)) {
    void queryClient.invalidateQueries({
      queryKey: wmQueryKeys.fullBoard(workspaceId, boardId),
    });
  }
}

/**
 * Refreshes My work, Home, the Inbox and the Boards named, for a write the
 * work feed did not make itself (the board's own "Add item" form).
 */
export function useRefreshWorkFeed(workspaceId: string) {
  const queryClient = useQueryClient();
  const accountId = useAccountId();
  return useCallback(
    (boardIds: readonly string[] = []) =>
      invalidateFeed(queryClient, accountId, workspaceId, boardIds),
    [queryClient, accountId, workspaceId],
  );
}

/** One idempotency key per user-initiated attempt. */
function attemptKey(): string {
  return crypto.randomUUID();
}

export interface WorkFeedWrites {
  readonly decideApproval: (input: {
    requestId: string;
    boardId: string;
    decision: "approve" | "reject";
    comment?: string;
  }) => Promise<void>;
  readonly reopen: (input: {
    itemId: string;
    boardId: string;
  }) => Promise<void>;
  readonly setStatus: (input: {
    itemId: string;
    boardId: string;
    bucket: WorkBucketDto;
  }) => Promise<void>;
  readonly remind: (itemId: string) => Promise<void>;
  readonly bulk: (input: {
    itemIds: readonly string[];
    boardIds: readonly string[];
    action: BulkActionDto;
  }) => Promise<BulkResultDto>;
  readonly createItem: (input: {
    boardId: string;
    name: string;
    descriptionMd?: string;
    dueDay?: string;
  }) => Promise<{ id: string; key: string | null }>;
  /**
   * Answers a mention shown on Home: the reply is the member's comment on the
   * thread they were mentioned in (the existing item or page comment write),
   * then the mention's notification is read, which takes it off Home.
   */
  readonly replyToMention: (input: {
    notificationId: string;
    target: { readonly kind: "item" | "doc"; readonly id: string };
    text: string;
  }) => Promise<void>;
  readonly inbox: {
    readonly markRead: (id: string) => Promise<void>;
    /** How many unread entries it marked (0 is a no-op). */
    readonly readAll: () => Promise<number>;
    readonly markUnread: (id: string) => Promise<void>;
    readonly done: (id: string) => Promise<void>;
    readonly reopen: (id: string) => Promise<void>;
    readonly snooze: (id: string, until: string) => Promise<void>;
    readonly mute: (id: string, muted: boolean) => Promise<void>;
    /** Posts a comment on the item the entry is about (the existing comment write). */
    readonly reply: (itemId: string, text: string) => Promise<void>;
    /** Posts a comment on the page the entry is about (the existing page comment write). */
    readonly replyOnPage: (pageId: string, text: string) => Promise<void>;
  };
}

/**
 * The version of an item as the feed showed it: the My work read's row, else the
 * Board read's or the item read's (the caches the screens render from). Throws
 * when none holds one: a write never runs on a fresh or guessed version.
 */
function feedItemVersion(
  queryClient: QueryClient,
  workspaceId: string,
  itemId: string,
  boardId: string | null,
): number {
  const feed = queryClient.getQueryData<MyWorkExtendedDto>(
    myWorkExtendedQueryKey(workspaceId),
  );
  const row = [...(feed?.items ?? []), ...(feed?.done ?? [])].find(
    (candidate) => candidate.id === itemId,
  );
  const version =
    row?.version ||
    (boardId
      ? seenItemVersion(queryClient, { workspaceId, boardId, cardId: itemId })
      : undefined);
  if (!version || version <= 0)
    throw new Error(`The version of item ${itemId} is unknown; reload first.`);
  return version;
}

/**
 * Every write of the work feed. Not optimistic: the producer answers, then the
 * reads of the three pages and the Board cache refetch (one source of truth).
 */
export function useWorkFeedWrites(workspaceId: string): WorkFeedWrites {
  const { api: client } = useAppRuntime();
  const queryClient = useQueryClient();
  const accountId = useAccountId();
  const userId = useCurrentUser()?.id ?? null;
  const api = client.api;

  const run = useMutation({
    mutationFn: async (job: {
      send: () => Promise<unknown>;
      boardIds?: readonly string[];
    }) => ({ value: await job.send(), boardIds: job.boardIds ?? [] }),
    onSettled: (_data, _error, job) =>
      invalidateFeed(queryClient, accountId, workspaceId, job.boardIds ?? []),
  });
  const perform = useCallback(
    async <T>(send: () => Promise<T>, boardIds: readonly string[] = []) =>
      (await run.mutateAsync({ send, boardIds })).value as T,
    [run],
  );

  return useMemo<WorkFeedWrites>(
    () => ({
      decideApproval: ({ requestId, boardId, decision, comment }) =>
        perform(
          () =>
            api.post<void>(
              inboxPath.approvalDecision(workspaceId, requestId),
              { decision, comment: comment ?? null },
              { idempotencyKey: attemptKey(), ...QUIET },
            ),
          [boardId],
        ),
      reopen: ({ itemId, boardId }) =>
        perform(
          () =>
            api.post<void>(
              `${path.reopen(itemId)}?expectedVersion=${feedItemVersion(queryClient, workspaceId, itemId, boardId)}`,
              {},
              {
                idempotencyKey: attemptKey(),
                ...QUIET,
              },
            ),
          [boardId],
        ),
      setStatus: ({ itemId, boardId, bucket }) =>
        perform(
          () =>
            setItemBucket(api, {
              itemId,
              boardId,
              bucket,
              versionOf: (id) =>
                feedItemVersion(queryClient, workspaceId, id, boardId),
            }),
          [boardId],
        ),
      remind: (itemId) =>
        perform(() =>
          api.post<void>(
            path.remind(itemId),
            {},
            {
              idempotencyKey: attemptKey(),
              ...QUIET,
            },
          ),
        ),
      bulk: ({ itemIds, boardIds, action }) =>
        perform(() => {
          // The items and their Boards are parallel lists.
          const boardOf = new Map(itemIds.map((id, i) => [id, boardIds[i]]));
          return bulkEach(api, {
            itemIds,
            boardIdOf: (itemId) => boardOf.get(itemId) ?? null,
            action,
            versionOf: (id) =>
              feedItemVersion(
                queryClient,
                workspaceId,
                id,
                boardOf.get(id) ?? null,
              ),
          });
        }, boardIds),
      createItem: ({ boardId, name, descriptionMd, dueDay }) =>
        perform(() => {
          if (!userId) throw new Error("Not signed in.");
          return createAssignedItem(api, {
            boardId,
            name,
            userId,
            descriptionMd,
            dueDay,
          });
        }, [boardId]),
      replyToMention: ({ notificationId, target, text }) =>
        perform(async () => {
          await api.post<string>(
            target.kind === "item"
              ? path.itemComments(target.id)
              : path.pageComments(target.id),
            target.kind === "item"
              ? { contentMd: text, parentCommentId: null }
              : { contentMd: text },
            { idempotencyKey: attemptKey(), ...QUIET },
          );
          await api.post<void>(
            inboxPath.entry(workspaceId, notificationId, "read"),
            {},
            QUIET,
          );
        }),
      inbox: {
        markRead: (id) =>
          perform(() =>
            api.post<void>(inboxPath.entry(workspaceId, id, "read"), {}, QUIET),
          ),
        markUnread: (id) =>
          perform(() =>
            api.post<void>(
              inboxPath.entry(workspaceId, id, "unread"),
              {},
              QUIET,
            ),
          ),
        readAll: () =>
          perform(async () => {
            const done = await api.post<{ marked?: number } | null>(
              inboxPath.readAll(workspaceId),
              {},
              QUIET,
            );
            return done?.marked ?? 0;
          }),
        done: (id) =>
          perform(() =>
            api.post<void>(inboxPath.entry(workspaceId, id, "done"), {}, QUIET),
          ),
        reopen: (id) =>
          perform(() =>
            api.post<void>(
              inboxPath.entry(workspaceId, id, "reopen"),
              {},
              QUIET,
            ),
          ),
        snooze: (id, until) =>
          perform(() =>
            api.post<void>(
              inboxPath.entry(workspaceId, id, "snooze"),
              { until },
              QUIET,
            ),
          ),
        mute: (id, muted) =>
          perform(() =>
            api.post<void>(
              muted
                ? inboxPath.entry(workspaceId, id, "mute")
                : inboxPath.entry(workspaceId, id, "unmute"),
              {},
              QUIET,
            ),
          ),
        reply: (itemId, text) =>
          perform(async () => {
            await api.post<string>(
              path.itemComments(itemId),
              { contentMd: text, parentCommentId: null },
              { idempotencyKey: attemptKey(), ...QUIET },
            );
          }),
        replyOnPage: (pageId, text) =>
          perform(async () => {
            await api.post<string>(
              path.pageComments(pageId),
              { contentMd: text },
              { idempotencyKey: attemptKey(), ...QUIET },
            );
          }),
      },
    }),
    [api, perform, queryClient, userId, workspaceId],
  );
}
