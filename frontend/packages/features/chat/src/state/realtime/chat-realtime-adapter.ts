/**
 * Chat realtime adapter (UC-CHT-C02 to C06, C09). The host registers it in its
 * module adapter registry and feeds it the frames of two subscriptions: the
 * ACTIVE channel's stream (scope channel, one at a time) and the caller's own
 * per-user stream (scope user, unread counters). The adapter never creates a
 * client and never subscribes: lifecycle belongs to the host (FE-RT-004).
 *
 * Frames are applied to the cache through the pure reducers. When a frame cannot
 * be applied safely (a gap, a text that did not fit, a recovery signal), the
 * adapter fetches the missing range over REST after the last known sequence and
 * merges it (C04, C05); repeated trouble drops the channel's window and reloads
 * the newest page.
 *
 * Structural types only (no `@notrelix/realtime` import), like the other feature
 * adapters: the host passes its own envelope and context.
 */

import type { QueryClient } from "@tanstack/react-query";
import { CHAT_LIMITS, type ChatService } from "../../core";
import type {
  ChatAttachment,
  ChatMessage,
  ChatUnreadSummary,
} from "../../core/types/chat";
import type { PendingMessage } from "../../core/model/chat-model";
import {
  readOncePerWindow,
  setConversationUnread,
  touchConversation,
} from "../query/conversation-cache";
import {
  isChatMessageEvent,
  parseChatMessageFrame,
  parseChatAttachmentFrame,
  parseChatReactionFrame,
  parseChatSpaceFrame,
  parseChatUnreadFrame,
  parseChatCallFrame,
  CHAT_CALL_EVENT,
  CHAT_ATTACHMENT_EVENT,
  CHAT_REACTION_EVENT,
  CHAT_SPACE_EVENT,
  CHAT_UNREAD_EVENT,
  type ChatCallFramePayload,
  type ChatMessageFramePayload,
} from "../../core/realtime/chat-frames";
import { chatQueryKeys } from "../../query/keys";
import {
  applyMessageCreated,
  applyMessageDeleted,
  applyMessageUpdated,
  applyUnreadFrame,
  lastKnownSequence,
  mergeHistoryPage,
  messageFromCreatedFrame,
  windowIsLive,
  type MessageFrameOutcome,
} from "../query/chat-realtime-reducers";
import type { ChatMessagesCache } from "../query/message-cache";
import {
  applyReactionChange,
  patchMessageInData,
} from "../query/interaction-cache";
import { applyStoredReply } from "../query/thread-writes";
import { mergeAttachment } from "../../core/model/attachment-model";
import type { ChatIncomingCall } from "../../core/model/call-model";

export interface ChatRealtimeEnvelope {
  readonly eventType: string;
  readonly eventId: string;
  readonly resourceId: string;
  readonly workspaceId: string;
  readonly timestamp: string;
  readonly payload?: Readonly<Record<string, unknown>>;
  readonly payloadOmitted?: boolean;
}

export interface ChatRealtimeContext {
  readonly workspaceId: string;
  /** The open channel, when the frame came through its subscription. */
  readonly channelId?: string;
  readonly invalidateQueries: (
    keys: readonly unknown[][],
  ) => Promise<void> | void;
}

/** A recovery signal of the realtime transport, as the host passes it on. */
export interface ChatRecoverySignal {
  readonly reason:
    | "subscribed"
    | "gap"
    | "duplicate"
    | "reset"
    | "access-changed"
    | "permission-lost"
    | "subscription-failed";
  readonly workspaceId: string;
  readonly scope: { readonly kind: string; readonly id: string };
}

export interface ChatRealtimeAdapterOptions {
  readonly queryClient: QueryClient;
  readonly service: Pick<ChatService, "listMessages"> &
    Partial<Pick<ChatService, "listAttachments">>;
  /** The caller's user id: a reaction frame of the caller is already applied by the caller's own write. */
  readonly viewerId?: string;
}

