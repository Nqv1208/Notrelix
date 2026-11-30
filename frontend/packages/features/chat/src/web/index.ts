/**
 * @notrelix/features-chat — Chat web surface: the query hooks, the workspace
 * container and its copy catalog.
 */

export * from "../state";
export {
  ChatWorkspace,
  type ChatViewerRole,
  type ChatWorkspaceProps,
  type ChatDraftStore,
} from "./components/chat-workspace";
export {
  DiscussButton,
  type DiscussButtonProps,
} from "./components/chat-discuss-button";
export { chatCatalog } from "./components/chat.catalog";
export {
  en as chatCopyEn,
  vi as chatCopyVi,
  type ChatCopy,
} from "./components/chat.copy";
export { useChatCopy, fillCopy, pluralCopy } from "./components/use-chat-copy";
export {
  useChatCalls,
  type ChatCallsController,
  type ChatCurrentCall,
  type UseChatCallsOptions,
} from "./calls/use-chat-calls";
export {
  ChatCallIncoming,
  ChatCallStage,
  ChatCallStrip,
} from "./calls/chat-call-surfaces";
export {
  connectChatCallMedia,
  type ChatCallMediaConnector,
  type ChatCallMediaSession,
} from "./calls/chat-call-media";
