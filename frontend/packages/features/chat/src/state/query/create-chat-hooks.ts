import { onSessionReset } from "@notrelix/query";
import {
  type InfiniteData,
  type QueryClient,
  type QueryKey,
  useInfiniteQuery,
  useMutation,
  useQuery,
  replaceEqualDeep,
  useQueryClient,
} from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { setConversationUnread, touchConversation } from "./conversation-cache";
import {
  createChatService,
  type ChatApiClient,
  type ChatEndpoints,
} from "../../core/api/chat.service";
import { chatFailureOf, type ChatFailure } from "../../core/api/chat-failure";
import { linkRefKey } from "../../core/model/link-model";
import {
  mergeMessages,
  nextReadBoundary,
  shouldReportRead,
  unreadAfterRead,
  type PendingMessage,
} from "../../core/model/chat-model";
import {
  CHAT_LIMITS,
  CHAT_SEARCH_LIMITS,
  type ChatChannel,
  type ChatChannelDetail,
  type ChatCreateChannelInput,
  type ChatFollowedThreadPage,
  type ChatHistoryAnchor,
  type ChatLinkChannelInput,
  type ChatLinkKind,
  type ChatLinkRef,
  type ChatMentionInput,
  type ChatMentionPayload,
  type ChatMessage,
  type ChatMessageCursor,
  type ChatMessagePage,
  type ChatNotificationLevel,
  type ChatPermissionEntry,
  type ChatRetentionMode,
  type ChatPinPage,
  type ChatReactorPage,
  type ChatSearchFilters,
  type ChatSearchPage,
  type ChatThreadCursor,
  type ChatThreadRepliesPage,
  type ChatThreadSummary,
  type ChatUnreadSummary,
  type ChatUpdateChannelInput,
} from "../../core/types/chat";
import { chatQueryKeys } from "../../query/keys";
import {
  appendToNewest,
  replaceMessage,
  tombstoneMessage,
  type ChatMessagesCache,
} from "./message-cache";
import {
  patchMessageInData,
  patchThreadSummary,
  toggleReaction,
  type ThreadCounts,
} from "./interaction-cache";
import { applyStoredReply, seedThreadCount } from "./thread-writes";
import {
  detachFromCachedMessage,
  cancelUpload,
  dismissUpload,
  enqueueUploads,
  retryUpload,
  type UploadContext,
} from "./attachment-uploads";
import type { ChatUploadItem } from "../../core/model/attachment-model";
import { canonicalFilters } from "../../core/model/search-model";
import { createConversationHooks } from "./create-conversation-hooks";
import { createChannelGroupHooks } from "./create-channel-group-hooks";
import { voiceFactsOf } from "../../core/model/voice-model";
import { browserHostLifecycle, type ChatHostLifecycle } from "./host-lifecycle";

export interface ChatHookDeps {
  readonly api: ChatApiClient;
  readonly endpoints: ChatEndpoints;
  /** Tells the hooks the app left the foreground; the browser's tab events when a host gives none. */
  readonly lifecycle?: ChatHostLifecycle;
}

const CHANNEL_STALE_MS = 30_000;
/** The badge refreshes on this interval until the realtime stream (S1.8) pushes it. */
/** The counters follow the realtime frames; this safety read is rare because the server's count costs the whole unread backlog. */
const UNREAD_REFRESH_MS = 300_000;

function newClientMessageId(): string {
  return crypto.randomUUID();
}

function anchorKey(anchor: ChatHistoryAnchor): string {
  return anchor.kind === "latest" ? "latest" : `around-${anchor.sequence}`;
}

/** The pending sends of one channel (client-only projection; the server is authoritative). */
function readPending(
  queryClient: QueryClient,
  key: readonly unknown[],
): PendingMessage[] {
  return queryClient.getQueryData<PendingMessage[]>(key) ?? [];
}

/**
 * The Chat hooks of one host. Built once per runtime (`useMemo` on the client),
 * the same way the other feature packages expose their hooks.
 */
/** The read request waits this long, so a run of new messages sends one boundary. */
const READ_DEBOUNCE_MS = 1000;

/** The files of each unconfirmed send; they go to the message once the server stored it. Owned by the module, not a component, so a retry after the channel was left still has them. */
const pendingFiles = new Map<string, readonly File[]>();
onSessionReset(() => pendingFiles.clear());

