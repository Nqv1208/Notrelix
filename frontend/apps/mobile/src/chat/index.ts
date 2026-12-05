/**
 * Chat of the native app: the list, a conversation and a thread. The shell
 * mounts `ChatHostProvider` once per signed-in workspace (API client, viewer,
 * realtime) and the routes render the screens with navigation callbacks.
 */
export {
  ChatHostProvider,
  useChatHost,
  type ChatClient,
  type ChatHost,
  type ChatHostProviderProps,
  type ChatViewer,
} from "./host/chat-host";
export type { ChatRealtime } from "./host/use-chat-realtime";
export type { ChatPerson } from "./model/composer-model";
export {
  ChatListScreen,
  type ChatListScreenProps,
} from "./screens/chat-list-screen";
export {
  ConversationScreen,
  type ConversationScreenProps,
} from "./screens/conversation-screen";
export { ThreadScreen, type ThreadScreenProps } from "./screens/thread-screen";
export { useUnreadConversations } from "./data/use-chat-list";
