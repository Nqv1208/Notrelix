import { useEffect, useSyncExternalStore } from "react";
import { useQueryClient, type QueryClient } from "@tanstack/react-query";
import type { ChatEphemeralEvent } from "@notrelix/features-chat/core";
import { chatQueryKeys } from "@notrelix/features-chat/query/keys";
import type {
  ChatRealtimeAdapter,
  ChatRealtimeEnvelope,
  ChatRecoverySignal,
} from "@notrelix/features-chat/state";
import { useChatHost } from "./host-context";

/**
 * The part of the runtime's realtime client Chat uses (structural, so the
 * runtime's own client fits and tests pass a stand-in).
 */
export interface ChatRealtime {
  subscribe(
    filter: { workspaceId: string; channelId?: string; userId?: string },
    listener: (envelope: ChatRealtimeEnvelope) => void,
  ): () => void;
  subscribeRecovery(listener: (signal: ChatRecoverySignal) => void): () => void;
  subscribeEphemeral(
    filter: { workspaceId: string; channelId: string },
    listener: (event: ChatEphemeralEvent) => void,
  ): () => void;
  sendTyping(channelId: string, stopped?: boolean): void;
  getState(): string;
  subscribeState(listener: (state: string) => void): () => void;
}

interface StreamInput {
  readonly realtime: ChatRealtime;
  readonly adapter: ChatRealtimeAdapter;
  readonly queryClient: QueryClient;
  readonly workspaceId: string;
}

function dispatcher(input: StreamInput, channelId?: string) {
  let active = true;
  const invalidateQueries = async (keys: readonly unknown[][]) => {
    if (!active) return;
    await Promise.all(
      keys.map((queryKey) => input.queryClient.invalidateQueries({ queryKey })),
    );
  };
  return {
    handle(envelope: ChatRealtimeEnvelope) {
      if (!active || !input.adapter.supports(envelope)) return;
      void input.adapter
        .validateAndHandle(envelope, {
          workspaceId: input.workspaceId,
          channelId,
          invalidateQueries,
        })
        .catch(() => {});
    },
    stop() {
      active = false;
    },
  };
}

/**
 * The workspace and per-person streams (Chat's space and unread frames), and
 * the recovery of every Chat stream (a gap or a reconnect backfills over REST).
 */
export function connectChatStreams(
  input: StreamInput & { readonly viewerId: string },
): () => void {
  const workspace = dispatcher(input);
  const person = dispatcher(input);
  const stops = [
    input.realtime.subscribe(
      { workspaceId: input.workspaceId },
      workspace.handle,
    ),
    input.realtime.subscribe(
      { workspaceId: input.workspaceId, userId: input.viewerId },
      person.handle,
    ),
    input.realtime.subscribeRecovery((signal) => {
      if (signal.workspaceId !== input.workspaceId) return;
      if (signal.scope.kind === "channel" || signal.scope.kind === "user") {
        void input.adapter.recover(signal).catch(() => {});
      }
    }),
  ];
  return () => {
    workspace.stop();
    person.stop();
    for (const stop of stops) stop();
  };
}

/** The open space streams its messages; one at a time, released when the screen goes. */
export function useChannelStream(spaceId: string): void {
  const { realtime, adapter, workspaceId } = useChatHost();
  const queryClient = useQueryClient();
  useEffect(() => {
    if (!realtime || !spaceId) return;
    const channel = dispatcher(
      { realtime, adapter, queryClient, workspaceId },
      spaceId,
    );
    const stop = realtime.subscribe(
      { workspaceId, channelId: spaceId },
      channel.handle,
    );
    // The unread frames of the space being read are skipped, so no badge flashes under the reader.
    queryClient.setQueryData(chatQueryKeys.viewing(workspaceId), spaceId);
    return () => {
      channel.stop();
      stop();
      queryClient.setQueryData(chatQueryKeys.viewing(workspaceId), null);
    };
  }, [realtime, adapter, queryClient, workspaceId, spaceId]);
}

/** "live" while the stream is up or not started; "reconnecting" when it dropped (the offline banner). */
export function useChatConnection(): "live" | "reconnecting" {
  const { realtime } = useChatHost();
  const state = useSyncExternalStore(
    (notify) => realtime?.subscribeState(() => notify()) ?? (() => {}),
    () => realtime?.getState() ?? "connected",
  );
  return state === "idle" || state === "connected" || state === "connecting"
    ? "live"
    : "reconnecting";
}
