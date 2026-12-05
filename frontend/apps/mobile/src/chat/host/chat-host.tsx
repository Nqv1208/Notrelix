import React, { useEffect, useMemo, type ReactNode } from "react";
import { AppState } from "react-native";
import { useQueryClient } from "@tanstack/react-query";
import {
  createChatService,
  type ChatEphemeralPort,
} from "@notrelix/features-chat/core";
import {
  createChatHooks,
  createChatRealtimeAdapter,
  type ChatHostLifecycle,
} from "@notrelix/features-chat/state";
import { copy } from "../copy";
import type { ChatPerson } from "../model/composer-model";
import {
  ChatHostContext,
  type ChatClient,
  type ChatHost,
  type ChatViewer,
} from "./host-context";
import { ensureRandomUuid } from "./random-uuid";
import { connectChatStreams, type ChatRealtime } from "./use-chat-realtime";

export interface ChatHostProviderProps {
  readonly client: ChatClient;
  readonly workspaceId: string;
  readonly viewer: ChatViewer;
  /** Workspace members by id, for names and the mention list. */
  readonly people: readonly ChatPerson[];
  /** The runtime's realtime client; without it the screens read over REST only. */
  readonly realtime?: ChatRealtime;
  readonly now?: () => number;
  /** Puts text on the clipboard ("Sao chép văn bản"); the action is left out when absent. */
  readonly copyText?: (text: string) => void | Promise<void>;
  /** Opens the file picker for the composer's attach button; the button is left out when absent. */
  readonly pickFiles?: () => Promise<readonly File[]>;
  /** Replaces the app-state lifecycle (tests). */
  readonly lifecycle?: ChatHostLifecycle;
  readonly children: ReactNode;
}

const systemNow = () => Date.now();

/** The app leaving the foreground, as the read-boundary flush hears it. */
const appStateLifecycle: ChatHostLifecycle = {
  onHidden(listener) {
    const subscription = AppState?.addEventListener?.("change", (state) => {
      if (state !== "active") listener();
    });
    return () => subscription?.remove();
  },
};

/**
 * Gives the Chat screens their API client, workspace, viewer and realtime
 * stream, and builds the shared Chat hooks once per client. The shell mounts
 * it once per signed-in workspace, so the unread counters stay live while no
 * Chat screen is open.
 */
export function ChatHostProvider({
  client,
  workspaceId,
  viewer,
  people,
  realtime,
  now = systemNow,
  copyText,
  pickFiles,
  lifecycle,
  children,
}: ChatHostProviderProps): React.ReactNode {
  ensureRandomUuid();
  const queryClient = useQueryClient();
  const hooks = useMemo(
    () =>
      createChatHooks({
        api: client.api,
        endpoints: client.endpoints,
        lifecycle: lifecycle ?? appStateLifecycle,
      }),
    [client, lifecycle],
  );
  const adapter = useMemo(
    () =>
      createChatRealtimeAdapter({
        queryClient,
        service: createChatService(client.api, client.endpoints),
        viewerId: viewer.id,
      }),
    [queryClient, client, viewer.id],
  );
  const byId = useMemo(
    () => new Map(people.map((person) => [person.userId, person])),
    [people],
  );
  const ephemeral = useMemo<ChatEphemeralPort | undefined>(
    () =>
      realtime
        ? {
            subscribe: (spaceId, listener) =>
              realtime.subscribeEphemeral(
                { workspaceId, channelId: spaceId },
                listener,
              ),
            sendTyping: (spaceId, stopped) =>
              realtime.sendTyping(spaceId, stopped),
            // A phone does not report presence in v1.
            sendPresence: () => {},
          }
        : undefined,
    [realtime, workspaceId],
  );
  const host = useMemo<ChatHost>(
    () => ({
      hooks,
      client,
      workspaceId,
      viewer,
      people: byId,
      nameOf: (userId) =>
        userId === viewer.id
          ? viewer.name
          : (byId.get(userId)?.name ?? copy.message.unknownPerson),
      now,
      realtime,
      ephemeral,
      adapter,
      copyText,
      pickFiles,
    }),
    [
      hooks,
      client,
      workspaceId,
      viewer,
      byId,
      now,
      realtime,
      ephemeral,
      adapter,
      copyText,
      pickFiles,
    ],
  );
  return (
    <ChatHostContext.Provider value={host}>
      <ChatStreams host={host} />
      {children}
    </ChatHostContext.Provider>
  );
}

/** Holds the workspace and per-person streams (unread counters, new conversations) while the host is mounted. */
function ChatStreams({ host }: { readonly host: ChatHost }): null {
  const queryClient = useQueryClient();
  const { realtime, adapter, workspaceId, viewer } = host;
  useEffect(
    () =>
      realtime
        ? connectChatStreams({
            realtime,
            adapter,
            queryClient,
            workspaceId,
            viewerId: viewer.id,
          })
        : undefined,
    [realtime, adapter, queryClient, workspaceId, viewer.id],
  );
  return null;
}

export { useChatHost } from "./host-context";
export type { ChatClient, ChatHost, ChatViewer } from "./host-context";
