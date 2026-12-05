import {
  conversationTitle,
  filterByQuery,
  sortConversations,
  type ChatChannel,
  type ChatConversation,
  type ChatUnreadSummary,
} from "@notrelix/features-chat/core";
import { copy } from "../copy";
import { listTimeLabel } from "./time";

export type ChatListKind = "channel" | "direct" | "group";

/** One row of the Chat list: a channel, a direct conversation or a group. */
export interface ChatListRow {
  readonly id: string;
  readonly kind: ChatListKind;
  readonly name: string;
  /** What the second line says: the newest message of a conversation, the topic of a channel. */
  readonly subtitle: string;
  /** The right-hand time ("12 phút", "09:12"); empty when the list does not know it. */
  readonly time: string;
  readonly unread: number;
  readonly mentions: number;
  readonly muted: boolean;
  readonly isPrivate: boolean;
  readonly sortAt: number;
  readonly position: number;
}

export interface ChatListSections {
  readonly unread: readonly ChatListRow[];
  readonly channels: readonly ChatListRow[];
  readonly direct: readonly ChatListRow[];
}

export interface ChatListInput {
  readonly channels: readonly ChatChannel[] | undefined;
  readonly conversations: readonly ChatConversation[] | undefined;
  readonly unread: ChatUnreadSummary | undefined;
  readonly viewerId: string;
  readonly nameOf: (userId: string) => string;
  readonly now: number;
  readonly query?: string;
}

const isMuted = (level: string | null | undefined, muted = false) =>
  muted || level === "none";

/** The preview line of a conversation: "Bạn: …", "Name: …" in a group, or the deleted notice. */
export function conversationPreview(
  conversation: ChatConversation,
  viewerId: string,
  nameOf: (userId: string) => string,
): string {
  const last = conversation.lastMessage;
  if (!last) return "";
  if (last.text === null) return copy.list.deletedPreview;
  if (last.kind === "system") return last.text;
  if (last.authorId === viewerId) return `${copy.list.youPrefix}${last.text}`;
  return conversation.kind === "group"
    ? `${nameOf(last.authorId)}: ${last.text}`
    : last.text;
}

function channelRow(
  channel: ChatChannel,
  unread: ChatUnreadSummary | undefined,
): ChatListRow {
  const counts = unread?.spaces.find((row) => row.spaceId === channel.id);
  const topic = channel.topic?.trim();
  return {
    id: channel.id,
    kind: "channel",
    name: channel.name,
    subtitle:
      topic ||
      (channel.kind === "channel_private"
        ? copy.list.privateChannel
        : copy.list.publicChannel),
    time: "",
    unread: counts?.unreadCount ?? 0,
    mentions: counts?.mentionCount ?? 0,
    muted: isMuted(
      counts?.notificationLevel ?? channel.notificationLevel,
      counts?.muted,
    ),
    isPrivate: channel.kind === "channel_private",
    sortAt: 0,
    position: channel.position,
  };
}

function conversationRow(
  conversation: ChatConversation,
  input: ChatListInput,
): ChatListRow {
  const counts = input.unread?.spaces.find(
    (row) => row.spaceId === conversation.id,
  );
  return {
    id: conversation.id,
    kind: conversation.kind,
    name:
      conversationTitle(conversation, input.viewerId, input.nameOf) ||
      copy.message.unknownPerson,
    subtitle: conversationPreview(conversation, input.viewerId, input.nameOf),
    time: conversation.lastMessage
      ? listTimeLabel(conversation.lastMessage.createdAt, input.now)
      : "",
    unread: conversation.unreadCount,
    mentions: counts?.mentionCount ?? 0,
    muted: isMuted(conversation.notificationLevel, counts?.muted),
    isPrivate: false,
    sortAt: Date.parse(conversation.lastActivityAt) || 0,
    position: 0,
  };
}

const byActivity = (a: ChatListRow, b: ChatListRow) =>
  Number(b.mentions > 0) - Number(a.mentions > 0) ||
  b.sortAt - a.sortAt ||
  a.position - b.position ||
  a.name.localeCompare(b.name, "vi");

/**
 * The three sections: unread (not muted, channels and conversations together),
 * the other channels, the other direct conversations. A search keeps the rows
 * whose name matches, accents ignored.
 */
export function buildChatList(input: ChatListInput): ChatListSections {
  const channels = (input.channels ?? [])
    .filter((channel) => channel.isMember && !channel.isArchived)
    .map((channel) => channelRow(channel, input.unread));
  const conversations = sortConversations(
    (input.conversations ?? []).filter((entry) => !entry.isHidden),
  ).map((conversation) => conversationRow(conversation, input));
  const matches = (rows: ChatListRow[]) =>
    input.query?.trim()
      ? filterByQuery(rows, input.query, (row) => row.name)
      : rows;
  const all = [...matches(channels), ...matches(conversations)];
  const isUnread = (row: ChatListRow) => row.unread > 0 && !row.muted;
  return {
    unread: all.filter(isUnread).sort(byActivity),
    channels: all.filter((row) => row.kind === "channel" && !isUnread(row)),
    direct: all.filter((row) => row.kind !== "channel" && !isUnread(row)),
  };
}

/** How many conversations have unread messages (the Chat tab badge): muted ones do not count. */
export function unreadConversationCount(input: {
  readonly channels: readonly ChatChannel[] | undefined;
  readonly conversations: readonly ChatConversation[] | undefined;
  readonly unread: ChatUnreadSummary | undefined;
}): number {
  const rows = new Map<string, boolean>();
  for (const row of input.unread?.spaces ?? []) {
    rows.set(
      row.spaceId,
      row.unreadCount > 0 && !isMuted(row.notificationLevel, row.muted),
    );
  }
  for (const conversation of input.conversations ?? []) {
    if (conversation.isHidden) continue;
    rows.set(
      conversation.id,
      conversation.unreadCount > 0 && !isMuted(conversation.notificationLevel),
    );
  }
  const memberChannels = new Set(
    (input.channels ?? [])
      .filter((channel) => channel.isMember)
      .map((channel) => channel.id),
  );
  const conversationIds = new Set((input.conversations ?? []).map((c) => c.id));
  let count = 0;
  for (const [id, unread] of rows) {
    if (
      unread &&
      (input.channels === undefined ||
        memberChannels.has(id) ||
        conversationIds.has(id))
    )
      count += 1;
  }
  return count;
}
