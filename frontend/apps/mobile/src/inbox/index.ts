/**
 * The Inbox of the native app ("Hộp thư"): the screen, the unread numbers for
 * the tab badge and the realtime invalidation the tab layout mounts.
 */
export { InboxScreen, type InboxScreenProps } from "./inbox-screen";
export { useInboxRealtime, useInboxUnread } from "./data/inbox-queries";
export type { InboxFilterId, InboxOpenTarget } from "./model/inbox-model";
