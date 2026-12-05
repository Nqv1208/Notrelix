import { createContext, useContext } from "react";
import type {
  ChatApiClient,
  ChatEndpoints,
  ChatEphemeralPort,
} from "@notrelix/features-chat/core";
import type {
  ChatHooks,
  ChatRealtimeAdapter,
} from "@notrelix/features-chat/state";
import type { ChatPerson } from "../model/composer-model";
import type { ChatRealtime } from "./use-chat-realtime";

/** The signed-in person the Chat screens speak to. */
export interface ChatViewer {
  readonly id: string;
  readonly name: string;
}

/** The session's API client: the generated client's `api` and `endpoints` (bearer on a phone). */
export interface ChatClient {
  readonly api: ChatApiClient;
  readonly endpoints: ChatEndpoints;
}

export interface ChatHost {
  readonly hooks: ChatHooks;
  readonly client: ChatClient;
  readonly workspaceId: string;
  readonly viewer: ChatViewer;
  readonly people: ReadonlyMap<string, ChatPerson>;
  readonly nameOf: (userId: string) => string;
  /** Epoch ms; replaced by tests. */
  readonly now: () => number;
  readonly realtime: ChatRealtime | undefined;
  readonly ephemeral: ChatEphemeralPort | undefined;
  readonly adapter: ChatRealtimeAdapter;
  readonly copyText: ((text: string) => void | Promise<void>) | undefined;
  readonly pickFiles: (() => Promise<readonly File[]>) | undefined;
}

export const ChatHostContext = createContext<ChatHost | null>(null);

export function useChatHost(): ChatHost {
  const host = useContext(ChatHostContext);
  if (!host) throw new Error("useChatHost needs a ChatHostProvider");
  return host;
}