export function createChatHooks(deps: ChatHookDeps) {
  const service = createChatService(deps.api, deps.endpoints);
  const lifecycle = deps.lifecycle ?? browserHostLifecycle;

  // ─── Queries ───────────────────────────────────────────────────────────────

  /** The caller's channels in sidebar order (Chat.Channels.List). */
  function useChannels(workspaceId: string) {
    return useQuery({
      queryKey: chatQueryKeys.channels(workspaceId),
      queryFn: () => service.listChannels(workspaceId),
      staleTime: CHANNEL_STALE_MS,
      enabled: workspaceId.length > 0,
    });
  }

  /** The sidebar categories with their names; a failed read leaves the numbered fallback. */
  function useChannelGroups(workspaceId: string) {
    return useQuery({
      queryKey: chatQueryKeys.channelGroups(workspaceId),
      queryFn: () => service.listChannelGroups(workspaceId),
      staleTime: CHANNEL_STALE_MS,
      enabled: workspaceId.length > 0,
    });
  }

  /** The public channels the caller is not in (browse=true). */
  function useBrowseChannels(workspaceId: string, enabled: boolean) {
    return useQuery({
      queryKey: chatQueryKeys.browse(workspaceId),
      queryFn: () => service.browseChannels(workspaceId),
      staleTime: CHANNEL_STALE_MS,
      enabled: enabled && workspaceId.length > 0,
    });
  }

  /** The deleted channels the caller may restore (Chat.Channels.ListDeleted). */
  function useDeletedChannels(workspaceId: string, enabled: boolean) {
    return useQuery({
      queryKey: chatQueryKeys.deleted(workspaceId),
      queryFn: () => service.listDeletedChannels(workspaceId),
      staleTime: CHANNEL_STALE_MS,
      enabled: enabled && workspaceId.length > 0,
    });
  }

  /** One channel with its members (Chat.Channels.Get). */
  function useChannel(workspaceId: string, channelId: string | undefined) {
    return useQuery({
      queryKey: chatQueryKeys.channel(workspaceId, channelId ?? ""),
      queryFn: () => service.getChannel(workspaceId, channelId!),
      staleTime: CHANNEL_STALE_MS,
      enabled: Boolean(channelId) && workspaceId.length > 0,
    });
  }

  /**
   * The mention picker of a space (Chat.Mentions.ListMentionables): who a message can mention, whether the caller
   * may broadcast and the member count above which a broadcast needs confirmation.
   */
  function useMentionables(
    workspaceId: string,
    spaceId: string | undefined,
    enabled = true,
  ) {
    return useQuery({
      queryKey: chatQueryKeys.mentionables(workspaceId, spaceId ?? ""),
      queryFn: () => service.listMentionables(workspaceId, spaceId!),
      staleTime: CHANNEL_STALE_MS,
      enabled: enabled && Boolean(spaceId) && workspaceId.length > 0,
    });
  }

  /** Unread counts per channel and in total (Chat.ReadState.Unread), for the badges. */
  function useUnreadSummary(workspaceId: string) {
    return useQuery({
      queryKey: chatQueryKeys.unread(workspaceId),
      queryFn: () => service.getUnread(workspaceId),
      refetchInterval: UNREAD_REFRESH_MS,
      refetchOnWindowFocus: false,
      enabled: workspaceId.length > 0,
    });
  }

  /**
   * The history of one channel by cursor. The first page is the newest one, or
   * a window around the first unread message (D03). Older pages come from
   * `fetchPreviousPage` (scroll up); newer ones from `fetchNextPage`.
   */
  function useMessages(
    workspaceId: string,
    channelId: string,
    anchor: ChatHistoryAnchor,
  ) {
    const messagesBase = chatQueryKeys.messages(workspaceId, channelId);
    return useInfiniteQuery<
      ChatMessagePage,
      Error,
      InfiniteData<ChatMessagePage, ChatMessageCursor>,
      QueryKey,
      ChatMessageCursor
    >({
      queryKey: [...messagesBase, anchorKey(anchor)],
      queryFn: ({ pageParam }) =>
        service.listMessages(
          workspaceId,
          channelId,
          pageParam,
          CHAT_LIMITS.pageSize,
        ),
      initialPageParam: (anchor.kind === "around"
        ? { around: anchor.sequence }
        : {}) as ChatMessageCursor,
      getPreviousPageParam: (
        first: ChatMessagePage,
      ): ChatMessageCursor | undefined =>
        first.hasOlder && first.items.length > 0
          ? { before: first.items[0]!.sequence }
          : undefined,
      getNextPageParam: (
        last: ChatMessagePage,
      ): ChatMessageCursor | undefined =>
        last.hasNewer && last.items.length > 0
          ? { after: last.items[last.items.length - 1]!.sequence }
          : undefined,
      structuralSharing: shareMessages,
      // The list draws every loaded row, so the loaded pages are capped; the pages at the far end are dropped.
      maxPages: CHAT_LIMITS.maxLoadedPages,
      // A jump to the newest messages keeps the window on screen until the new one arrives, so a send made from
      // an older window shows its bubble at once instead of a skeleton.
      placeholderData: (previous, previousQuery) =>
        previousQuery &&
        previousQuery.queryKey.length === messagesBase.length + 1 &&
        messagesBase.every(
          (part, index) => previousQuery.queryKey[index] === part,
        )
          ? previous
          : undefined,
      enabled: workspaceId.length > 0 && channelId.length > 0,
      staleTime: CHANNEL_STALE_MS,
    });
  }

  /** The pending sends of a channel, read from the client-only projection. */
  function usePendingSends(workspaceId: string, channelId: string) {
    return useQuery<PendingMessage[]>({
      queryKey: chatQueryKeys.pending(workspaceId, channelId),
      queryFn: () => [],
      initialData: [],
      staleTime: Infinity,
      gcTime: Infinity,
      enabled: false,
    });
  }

  // ─── Message writes ────────────────────────────────────────────────────────

  /**
   * Optimistic send (UC-CHT-B01, B06). The message shows at once as a pending
   * entry; the server's copy joins the newest page when it is stored; a failed
   * send stays visible with a retry (the same clientMessageId, so the server
   * stores it once) or is refused.
   */
  function useSendMessage(
    workspaceId: string,
    channelId: string,
    viewerId: string,
  ) {
    const queryClient = useQueryClient();
    const pendingKey = chatQueryKeys.pending(workspaceId, channelId);
    const messagesKey = chatQueryKeys.messages(workspaceId, channelId);

    const mutation = useMutation({
      mutationFn: (input: {
        clientMessageId: string;
        content: string;
        replyToId?: string | null;
        mentions?: readonly ChatMentionInput[];
        confirmBroadcast?: boolean;
        voiceMessage?: boolean;
        stickerId?: string | null;
      }) =>
        service.sendMessage(workspaceId, channelId, {
          content: input.content,
          clientMessageId: input.clientMessageId,
          replyToId: input.replyToId ?? null,
          mentions: input.mentions,
          confirmBroadcast: input.confirmBroadcast,
          voiceMessage: input.voiceMessage ?? false,
          stickerId: input.stickerId ?? null,
        }),
      onMutate: async (input) => {
        // The bubble goes in before anything is awaited, so it renders in the render of the keypress.
        const current = readPending(queryClient, pendingKey);
        const exists = current.some(
          (entry) => entry.clientMessageId === input.clientMessageId,
        );
        const next: PendingMessage = {
          clientMessageId: input.clientMessageId,
          spaceId: channelId,
          content: input.content,
          authorId: viewerId,
          createdAt: new Date().toISOString(),
          status: "sending",
          failure: null,
          mentions: input.mentions,
          confirmBroadcast: input.confirmBroadcast,
          replyToId: input.replyToId,
          voiceMessage: input.voiceMessage,
          stickerId: input.stickerId ?? null,
        };
        queryClient.setQueryData<PendingMessage[]>(
          pendingKey,
          exists
            ? current.map((entry) =>
                entry.clientMessageId === input.clientMessageId
                  ? { ...entry, status: "sending", failure: null }
                  : entry,
              )
            : [...current, next],
        );
        // Only a loaded list needs its in-flight refetch stopped (it could overwrite the stored copy that
        // joins it). Cancelling the very first load would leave the list pending with nothing to retry it.
        const loaded = queryClient
          .getQueriesData({ queryKey: messagesKey })
          .some(([, data]) => data !== undefined);
        if (loaded) await queryClient.cancelQueries({ queryKey: messagesKey });
      },
      onSuccess: (message: ChatMessage, input) => {
        queryClient.setQueriesData<ChatMessagesCache>(
          { queryKey: messagesKey },
          (cache) => (cache ? appendToNewest(cache, message) : cache),
        );
        const landed = queryClient
          .getQueryCache()
          .findAll({ queryKey: messagesKey })
          .some(
            (query) =>
              query.isActive() &&
              (query.state.data as ChatMessagesCache | undefined)?.pages.some(
                (page) => page.items.some((item) => item.id === message.id),
              ),
          );
        // Sent from an older window the message has no window on screen to join yet: the bubble stays, marked stored,
        // until a window holds the copy (the list hides a pending entry the history holds) or the channel is left.
        const entries = readPending(queryClient, pendingKey);
        queryClient.setQueryData<PendingMessage[]>(
          pendingKey,
          landed
            ? entries.filter(
                (entry) => entry.clientMessageId !== input.clientMessageId,
              )
            : entries.map((entry) =>
                entry.clientMessageId === input.clientMessageId
                  ? { ...entry, storedMessageId: message.id }
                  : entry,
              ),
        );
        // The message is stored (and shown): its files go to it now, even if one of them fails later.
        const files = pendingFiles.get(input.clientMessageId);
        if (files) {
          pendingFiles.delete(input.clientMessageId);
          enqueueUploads({ queryClient, service, workspaceId }, message, files);
        }
        // A conversation's list row shows its newest message: it moves in the cache, the list is not read again.
        touchConversation(queryClient, workspaceId, channelId, {
          sequence: message.sequence,
          authorId: message.authorId,
          kind: message.kind,
          text: message.content,
          createdAt: message.createdAt,
        });
      },
      onError: (error, input) => {
        const failure: ChatFailure = chatFailureOf(error);
        queryClient.setQueryData<PendingMessage[]>(
          pendingKey,
          readPending(queryClient, pendingKey).map((entry) =>
            entry.clientMessageId === input.clientMessageId
              ? {
                  ...entry,
                  status: "failed",
                  failure: failure.retryable ? "retryable" : "refused",
                  retryAfterSeconds: failure.retryAfterSeconds,
                  limit: failure.limit,
                }
              : entry,
          ),
        );
      },
    });

    /** Starts a send; returns the clientMessageId so a retry can reuse it. */
    function send(
      content: string,
      replyToId?: string | null,
      mentionPayload?: ChatMentionPayload,
      files?: readonly File[],
    ): string {
      const clientMessageId = newClientMessageId();
      if (files && files.length > 0) {
        pendingFiles.set(clientMessageId, files);
      }
      mutation.mutate({
        clientMessageId,
        content,
        replyToId,
        mentions: mentionPayload?.mentions,
        confirmBroadcast: mentionPayload?.confirmBroadcast,
        voiceMessage: (files ?? []).some((file) => voiceFactsOf(file) !== null),
      });
      return clientMessageId;
    }

    /** Sends a Notrelix sticker alone (UC-CHT-I06); returns the clientMessageId so a retry can reuse it. */
    function sendSticker(stickerId: string, replyToId?: string | null): string {
      const clientMessageId = newClientMessageId();
      mutation.mutate({
        clientMessageId,
        content: "",
        replyToId,
        stickerId,
      });
      return clientMessageId;
    }

    /** Sends again the failed entry with the same clientMessageId. */
    function retry(entry: PendingMessage): void {
      mutation.mutate({
        clientMessageId: entry.clientMessageId,
        content: entry.content,
        replyToId: entry.replyToId,
        mentions: entry.mentions,
        confirmBroadcast: entry.confirmBroadcast,
        voiceMessage: entry.voiceMessage,
        stickerId: entry.stickerId,
      });
    }

    /** Drops a pending entry the user no longer wants to send. */
    function discard(clientMessageId: string): void {
      pendingFiles.delete(clientMessageId);
      queryClient.setQueryData<PendingMessage[]>(
        pendingKey,
        readPending(queryClient, pendingKey).filter(
          (entry) => entry.clientMessageId !== clientMessageId,
        ),
      );
    }

    /** Drops the stored sends whose bubble still waits for a window: on leaving the channel, or once a window holds them. */
    function discardStored(onlyIn?: ReadonlySet<string>): void {
      const entries = readPending(queryClient, pendingKey);
      const kept = entries.filter(
        (entry) =>
          entry.storedMessageId === undefined ||
          (onlyIn !== undefined && !onlyIn.has(entry.storedMessageId)),
      );
      if (kept.length !== entries.length) {
        queryClient.setQueryData<PendingMessage[]>(pendingKey, kept);
      }
    }

    return {
      send,
      sendSticker,
      retry,
      discard,
      discardStored,
      isPending: mutation.isPending,
    };
  }

  /** Edit of the caller's own message; a stale version refetches the history (412). */
  function useEditMessage(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    const messagesKey = chatQueryKeys.messages(workspaceId, channelId);
    return useMutation({
      mutationFn: (input: {
        messageId: string;
        content: string;
        expectedVersion: number;
        mentions?: readonly ChatMentionInput[];
        confirmBroadcast?: boolean;
      }) =>
        service.editMessage(workspaceId, input.messageId, {
          content: input.content,
          expectedVersion: input.expectedVersion,
          mentions: input.mentions,
          confirmBroadcast: input.confirmBroadcast,
        }),
      onSuccess: (message: ChatMessage) => {
        queryClient.setQueriesData<ChatMessagesCache>(
          { queryKey: messagesKey },
          (cache) => (cache ? replaceMessage(cache, message) : cache),
        );
      },
      onError: (error) => {
        if (chatFailureOf(error).kind === "stale") {
          void queryClient.invalidateQueries({ queryKey: messagesKey });
        }
      },
    });
  }

  /** Delete of the caller's own message, which leaves a tombstone (412 refetches). */
  function useDeleteMessage(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    const messagesKey = chatQueryKeys.messages(workspaceId, channelId);
    return useMutation({
      mutationFn: (input: { messageId: string; expectedVersion: number }) =>
        service.deleteMessage(
          workspaceId,
          input.messageId,
          input.expectedVersion,
        ),
      onSuccess: (_result, input) => {
        const deletedAt = new Date().toISOString();
        queryClient.setQueriesData<ChatMessagesCache>(
          { queryKey: messagesKey },
          (cache) =>
            cache ? tombstoneMessage(cache, input.messageId, deletedAt) : cache,
        );
      },
      onError: (error) => {
        if (chatFailureOf(error).kind === "stale") {
          void queryClient.invalidateQueries({ queryKey: messagesKey });
        }
      },
    });
  }

  /**
   * Moderator delete (UC-CHT-H03): removes another person's message with a reason. The tombstone shows it was removed by a
   * moderator, so the history is read again rather than patched.
   */
  function useModerateMessage(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    const messagesKey = chatQueryKeys.messages(workspaceId, channelId);
    return useMutation({
      mutationFn: (input: {
        messageId: string;
        reason: string;
        expectedVersion: number;
      }) =>
        service.moderateDeleteMessage(workspaceId, input.messageId, {
          reason: input.reason,
          expectedVersion: input.expectedVersion,
        }),
      onSuccess: () => {
        void queryClient.invalidateQueries({ queryKey: messagesKey });
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.pins(workspaceId, channelId),
        });
      },
      onError: (error) => {
        if (chatFailureOf(error).kind === "stale") {
          void queryClient.invalidateQueries({ queryKey: messagesKey });
        }
      },
    });
  }

  // ─── Channel permissions (UC-CHT-H01) ──────────────────────────────────────

  /** The overrides of a channel (a read any member who sees the channel may do). */
  function useChannelPermissions(
    workspaceId: string,
    channelId: string | undefined,
    enabled = true,
  ) {
    return useQuery({
      queryKey: chatQueryKeys.permissions(workspaceId, channelId ?? ""),
      queryFn: () => service.getChannelPermissions(workspaceId, channelId!),
      staleTime: CHANNEL_STALE_MS,
      enabled: enabled && Boolean(channelId) && workspaceId.length > 0,
    });
  }

  /**
   * Replaces the whole set (entries) or clears it (an empty set sends the clear). The answer carries the new version, which
   * seeds the permissions cache; the channel views are read again because the capabilities and the version moved.
   */
  function useSetChannelPermissions(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    const key = chatQueryKeys.permissions(workspaceId, channelId);
    return useMutation({
      mutationFn: (input: {
        entries: readonly ChatPermissionEntry[];
        expectedVersion: number;
      }) =>
        input.entries.length === 0
          ? service.clearChannelPermissions(
              workspaceId,
              channelId,
              input.expectedVersion,
            )
          : service.setChannelPermissions(workspaceId, channelId, input),
      onSuccess: (result) => {
        queryClient.setQueryData(key, result);
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        });
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channels(workspaceId),
        });
      },
      onError: (error) => {
        if (chatFailureOf(error).kind === "stale") {
          void queryClient.invalidateQueries({ queryKey: key });
        }
      },
    });
  }

  // ─── Retention and export (UC-CHT-H05, H06) ────────────────────────────────

  /** The Workspace retention rule (any member reads it; `canChange` is the Owner). */
  function useRetention(workspaceId: string, enabled = true) {
    return useQuery({
      queryKey: chatQueryKeys.retention(workspaceId),
      queryFn: () => service.getRetention(workspaceId),
      staleTime: CHANNEL_STALE_MS,
      enabled: enabled && workspaceId.length > 0,
    });
  }

  /** Sets the rule; the answer carries the new version and seeds the cache; a stale version reads the rule again. */
  function useSetRetention(workspaceId: string) {
    const queryClient = useQueryClient();
    const key = chatQueryKeys.retention(workspaceId);
    return useMutation({
      mutationFn: (input: {
        retentionDays: number | null;
        mode: ChatRetentionMode;
        expectedVersion: number;
      }) => service.setRetention(workspaceId, input),
      onSuccess: (result) => {
        queryClient.setQueryData(key, result);
      },
      onError: (error) => {
        if (chatFailureOf(error).kind === "stale") {
          void queryClient.invalidateQueries({ queryKey: key });
        }
      },
    });
  }

  /** Asks for an export; the queued job seeds its status cache, which the status hook then polls. */
  function useCreateExport(workspaceId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: {
        subjectUserId: string;
        rangeFrom?: string | null;
        rangeTo?: string | null;
      }) => service.createExport(workspaceId, input),
      onSuccess: (job) => {
        queryClient.setQueryData(
          chatQueryKeys.chatExport(workspaceId, job.id),
          job,
        );
      },
    });
  }

  /** The status of an export, polled every few seconds while it is queued or running. */
  function useExport(workspaceId: string, exportId: string | null) {
    return useQuery({
      queryKey: chatQueryKeys.chatExport(workspaceId, exportId ?? ""),
      queryFn: () => service.getExport(workspaceId, exportId!),
      enabled: Boolean(exportId) && workspaceId.length > 0,
      refetchInterval: (query) => {
        const status = query.state.data?.status;
        return status === "queued" || status === "running" ? 3000 : false;
      },
    });
  }

  /** Reads the export file for saving (permission checked on every request, never cached). */
  function useDownloadExport(workspaceId: string) {
    return useMutation({
      mutationFn: (exportId: string) =>
        service.getExportContent(workspaceId, exportId),
    });
  }

  // ─── Read state ────────────────────────────────────────────────────────────

  /**
   * Mark read (UC-CHT-D02). The boundary only moves forward: a candidate at or
   * below the cached or the already-sent boundary is not sent at all. The unread
   * badge drops at once; the request is held for READ_DEBOUNCE_MS so a stream of
   * new messages sends one boundary, and goes out early when the page is left
   * (blur, hidden, pagehide) or the list unmounts.
   */
  function useMarkRead(workspaceId: string) {
    const queryClient = useQueryClient();
    const unreadKey = chatQueryKeys.unread(workspaceId);
    /** The highest boundary this hook has queued or sent per channel (the cache may lag behind). */
    const sentRef = useRef(new Map<string, number>());
    /** Boundaries waiting for the debounce, by channel. */
    const queuedRef = useRef(new Map<string, number>());
    const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

    const mutation = useMutation({
      mutationFn: (input: { spaceId: string; upToSequence: number }) =>
        service.markRead(workspaceId, input.spaceId, input.upToSequence),
      onSuccess: (boundary) => {
        queryClient.setQueryData<ChatUnreadSummary>(unreadKey, (summary) =>
          summary
            ? {
                ...summary,
                spaces: summary.spaces.map((row) =>
                  row.spaceId === boundary.spaceId
                    ? {
                        ...row,
                        readSequence: nextReadBoundary(
                          row.readSequence,
                          boundary.readSequence,
                        ),
                      }
                    : row,
                ),
              }
            : summary,
        );
      },
      onError: () => {
        void queryClient.invalidateQueries({ queryKey: unreadKey });
      },
    });

    /** Sends the queued boundaries now. */
    function flush(): void {
      if (timerRef.current !== null) {
        clearTimeout(timerRef.current);
        timerRef.current = null;
      }
      const queued = [...queuedRef.current];
      queuedRef.current.clear();
      for (const [spaceId, upToSequence] of queued) {
        mutation.mutate({ spaceId, upToSequence });
      }
    }
    const flushRef = useRef(flush);
    flushRef.current = flush;

    useEffect(() => {
      const stop = lifecycle.onHidden(() => flushRef.current());
      return () => {
        stop();
        flushRef.current();
      };
    }, []);

    /** Reports the sequence the user has seen; a no-op when it would not move the boundary. */
    function markRead(spaceId: string, upToSequence: number): boolean {
      const summary = queryClient.getQueryData<ChatUnreadSummary>(unreadKey);
      const row = summary?.spaces.find((entry) => entry.spaceId === spaceId);
      const known = {
        cached: row?.readSequence ?? 0,
        sent: sentRef.current.get(spaceId) ?? 0,
      };
      if (!shouldReportRead(upToSequence, known)) return false;
      sentRef.current.set(spaceId, nextReadBoundary(known.sent, upToSequence));
      queuedRef.current.set(
        spaceId,
        nextReadBoundary(queuedRef.current.get(spaceId) ?? 0, upToSequence),
      );
      // The badge does not wait for the request.
      let unreadNow: number | null = null;
      queryClient.setQueryData<ChatUnreadSummary>(unreadKey, (current) =>
        current
          ? {
              ...current,
              spaces: current.spaces.map((entry) => {
                if (entry.spaceId !== spaceId) return entry;
                const next = unreadAfterRead(entry, upToSequence);
                unreadNow = next.unreadCount;
                return next;
              }),
            }
          : current,
      );
      if (unreadNow !== null) {
        setConversationUnread(queryClient, workspaceId, spaceId, unreadNow);
      }
      timerRef.current ??= setTimeout(
        () => flushRef.current(),
        READ_DEBOUNCE_MS,
      );
      return true;
    }

    const unreadFromMutation = useMutation({
      mutationFn: (input: { spaceId: string; fromSequence: number }) =>
        service.markUnreadFrom(workspaceId, input.spaceId, input.fromSequence),
      onSuccess: (boundary) => {
        // The server lowered the boundary: the next read from this client is a real forward move again.
        sentRef.current.set(boundary.spaceId, boundary.readSequence);
        queryClient.setQueryData<ChatUnreadSummary>(unreadKey, (summary) =>
          summary
            ? {
                ...summary,
                spaces: summary.spaces.map((row) =>
                  row.spaceId === boundary.spaceId
                    ? { ...row, readSequence: boundary.readSequence }
                    : row,
                ),
              }
            : summary,
        );
      },
      // The counts and the first unread message come from the server, not from a local guess.
      onSettled: () => queryClient.invalidateQueries({ queryKey: unreadKey }),
    });

    /**
     * Mark unread from a message (UC-CHT-I07): drops what this client queued for the space, so a late read cannot undo it, and
     * moves the caller's own boundary back. Rejects when the server refuses; the caller shows the notice.
     */
    function markUnreadFrom(
      spaceId: string,
      fromSequence: number,
    ): Promise<unknown> {
      queuedRef.current.delete(spaceId);
      return unreadFromMutation.mutateAsync({ spaceId, fromSequence });
    }

    return {
      markRead,
      markUnreadFrom,
      flush,
      isPending: mutation.isPending,
      unreadFromPending: unreadFromMutation.isPending,
    };
  }

  /** Mark every channel as read (UC-CHT-D07). */
  function useMarkAllRead(workspaceId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: () => service.markAllRead(workspaceId),
      onSuccess: (summary) => {
        queryClient.setQueryData(chatQueryKeys.unread(workspaceId), summary);
      },
    });
  }

  /** Mute or set the notification level of a channel (UC-CHT-D05, D06). */
  function useSetNotificationLevel(workspaceId: string) {
    const queryClient = useQueryClient();
    const unreadKey = chatQueryKeys.unread(workspaceId);
    return useMutation({
      mutationFn: (input: {
        spaceId: string;
        level: ChatNotificationLevel;
        mutedUntil?: string | null;
      }) =>
        service.setNotificationLevel(workspaceId, input.spaceId, {
          level: input.level,
          mutedUntil: input.mutedUntil ?? null,
        }),
      onMutate: async (input) => {
        await queryClient.cancelQueries({ queryKey: unreadKey });
        queryClient.setQueryData<ChatUnreadSummary>(unreadKey, (summary) =>
          summary
            ? {
                ...summary,
                spaces: summary.spaces.map((row) =>
                  row.spaceId === input.spaceId
                    ? {
                        ...row,
                        notificationLevel: input.level,
                        muted: input.level === "none",
                      }
                    : row,
                ),
              }
            : summary,
        );
      },
      onSuccess: (_result, input) => {
        // The open channel reads its detail first, which sits outside the channels key.
        queryClient.setQueryData<ChatChannelDetail>(
          chatQueryKeys.channel(workspaceId, input.spaceId),
          (detail) =>
            detail
              ? {
                  ...detail,
                  channel: {
                    ...detail.channel,
                    notificationLevel: input.level,
                  },
                }
              : detail,
        );
        void queryClient.invalidateQueries({ queryKey: unreadKey });
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channels(workspaceId),
        });
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, input.spaceId),
        });
      },
    });
  }

  // ─── Channel writes ────────────────────────────────────────────────────────

  function refreshChannels(queryClient: QueryClient, workspaceId: string) {
    void queryClient.invalidateQueries({
      queryKey: chatQueryKeys.channels(workspaceId),
    });
    void queryClient.invalidateQueries({
      queryKey: chatQueryKeys.browse(workspaceId),
    });
    void queryClient.invalidateQueries({
      queryKey: chatQueryKeys.unread(workspaceId),
    });
  }

  /** Create a channel. Each call names itself with a fresh Idempotency-Key. */
  function useCreateChannel(workspaceId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: ChatCreateChannelInput) =>
        service.createChannel(workspaceId, input, newClientMessageId()),
      onSuccess: () => refreshChannels(queryClient, workspaceId),
    });
  }

  function useUpdateChannel(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: ChatUpdateChannelInput) =>
        service.updateChannel(workspaceId, channelId, input),
      onSuccess: (channel: ChatChannel) => {
        queryClient.setQueryData<ChatChannelDetail>(
          chatQueryKeys.channel(workspaceId, channelId),
          (detail) => (detail ? { ...detail, channel } : detail),
        );
        refreshChannels(queryClient, workspaceId);
      },
    });
  }

  function useArchiveChannel(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: { archived: boolean; expectedVersion: number }) =>
        service.archiveChannel(workspaceId, channelId, input),
      onSuccess: () => {
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        });
        refreshChannels(queryClient, workspaceId);
      },
    });
  }

  /** Restore a deleted channel; the id and its version are passed per call (the list restores one row at a time). */
  function useRestoreChannel(workspaceId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: { channelId: string; expectedVersion: number }) =>
        service.restoreChannel(
          workspaceId,
          input.channelId,
          input.expectedVersion,
        ),
      // The deleted list lives under the channels key, so this reloads it and the sidebar together.
      onSuccess: () => refreshChannels(queryClient, workspaceId),
      // A stale version or a missing row means the list is out of date: reload it too.
      onError: () =>
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.deleted(workspaceId),
        }),
    });
  }

  /** Join a public channel; the id is passed per call (the sidebar joins one it is not in). */
  function useJoinChannel(workspaceId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (channelId: string) =>
        service.joinChannel(workspaceId, channelId),
      onSuccess: (_channel, channelId) => {
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        });
        refreshChannels(queryClient, workspaceId);
      },
    });
  }

  function useAddMembers(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (userIds: readonly string[]) =>
        service.addMembers(workspaceId, channelId, userIds),
      onSuccess: () => {
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        });
        // The people just added are in the space now: the picker and its warnings follow.
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.mentionables(workspaceId, channelId),
        });
      },
    });
  }

  /**
   * Leave the channel (the caller's own id) or remove another member (UC-CHT-A07). The channel, its messages and its
   * mention offers of the person who loses access are dropped from this client when it is the caller.
   */
  function useRemoveMember(
    workspaceId: string,
    channelId: string,
    viewerId: string,
  ) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (userId: string) =>
        service.removeMember(workspaceId, channelId, userId),
      onSuccess: (_result, userId) => {
        if (userId === viewerId) {
          queryClient.removeQueries({
            queryKey: chatQueryKeys.messages(workspaceId, channelId),
          });
        }
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        });
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.mentionables(workspaceId, channelId),
        });
        refreshChannels(queryClient, workspaceId);
      },
    });
  }

  /** Make a member a manager, or a manager a member (UC-CHT-A07); the member list follows. */
  function useSetMemberRole(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: { userId: string; role: "manager" | "member" }) =>
        service.setMemberRole(workspaceId, channelId, input.userId, input.role),
      onSuccess: () => {
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        });
        refreshChannels(queryClient, workspaceId);
      },
    });
  }

  /** Delete the channel (soft delete with a recovery window); the expected version travels with the call. */
  function useDeleteChannel(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (expectedVersion: number) =>
        service.deleteChannel(workspaceId, channelId, expectedVersion),
      onSuccess: () => {
        queryClient.removeQueries({
          queryKey: chatQueryKeys.messages(workspaceId, channelId),
        });
        queryClient.removeQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        });
        refreshChannels(queryClient, workspaceId);
      },
    });
  }

  // ─── Threads ───────────────────────────────────────────────────────────────

  /**
   * The replies of one thread, paged forward by thread sequence (the root
   * rides on the first page). Every loaded page refreshes the reply count of
   * the thread in the channel's client-side count projection.
   */
  function useThreadReplies(workspaceId: string, rootId: string | undefined) {
    const queryClient = useQueryClient();
    return useInfiniteQuery<
      ChatThreadRepliesPage,
      Error,
      InfiniteData<ChatThreadRepliesPage, ChatThreadCursor>,
      QueryKey,
      ChatThreadCursor
    >({
      queryKey: chatQueryKeys.thread(workspaceId, rootId ?? ""),
      queryFn: async ({ pageParam }) => {
        const page = await service.listThreadReplies(
          workspaceId,
          rootId!,
          pageParam,
          CHAT_LIMITS.pageSize,
        );
        seedThreadCount(queryClient, workspaceId, page.thread);
        return page;
      },
      initialPageParam: {} as ChatThreadCursor,
      getNextPageParam: (
        last: ChatThreadRepliesPage,
      ): ChatThreadCursor | undefined => {
        const tail = last.items[last.items.length - 1];
        return last.hasNewer && tail
          ? { after: tail.threadSequence ?? undefined }
          : undefined;
      },
      enabled: workspaceId.length > 0 && Boolean(rootId),
      staleTime: CHANNEL_STALE_MS,
    });
  }

  /**
   * The reply counts of the channel's threads (client-side projection). The
   * server's thread summary is read with the replies, and the realtime stream
   * keeps the count moving after that.
   */
  function useThreadCounts(workspaceId: string, channelId: string) {
    return useQuery<ThreadCounts>({
      queryKey: chatQueryKeys.threadCounts(workspaceId, channelId),
      queryFn: () => ({}),
      initialData: {},
      staleTime: Infinity,
      gcTime: Infinity,
      enabled: false,
    });
  }

  /**
   * Sends a reply in a thread. The stored reply joins the open thread, bumps
   * its root's count and, when the author also sent it to the channel, joins
   * the channel history. The realtime frame of the same reply is deduplicated by id.
   */
  function useReplyInThread(workspaceId: string, rootId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: {
        content: string;
        alsoSendToChannel: boolean;
        clientMessageId?: string;
        mentions?: readonly ChatMentionInput[];
        confirmBroadcast?: boolean;
        /** Sent to the reply once it is stored. */
        files?: readonly File[];
      }) =>
        service.replyInThread(workspaceId, rootId, {
          content: input.content,
          clientMessageId: input.clientMessageId ?? newClientMessageId(),
          alsoSendToChannel: input.alsoSendToChannel,
          mentions: input.mentions,
          confirmBroadcast: input.confirmBroadcast,
          voiceMessage: (input.files ?? []).some(
            (file) => voiceFactsOf(file) !== null,
          ),
        }),
      onSuccess: (reply: ChatMessage, input) => {
        applyStoredReply(queryClient, workspaceId, reply);
        enqueueUploads(
          { queryClient, service, workspaceId },
          reply,
          input.files ?? [],
        );
      },
    });
  }

  /** Follow, mute or unfollow a thread (the state comes back in the thread summary). */
  function useFollowThread(workspaceId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: {
        threadId: string;
        following: boolean;
        muted: boolean;
      }) =>
        service.setThreadFollow(workspaceId, input.threadId, {
          following: input.following,
          muted: input.muted,
        }),
      onSuccess: (state, input) => {
        queryClient.setQueryData(
          chatQueryKeys.thread(workspaceId, input.threadId),
          (data: unknown) =>
            patchThreadSummary(data, (summary: ChatThreadSummary) => ({
              ...summary,
              following: state.following,
              muted: state.muted,
              unreadReplies: state.following ? summary.unreadReplies : 0,
            })),
        );
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.followedThreads(workspaceId),
        });
      },
    });
  }

  /** Moves the read pointer of a followed thread to its newest reply (the count left comes back). */
  function useMarkThreadRead(workspaceId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: { threadId: string; upToReplySequence: number }) =>
        service.markThreadRead(
          workspaceId,
          input.threadId,
          input.upToReplySequence,
        ),
      onSuccess: (result, input) => {
        queryClient.setQueryData(
          chatQueryKeys.thread(workspaceId, input.threadId),
          (data: unknown) =>
            patchThreadSummary(data, (summary: ChatThreadSummary) => ({
              ...summary,
              unreadReplies: result.unreadReplies,
            })),
        );
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.followedThreads(workspaceId),
        });
      },
    });
  }

  /** The threads the caller follows, paged by the server's cursor (most recent reply first). */
  function useFollowedThreads(workspaceId: string, enabled: boolean) {
    const queryClient = useQueryClient();
    return useInfiniteQuery<
      ChatFollowedThreadPage,
      Error,
      InfiniteData<ChatFollowedThreadPage, string | null>,
      QueryKey,
      string | null
    >({
      queryKey: chatQueryKeys.followedThreads(workspaceId),
      queryFn: async ({ pageParam }) => {
        const page = await service.listFollowedThreads(
          workspaceId,
          pageParam,
          CHAT_LIMITS.pageSize,
        );
        for (const entry of page.items) {
          seedThreadCount(queryClient, workspaceId, entry.thread);
        }
        return page;
      },
      initialPageParam: null,
      getNextPageParam: (last: ChatFollowedThreadPage) =>
        last.nextCursor ?? undefined,
      enabled: enabled && workspaceId.length > 0,
      staleTime: CHANNEL_STALE_MS,
    });
  }

  // ─── Search (UC-CHT-H07) ─────────────────────────────────────────────────────

  /**
   * The hits of one search, newest first, paged by the server's cursor. Always asks the server again (no stale time, a short cache
   * life) so a removal or a delete shows at the next search; a failure is not retried here, the panel offers the retry. The results are
   * never persisted by the host (the key carries the typed text).
   */
  function useSearchMessages(
    workspaceId: string,
    filters: ChatSearchFilters,
    enabled: boolean,
  ) {
    const clean = canonicalFilters(filters);
    return useInfiniteQuery<
      ChatSearchPage,
      Error,
      InfiniteData<ChatSearchPage, string | null>,
      QueryKey,
      string | null
    >({
      queryKey: chatQueryKeys.search(workspaceId, clean),
      queryFn: ({ pageParam, signal }) =>
        service.searchMessages(
          workspaceId,
          clean,
          pageParam,
          CHAT_SEARCH_LIMITS.pageSize,
          signal,
        ),
      initialPageParam: null,
      getNextPageParam: (last: ChatSearchPage) => last.nextCursor ?? undefined,
      enabled: enabled && workspaceId.length > 0,
      staleTime: 0,
      gcTime: 30_000,
      retry: false,
      refetchOnWindowFocus: false,
    });
  }

  // ─── Pins ──────────────────────────────────────────────────────────────────

  /**
   * The pins of one channel, newest first. A channel holds at most 50 pins, so
   * the first page is the whole set the header and the toolbar need.
   */
  function usePins(workspaceId: string, channelId: string) {
    return useInfiniteQuery<
      ChatPinPage,
      Error,
      InfiniteData<ChatPinPage, string | null>,
      QueryKey,
      string | null
    >({
      queryKey: chatQueryKeys.pins(workspaceId, channelId),
      queryFn: ({ pageParam }) =>
        service.listPins(
          workspaceId,
          channelId,
          pageParam,
          CHAT_LIMITS.pageSize,
        ),
      initialPageParam: null,
      getNextPageParam: (last: ChatPinPage) => last.nextCursor ?? undefined,
      enabled: workspaceId.length > 0 && channelId.length > 0,
      staleTime: CHANNEL_STALE_MS,
    });
  }

  /** Pins or unpins a message; the pin list of the channel is read again after the change. */
  function usePinMessage(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: async (input: { messageId: string; pinned: boolean }) => {
        if (input.pinned)
          await service.pinMessage(workspaceId, input.messageId);
        else await service.unpinMessage(workspaceId, input.messageId);
      },
      onSuccess: () => {
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.pins(workspaceId, channelId),
        });
      },
    });
  }

  // ─── Reactions ─────────────────────────────────────────────────────────────

  /** Who reacted to a message with one emoji (or any emoji), earliest first. */
  function useReactors(
    workspaceId: string,
    messageId: string | undefined,
    kind: string | undefined,
    enabled: boolean,
  ) {
    return useInfiniteQuery<
      ChatReactorPage,
      Error,
      InfiniteData<ChatReactorPage, string | null>,
      QueryKey,
      string | null
    >({
      queryKey: [
        ...chatQueryKeys.all(workspaceId),
        "reactors",
        messageId ?? "",
        kind ?? "",
      ],
      queryFn: ({ pageParam }) =>
        service.listReactors(workspaceId, messageId!, {
          kind,
          cursor: pageParam,
          limit: CHAT_LIMITS.pageSize,
        }),
      initialPageParam: null,
      getNextPageParam: (last: ChatReactorPage) => last.nextCursor ?? undefined,
      enabled: enabled && workspaceId.length > 0 && Boolean(messageId),
      staleTime: CHANNEL_STALE_MS,
    });
  }

  /**
   * Adds or removes the caller's palette reaction. The summary of the message
   * changes at once in every loaded cache (channel, thread, pins) and is put
   * back when the server refuses it; the server's answer then replaces the guess.
   */
  function useReaction(workspaceId: string) {
    const queryClient = useQueryClient();
    const scope = chatQueryKeys.all(workspaceId);
    return useMutation({
      mutationFn: (input: { messageId: string; kind: string; add: boolean }) =>
        input.add
          ? service.addReaction(workspaceId, input.messageId, input.kind)
          : service.removeReaction(workspaceId, input.messageId, input.kind),
      onMutate: async (input) => {
        await queryClient.cancelQueries({ queryKey: scope });
        const snapshot = queryClient.getQueriesData({ queryKey: scope });
        queryClient.setQueriesData({ queryKey: scope }, (data: unknown) =>
          patchMessageInData(data, input.messageId, (message) => ({
            ...message,
            reactions: toggleReaction(
              message.reactions ?? [],
              input.kind,
              input.add,
            ),
          })),
        );
        return { snapshot };
      },
      onError: (_error, _input, context) => {
        for (const [key, data] of context?.snapshot ?? []) {
          queryClient.setQueryData(key, data);
        }
      },
      onSuccess: (result) => {
        queryClient.setQueriesData({ queryKey: scope }, (data: unknown) =>
          patchMessageInData(data, result.messageId, (message) => ({
            ...message,
            reactions: result.reactions,
          })),
        );
      },
    });
  }

  // ─── Attachments (UC-CHT-G08) ──────────────────────────────────────────────

  /** The files on their way to stored messages: uploading, queued or failed (client-only). */
  function useUploads(workspaceId: string) {
    return useQuery<ChatUploadItem[]>({
      queryKey: chatQueryKeys.uploads(workspaceId),
      queryFn: () => [],
      initialData: [],
      staleTime: Infinity,
      gcTime: Infinity,
      enabled: false,
    });
  }

  /** Retry or dismiss one file's upload, and remove a stored file of the caller's own message. */
  function useAttachmentActions(workspaceId: string) {
    const queryClient = useQueryClient();
    const ctx: UploadContext = { queryClient, service, workspaceId };
    const remove = useMutation({
      mutationFn: (input: { messageId: string; attachmentId: string }) =>
        service.deleteAttachment(
          workspaceId,
          input.messageId,
          input.attachmentId,
        ),
      onSuccess: (_result, input) =>
        detachFromCachedMessage(ctx, input.messageId, input.attachmentId),
      onError: (error, input) => {
        // A file that is already gone is gone here too.
        if (chatFailureOf(error).kind === "not-found") {
          detachFromCachedMessage(ctx, input.messageId, input.attachmentId);
        }
      },
    });
    return {
      retry: (uploadId: string) => retryUpload(ctx, uploadId),
      dismiss: (uploadId: string) => dismissUpload(ctx, uploadId),
      cancel: (uploadId: string) => cancelUpload(ctx, uploadId),
      remove,
    };
  }

  /**
   * The preview of a Board item or Page link, resolved with the viewer's own access (UC-CHT-G05). Read on render, never
   * stored on the message; a link nobody can view comes back generic, a failed read is an error the chip shows plainly.
   */
  function useLinkPreview(
    workspaceId: string,
    ref: ChatLinkRef,
    enabled = true,
  ) {
    return useQuery({
      queryKey: chatQueryKeys.linkPreview(workspaceId, linkRefKey(ref)),
      queryFn: ({ signal }) =>
        service.resolveLink(workspaceId, ref, { signal }),
      enabled: enabled && workspaceId.length > 0,
      staleTime: CHANNEL_STALE_MS,
      retry: false,
    });
  }

  // ─── Linked resource (UC-CHT-H10) ──────────────────────────────────────────

  function invalidateLinkViews(
    queryClient: QueryClient,
    workspaceId: string,
    channelId: string,
  ) {
    void queryClient.invalidateQueries({
      queryKey: chatQueryKeys.channel(workspaceId, channelId),
    });
    void queryClient.invalidateQueries({
      queryKey: chatQueryKeys.channels(workspaceId),
    });
    void queryClient.invalidateQueries({
      queryKey: chatQueryKeys.allLinkedChannels(workspaceId),
    });
  }

  /**
   * The channels the caller can see that are linked to one Board or Page: the "Discuss" side of a link. Empty when the caller
   * cannot view the resource or nothing is linked. Disabled without a resource (a host page that has not loaded yet).
   */
  function useLinkedChannels(
    workspaceId: string,
    resource: { kind: ChatLinkKind; resourceId: string } | null | undefined,
  ) {
    return useQuery({
      queryKey: chatQueryKeys.linkedChannels(
        workspaceId,
        resource?.kind ?? "",
        resource?.resourceId ?? "",
      ),
      queryFn: () =>
        service.listLinkedChannels(
          workspaceId,
          resource!.kind,
          resource!.resourceId,
        ),
      enabled: workspaceId.length > 0 && Boolean(resource),
      staleTime: CHANNEL_STALE_MS,
      retry: false,
    });
  }

  /** Links the channel (manager); the answer is the channel with its link, so the views and reverse lists are read again. */
  function useLinkChannel(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (input: ChatLinkChannelInput) =>
        service.linkChannel(workspaceId, channelId, input),
      onSuccess: () => invalidateLinkViews(queryClient, workspaceId, channelId),
      onError: (error) => {
        if (chatFailureOf(error).kind === "stale") {
          invalidateLinkViews(queryClient, workspaceId, channelId);
        }
      },
    });
  }

  /** Removes the link (manager); the resource is not touched. */
  function useUnlinkChannel(workspaceId: string, channelId: string) {
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (expectedVersion: number) =>
        service.unlinkChannel(workspaceId, channelId, expectedVersion),
      onSuccess: () => invalidateLinkViews(queryClient, workspaceId, channelId),
      onError: (error) => {
        if (chatFailureOf(error).kind === "stale") {
          invalidateLinkViews(queryClient, workspaceId, channelId);
        }
      },
    });
  }

  /** The bytes of one file, read with the session (the inline preview of an image). */
  function useAttachmentContent(
    workspaceId: string,
    messageId: string,
    attachmentId: string,
    enabled = true,
  ) {
    return useQuery({
      queryKey: chatQueryKeys.attachmentContent(
        workspaceId,
        messageId,
        attachmentId,
      ),
      queryFn: () =>
        service.getAttachmentContent(workspaceId, messageId, attachmentId),
      enabled,
      staleTime: Infinity,
      gcTime: 5 * 60_000,
      retry: false,
    });
  }

  /** Reads the bytes of a file for saving (permission checked on every request, never cached). */
  function useDownloadAttachment(workspaceId: string) {
    return useMutation({
      mutationFn: (input: { messageId: string; attachmentId: string }) =>
        service.getAttachmentContent(
          workspaceId,
          input.messageId,
          input.attachmentId,
        ),
    });
  }

  return {
    service,
    ...createConversationHooks(service),
    ...createChannelGroupHooks(service),
    useUploads,
    useAttachmentActions,
    useAttachmentContent,
    useDownloadAttachment,
    useLinkPreview,
    useLinkedChannels,
    useLinkChannel,
    useUnlinkChannel,
    useChannels,
    useChannelGroups,
    useBrowseChannels,
    useDeletedChannels,
    useRestoreChannel,
    useChannel,
    useUnreadSummary,
    useMessages,
    usePendingSends,
    useMentionables,
    useSendMessage,
    useEditMessage,
    useDeleteMessage,
    useModerateMessage,
    useChannelPermissions,
    useSetChannelPermissions,
    useRetention,
    useSetRetention,
    useCreateExport,
    useExport,
    useDownloadExport,
    useMarkRead,
    useMarkAllRead,
    useSetNotificationLevel,
    useCreateChannel,
    useUpdateChannel,
    useArchiveChannel,
    useJoinChannel,
    useAddMembers,
    useRemoveMember,
    useSetMemberRole,
    useDeleteChannel,
    useThreadReplies,
    useThreadCounts,
    useReplyInThread,
    useFollowThread,
    useMarkThreadRead,
    useFollowedThreads,
    useSearchMessages,
    usePins,
    usePinMessage,
    useReactors,
    useReaction,
  };
}