/** Bounded backfill: past this many pages the window is reloaded instead (C04, repeated gaps). */
const MAX_BACKFILL_PAGES = 5;

export interface ChatRealtimeAdapter {
  readonly id: string;
  supports(envelope: ChatRealtimeEnvelope): boolean;
  validateAndHandle(
    envelope: ChatRealtimeEnvelope,
    context: ChatRealtimeContext,
  ): Promise<void>;
  /**
   * Re-establishes the Chat state after a recovery signal of the channel or
   * per-user stream. Workspace-level access changes are revalidated by the host
   * (every Workspace query, Chat included) before this runs.
   */
  recover(signal: ChatRecoverySignal): Promise<void>;
}

export function createChatRealtimeAdapter(
  options: ChatRealtimeAdapterOptions,
): ChatRealtimeAdapter {
  const { queryClient, service, viewerId } = options;

  /** Pages after `from` (or after the last known sequence) merged into the live window. */
  async function backfill(
    workspaceId: string,
    channelId: string,
    from?: number,
  ): Promise<void> {
    const prefix = chatQueryKeys.messages(workspaceId, channelId);
    const live = queryClient
      .getQueriesData<ChatMessagesCache>({ queryKey: prefix })
      .map(([, cache]) => cache)
      .filter((cache): cache is ChatMessagesCache =>
        Boolean(cache && windowIsLive(cache)),
      );
    if (live.length === 0) return;
    let after = from ?? Math.max(...live.map(lastKnownSequence));
    try {
      for (let page = 0; page < MAX_BACKFILL_PAGES; page++) {
        const next = await service.listMessages(
          workspaceId,
          channelId,
          { after },
          CHAT_LIMITS.pageSize,
        );
        queryClient.setQueriesData<ChatMessagesCache>(
          { queryKey: prefix },
          (cache) => (cache ? mergeHistoryPage(cache, next) : cache),
        );
        const last = next.items[next.items.length - 1];
        if (!next.hasNewer || !last) return;
        after = last.sequence;
      }
      // Still behind after the bounded pages: reload the newest window (C04).
      await queryClient.invalidateQueries({ queryKey: prefix });
    } catch {
      await queryClient.invalidateQueries({ queryKey: prefix });
    }
  }

  /**
   * A thread reply: it joins its open thread and moves its root's reply count. It
   * is not inserted into the channel history, because the frame does not say
   * whether the author also sent it to the channel; the channel backfill from
   * the sequence before it brings the reply in only when it is in the main flow.
   */
  function applyThreadReplyCreated(
    frame: ChatMessageFramePayload,
    envelope: ChatRealtimeEnvelope,
    workspaceId: string,
    channelId: string,
  ): Promise<void> {
    const rootId = frame.threadRootId!;
    const reply: ChatMessage = {
      ...messageFromCreatedFrame(frame, channelId, envelope.timestamp),
      threadRootId: rootId,
      threadSequence: frame.threadSequence,
    };
    if (frame.contentOmitted) {
      // The reply's text did not fit the frame: the open thread refetches instead of showing a blank reply.
      void queryClient.invalidateQueries({
        queryKey: chatQueryKeys.thread(workspaceId, rootId),
      });
    } else {
      applyStoredReply(queryClient, workspaceId, reply);
    }
    return backfill(workspaceId, channelId, frame.sequence - 1);
  }

  function applyChannelFrame(
    envelope: ChatRealtimeEnvelope,
    workspaceId: string,
    channelId: string,
  ): Promise<void> {
    const prefix = chatQueryKeys.messages(workspaceId, channelId);
    const pendingKey = chatQueryKeys.pending(workspaceId, channelId);
    const frame = envelope.payloadOmitted
      ? null
      : parseChatMessageFrame(envelope.payload);
    // Without a usable payload the missing range is fetched after the last known sequence.
    if (!frame) return backfill(workspaceId, channelId);

    if (frame.threadRootId !== null) {
      // The thread's own cache and count move; a reply edit or delete also reaches the loaded thread.
      if (envelope.eventType === "chat.message.created") {
        return applyThreadReplyCreated(frame, envelope, workspaceId, channelId);
      }
      if (frame.contentOmitted) {
        // An edit whose text did not fit keeps the old text until the thread refetches.
        void queryClient.invalidateQueries({
          queryKey: chatQueryKeys.thread(workspaceId, frame.threadRootId),
        });
      } else
        queryClient.setQueriesData(
          { queryKey: chatQueryKeys.thread(workspaceId, frame.threadRootId) },
          (data: unknown) =>
            patchMessageInData(data, frame.id, (message) =>
              message.version >= frame.version
                ? message
                : {
                    ...message,
                    content: frame.deleted ? null : frame.content,
                    edited: frame.editedAt !== null || message.edited,
                    editedAt: frame.editedAt ?? message.editedAt,
                    deleted: frame.deleted,
                    deletedAt: frame.deleted
                      ? (message.deletedAt ?? envelope.timestamp)
                      : message.deletedAt,
                    version: frame.version,
                  },
            ),
        );
    }

    let refetchFrom: number | null = null;
    const reduce = (cache: ChatMessagesCache): ChatMessagesCache => {
      let outcome: MessageFrameOutcome;
      if (envelope.eventType === "chat.message.created") {
        outcome = applyMessageCreated(
          cache,
          frame,
          channelId,
          envelope.timestamp,
        );
      } else if (envelope.eventType === "chat.message.updated") {
        outcome = applyMessageUpdated(cache, frame);
      } else {
        outcome = applyMessageDeleted(cache, frame, envelope.timestamp);
      }
      if (outcome.kind === "gap" || outcome.kind === "omitted") {
        refetchFrom =
          refetchFrom === null
            ? outcome.after
            : Math.min(refetchFrom, outcome.after);
      }
      return outcome.kind === "applied" ? outcome.cache : cache;
    };
    queryClient.setQueriesData<ChatMessagesCache>(
      { queryKey: prefix },
      (cache) => (cache ? reduce(cache) : cache),
    );

    // The conversation list shows the newest message of a conversation: it moves in the cache.
    if (
      envelope.eventType === "chat.message.created" &&
      frame.threadRootId === null &&
      !frame.deleted &&
      !frame.contentOmitted
    ) {
      touchConversation(queryClient, workspaceId, channelId, {
        sequence: frame.sequence,
        authorId: frame.authorId,
        kind: frame.kind,
        text: frame.content,
        createdAt: frame.createdAt ?? envelope.timestamp,
      });
    }

    // The send of this client is stored: its pending entry is confirmed (matched by clientMessageId). Only once a loaded
    // window the reader sees holds the message: a frame that fell outside the window on screen (a send from an older
    // window) must not take the bubble away, even though an unseen cached newest window took the message in; the send's
    // own answer drops it when the newest window shows the stored copy. Without any mounted list every cache counts.
    const clientMessageId = frame.clientMessageId;
    const windows = queryClient.getQueryCache().findAll({ queryKey: prefix });
    const seen = windows.some((query) => query.isActive())
      ? windows.filter((query) => query.isActive())
      : windows;
    if (
      clientMessageId !== null &&
      seen.some((query) =>
        (query.state.data as ChatMessagesCache | undefined)?.pages.some(
          (page) =>
            page.items.some((item) => item.clientMessageId === clientMessageId),
        ),
      )
    ) {
      queryClient.setQueryData<PendingMessage[]>(pendingKey, (entries) =>
        entries
          ? entries.filter(
              (entry) => entry.clientMessageId !== frame.clientMessageId,
            )
          : entries,
      );
    }

    const gapFrom: number | null = refetchFrom;
    return gapFrom === null
      ? Promise.resolve()
      : backfill(workspaceId, channelId, gapFrom);
  }

  async function applyUnreadFrameOf(
    envelope: ChatRealtimeEnvelope,
    workspaceId: string,
    context: ChatRealtimeContext,
  ): Promise<void> {
    const key = chatQueryKeys.unread(workspaceId);
    const frame = envelope.payloadOmitted
      ? null
      : parseChatUnreadFrame(envelope.payload);
    if (!frame) {
      await queryClient.invalidateQueries({ queryKey: key });
      return;
    }
    // A background conversation shows its newest message without being read: the frame's preview patches the list in place.
    if (frame.preview) {
      touchConversation(queryClient, workspaceId, frame.spaceId, {
        sequence: frame.preview.sequence,
        authorId: frame.preview.authorId,
        kind: frame.preview.kind === "system" ? "system" : "user",
        text: frame.preview.text,
        createdAt: frame.preview.createdAt,
      });
    }
    // The reader is looking at that space's newest message: the frame's count is already read (the read boundary moves
    // with the message), so it is skipped instead of flashing a badge until the boundary lands.
    const viewing = queryClient.getQueryData<string | null>(
      chatQueryKeys.viewing(workspaceId),
    );
    if (viewing === frame.spaceId) return;
    const summary = queryClient.getQueryData<ChatUnreadSummary>(key);
    // Nothing loaded yet: the summary fetches on its first read.
    if (!summary) return;
    const outcome = applyUnreadFrame(summary, frame);
    if (outcome.kind === "applied") {
      queryClient.setQueryData<ChatUnreadSummary>(key, outcome.summary);
      setConversationUnread(
        queryClient,
        workspaceId,
        frame.spaceId,
        frame.unread,
      );
    } else if (outcome.kind === "unknown-space") {
      // A channel the summary does not list yet: revalidate the list and the summary, once per window (a space the
      // summary never lists would otherwise cost two reads per frame).
      readOncePerWindow(queryClient, `unread:${workspaceId}`, () => {
        void context.invalidateQueries([
          [...key],
          [...chatQueryKeys.channels(workspaceId)],
        ]);
      });
    }
  }

  /** A reaction of a message changed: the summary of the message in every loaded cache moves. */
  function applyReactionFrame(
    envelope: ChatRealtimeEnvelope,
    workspaceId: string,
  ): void {
    const frame = envelope.payloadOmitted
      ? null
      : parseChatReactionFrame(envelope.payload);
    if (!frame) return;
    const actorIsViewer = viewerId !== undefined && frame.actorId === viewerId;
    queryClient.setQueriesData(
      { queryKey: chatQueryKeys.all(workspaceId) },
      (data: unknown) =>
        patchMessageInData(data, frame.messageId, (message) => ({
          ...message,
          reactions: applyReactionChange(message.reactions ?? [], {
            kind: frame.kind,
            change: frame.change,
            actorIsViewer,
          }),
        })),
    );
  }

  /**
   * A file of a message was added or removed (UC-CHT-G08): the message's file list moves in every loaded cache (history, thread,
   * pins). Keyed by file id, so a replay or the caller's own write is a no-op; a message that is not loaded is ignored. A frame whose
   * details did not fit reads the message's files over REST instead.
   */
  async function applyAttachmentFrame(
    envelope: ChatRealtimeEnvelope,
    workspaceId: string,
  ): Promise<void> {
    const frame = envelope.payloadOmitted
      ? null
      : parseChatAttachmentFrame(envelope.payload);
    if (!frame) return;
    const patchAll = (patch: (message: ChatMessage) => ChatMessage): void => {
      queryClient.setQueriesData(
        { queryKey: chatQueryKeys.all(workspaceId) },
        (data: unknown) => patchMessageInData(data, frame.messageId, patch),
      );
    };
    if (frame.change === "removed") {
      patchAll((message) =>
        (message.attachments ?? []).some(
          (item) => item.id === frame.attachmentId,
        )
          ? {
              ...message,
              attachments: (message.attachments ?? []).filter(
                (item) => item.id !== frame.attachmentId,
              ),
            }
          : message,
      );
      return;
    }
    if (frame.detailsOmitted) {
      if (!service.listAttachments) return;
      try {
        const files = await service.listAttachments(
          workspaceId,
          frame.messageId,
        );
        patchAll((message) => ({ ...message, attachments: files }));
      } catch {
        // The next history read brings the files; a failed advisory read changes nothing.
      }
      return;
    }
    const attachment: ChatAttachment = {
      id: frame.attachmentId,
      messageId: frame.messageId,
      fileName: frame.fileName!,
      sizeBytes: frame.sizeBytes!,
      contentType: frame.contentType!,
      uploadedBy: frame.uploadedBy!,
      createdAt: frame.createdAt!,
      downloadPath: frame.downloadPath!,
      width: frame.width,
      height: frame.height,
    };
    patchAll((message) => {
      const next = mergeAttachment(message.attachments, attachment);
      return next === message.attachments
        ? message
        : { ...message, attachments: next };
    });
  }

  /**
   * A call changed (chat.call.v1, channel or per-person stream). The frame is an advisory: the space's active call is read again
   * over REST. A ring for someone else's call joins the incoming list until the call leaves `ringing`.
   */
  function applyCallFrame(
    envelope: ChatRealtimeEnvelope,
    workspaceId: string,
  ): void {
    const frame = envelope.payloadOmitted
      ? null
      : parseChatCallFrame(envelope.payload);
    if (!frame) return;
    void queryClient.invalidateQueries({
      queryKey: chatQueryKeys.activeCall(workspaceId, frame.spaceId),
    });
    queryClient.setQueryData(
      chatQueryKeys.callFrame(workspaceId, frame.callId),
      (known: ChatCallFramePayload | undefined) =>
        known && known.version > frame.version ? known : frame,
    );
    // A channel call does not ring anyone (people see its banner and join); a direct or group conversation rings.
    const isChannel = (
      queryClient.getQueryData<readonly { readonly id: string }[]>(
        chatQueryKeys.channels(workspaceId),
      ) ?? []
    ).some((channel) => channel.id === frame.spaceId);
    const ringing =
      frame.state === "ringing" && frame.initiatorId !== viewerId && !isChannel;
    queryClient.setQueryData<ChatIncomingCall[]>(
      chatQueryKeys.incomingCalls(workspaceId),
      (list = []) => {
        const rest = list.filter((entry) => entry.callId !== frame.callId);
        const known = list.find((entry) => entry.callId === frame.callId);
        if (known && known.version > frame.version) return list;
        return ringing
          ? [
              ...rest,
              {
                callId: frame.callId,
                spaceId: frame.spaceId,
                kind: frame.kind,
                initiatorId: frame.initiatorId,
                version: frame.version,
                // The arrival time, not the server's: a skewed clock must not end a ring early.
                receivedAt: known?.receivedAt ?? new Date().toISOString(),
              },
            ]
          : rest;
      },
    );
  }

  /** A pin of the channel changed: the pin list is read again (the header and the Pins panel follow it). */
  function applySpaceFrame(
    envelope: ChatRealtimeEnvelope,
    workspaceId: string,
    channelId: string,
  ): Promise<void> {
    const frame = envelope.payloadOmitted
      ? null
      : parseChatSpaceFrame(envelope.payload);
    if (!frame) return Promise.resolve();
    if (frame.change === "permissions") {
      // The capabilities ride on the channel views and the overrides have their own read: both are read again.
      return Promise.all([
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channels(workspaceId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.permissions(workspaceId, channelId),
        }),
      ]).then(() => undefined);
    }
    if (frame.change === "retention") {
      // A retention batch removed or tombstoned messages (UC-CHT-H05): everything the space shows is read again.
      return Promise.all([
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.messages(workspaceId, channelId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.pins(workspaceId, channelId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channels(workspaceId),
        }),
      ]).then(() => undefined);
    }
    if (frame.change === "link") {
      // The link rides on the channel views and the reverse lists (UC-CHT-H10): all are read again.
      return Promise.all([
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channels(workspaceId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.allLinkedChannels(workspaceId),
        }),
      ]).then(() => undefined);
    }
    if (frame.change === "slow-mode") {
      // The slow mode rides on the channel views (UC-CHT-H08): the composer's indicator follows them.
      return Promise.all([
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channel(workspaceId, channelId),
        }),
        queryClient.invalidateQueries({
          queryKey: chatQueryKeys.channels(workspaceId),
        }),
      ]).then(() => undefined);
    }
    return queryClient
      .invalidateQueries({
        queryKey: chatQueryKeys.pins(workspaceId, channelId),
      })
      .then(() => undefined);
  }

  return {
    id: "chat-adapter",
    supports(envelope: ChatRealtimeEnvelope): boolean {
      return (
        isChatMessageEvent(envelope.eventType) ||
        envelope.eventType === CHAT_UNREAD_EVENT ||
        envelope.eventType === CHAT_CALL_EVENT ||
        envelope.eventType === CHAT_REACTION_EVENT ||
        envelope.eventType === CHAT_ATTACHMENT_EVENT ||
        envelope.eventType === CHAT_SPACE_EVENT
      );
    },
    async validateAndHandle(envelope, context): Promise<void> {
      // A frame of another workspace belongs to a previous scope (NRX-014).
      if (envelope.workspaceId !== context.workspaceId) return;
      if (envelope.eventType === CHAT_CALL_EVENT) {
        applyCallFrame(envelope, context.workspaceId);
        return;
      }
      if (
        isChatMessageEvent(envelope.eventType) ||
        envelope.eventType === CHAT_REACTION_EVENT ||
        envelope.eventType === CHAT_ATTACHMENT_EVENT ||
        envelope.eventType === CHAT_SPACE_EVENT
      ) {
        // Only the open channel's stream is subscribed; any other channel is ignored.
        if (!context.channelId || envelope.resourceId !== context.channelId)
          return;
        if (envelope.eventType === CHAT_REACTION_EVENT) {
          applyReactionFrame(envelope, context.workspaceId);
          return;
        }
        if (envelope.eventType === CHAT_ATTACHMENT_EVENT) {
          await applyAttachmentFrame(envelope, context.workspaceId);
          return;
        }
        if (envelope.eventType === CHAT_SPACE_EVENT) {
          await applySpaceFrame(
            envelope,
            context.workspaceId,
            context.channelId,
          );
          return;
        }
        await applyChannelFrame(
          envelope,
          context.workspaceId,
          context.channelId,
        );
        return;
      }
      await applyUnreadFrameOf(envelope, context.workspaceId, context);
    },
    async recover(signal): Promise<void> {
      const workspaceId = signal.workspaceId;
      if (signal.scope.kind === "channel") {
        const channelId = signal.scope.id;
        if (signal.reason === "permission-lost") {
          // Lost access: the channel leaves the sidebar cache and its detail is re-read (no-access state).
          queryClient.setQueryData<{ id: string }[]>(
            chatQueryKeys.channels(workspaceId),
            (list) =>
              list ? list.filter((entry) => entry.id !== channelId) : list,
          );
          await queryClient.invalidateQueries({
            queryKey: chatQueryKeys.channel(workspaceId, channelId),
          });
          return;
        }
        // Subscribed, gap, duplicate or reset: backfill after the last known sequence (C04, C05).
        await backfill(workspaceId, channelId);
        await queryClient.invalidateQueries({
          queryKey: chatQueryKeys.pins(workspaceId, channelId),
        });
        return;
      }
      if (signal.scope.kind === "user") {
        // The per-user stream lost continuity: the counters are read again (C05).
        await queryClient.invalidateQueries({
          queryKey: chatQueryKeys.unread(workspaceId),
        });
        return;
      }
    },
  };
}
