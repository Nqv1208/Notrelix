/**
 * @notrelix/features-chat — Chat state: the query hooks, the realtime adapter
 * and the typing/presence hooks every host shares. React and TanStack Query
 * only: no DOM, no UI (the web and the native screens both read it).
 */

export {
  createChatHooks,
  flattenPages,
  type ChatHookDeps,
  type ChatHooks,
} from "./query/create-chat-hooks";
export {
  appendToNewest,
  replaceMessage,
  tombstoneMessage,
  type ChatMessagesCache,
} from "./query/message-cache";
export {
  createChatRealtimeAdapter,
  type ChatRealtimeAdapter,
  type ChatRealtimeAdapterOptions,
  type ChatRealtimeContext,
  type ChatRealtimeEnvelope,
  type ChatRecoverySignal,
} from "./realtime/chat-realtime-adapter";
export {
  applyMessageCreated,
  applyMessageDeleted,
  applyMessageUpdated,
  applyUnreadFrame,
  lastKnownSequence,
  mergeHistoryPage,
  messageFromCreatedFrame,
  windowIsLive,
  type MessageFrameOutcome,
  type UnreadFrameOutcome,
} from "./query/chat-realtime-reducers";
export {
  usePresenceHeartbeat,
  usePresenceOf,
  useChatEphemeral,
  useTypingPeople,
  useTypingSignal,
  type ChatEphemeralState,
} from "./realtime/use-ephemeral";
export {
  browserHostLifecycle,
  type ChatHostLifecycle,
} from "./query/host-lifecycle";