export type ChatHooks = ReturnType<typeof createChatHooks>;

/** The loaded message pages as one ordered list (oldest first, once per id). */
/**
 * Keeps the identity of a message whose content did not change. The default sharing compares pages by position,
 * so loading an older page shifts every index and clones every loaded message; each clone re-renders its row.
 */
export function shareMessages(oldData: unknown, newData: unknown): unknown {
  const before = oldData as InfiniteData<ChatMessagePage> | undefined;
  const after = newData as InfiniteData<ChatMessagePage> | undefined;
  if (!before || !after) return newData;
  const known = new Map<string, ChatMessage>();
  for (const page of before.pages)
    for (const message of page.items) known.set(message.id, message);
  // Unchanged data must come back as the same object: a placeholder window is shared again on every render, and a
  // fresh object each time makes the observer announce a change that re-renders the list, without end.
  return replaceEqualDeep(before, {
    ...after,
    pages: after.pages.map((page) => ({
      ...page,
      items: page.items.map((message) => {
        const old = known.get(message.id);
        return old ? replaceEqualDeep(old, message) : message;
      }),
    })),
  });
}

export function flattenPages(
  data: InfiniteData<ChatMessagePage, ChatMessageCursor> | undefined,
): ChatMessage[] {
  return data ? mergeMessages(data.pages) : [];
}
