import type {
  InboxEntryDto,
  InboxTypeDto,
} from "@notrelix/features-workspace/core";
import { copy } from "../copy";

export type InboxFilterId = "all" | "unread" | "mentions";
export const INBOX_FILTER_IDS: readonly InboxFilterId[] = [
  "all",
  "unread",
  "mentions",
];

export interface InboxSegment {
  readonly text: string;
  readonly strong?: boolean;
}

/** Where a row opens; the app maps it to a route. */
export type InboxOpenTarget =
  | {
      readonly kind: "item";
      readonly itemId: string;
      readonly boardId: string | null;
    }
  | { readonly kind: "doc"; readonly docId: string }
  | { readonly kind: "board"; readonly boardId: string }
  | { readonly kind: "chat"; readonly channelId: string }
  | { readonly kind: "none" };

export interface InboxRow {
  readonly id: string;
  readonly unread: boolean;
  readonly createdAt: string;
  readonly type: InboxTypeDto;
  /** Who the row is about: a person's avatar, or a mark for events without one. */
  readonly actorName: string | null;
  readonly mark: "overdue" | "system";
  readonly segments: readonly InboxSegment[];
  /** The sentence as plain text (labels and the long-press title). */
  readonly text: string;
  readonly context: string | null;
  readonly time: string;
  readonly isMention: boolean;
  /** Set while an approval request waits for this member's answer. */
  readonly pendingApproval: { readonly requestId: string } | null;
  readonly target: InboxOpenTarget;
}

const STRONG_ACTOR_TITLE = ["actor", "title"] as const;

interface Template {
  readonly template: string;
  readonly strong: readonly string[];
}

/** Which sentence an entry is drawn with. */
function templateFor(entry: InboxEntryDto): Template {
  const f = copy.feed;
  const excerpt = Boolean(entry.excerpt);
  const pick = (withText: string, plain: string): Template => ({
    template: excerpt ? withText : plain,
    strong: STRONG_ACTOR_TITLE,
  });
  switch (entry.type) {
    case "approval_requested":
      return { template: f.approval, strong: STRONG_ACTOR_TITLE };
    case "approval_approved":
      return pick(f.approvalApprovedNote, f.approvalApproved);
    case "approval_rejected":
      return pick(f.approvalRejectedNote, f.approvalRejected);
    case "mention":
      return pick(f.mention, f.mentionPlain);
    case "overdue":
      return { template: f.overduePlain, strong: ["title"] };
    case "assigned":
      return { template: f.assigned, strong: STRONG_ACTOR_TITLE };
    case "followed_status":
      return pick(f.followedStatus, f.followedStatusPlain);
    case "followed_comment":
      return pick(f.followedComment, f.followedCommentPlain);
    case "followed_assignee":
      return { template: f.followedAssignee, strong: STRONG_ACTOR_TITLE };
    case "comment_reply":
      return pick(f.commentReply, f.commentReplyPlain);
    case "automation":
      return {
        template: excerpt ? f.automation : f.automationPlain,
        strong: ["title"],
      };
    case "due_tomorrow":
      return { template: f.dueTomorrow, strong: ["title"] };
    case "due_reminder":
      return { template: f.dueSoon, strong: ["title"] };
    case "nudge":
      return { template: f.nudge, strong: STRONG_ACTOR_TITLE };
    case "form_response":
      return {
        template: excerpt ? f.formResponse : f.formResponsePlain,
        strong: ["form", "title"],
      };
    case "connection_expired":
      return { template: f.connectionExpired, strong: ["title"] };
    case "billing_overdue":
      return { template: f.billingOverdue, strong: [] };
    case "billing_trial":
      return { template: f.billingTrial, strong: [] };
    case "billing_card":
      return { template: f.billingCard, strong: [] };
    case "chat_mention":
      return pick(f.chatMention, f.chatMentionPlain);
    case "chat_direct":
      return pick(f.chatDirect, f.chatDirectPlain);
    case "chat_thread":
      return pick(f.chatThread, f.chatThreadPlain);
    case "chat_broadcast":
      return pick(f.chatBroadcast, f.chatBroadcastPlain);
    case "chat_removed":
      return { template: f.chatRemoved, strong: STRONG_ACTOR_TITLE };
    case "board_invited":
      return { template: f.invited, strong: STRONG_ACTOR_TITLE };
    case "changes_bundle":
    case "system":
      return {
        template: excerpt ? f.system : f.systemPlain,
        strong: [],
      };
  }
}

/** Splits `template` on `{{key}}` so the named parts can be drawn bold. */
export function sentenceSegments(
  template: string,
  values: Readonly<Record<string, string>>,
  strong: readonly string[],
): InboxSegment[] {
  const out: InboxSegment[] = [];
  let rest = template;
  const pattern = /\{\{(\w+)\}\}/;
  for (;;) {
    const match = pattern.exec(rest);
    if (!match) break;
    if (match.index > 0) out.push({ text: rest.slice(0, match.index) });
    const key = match[1] ?? "";
    const text = values[key] ?? "";
    if (text)
      out.push(strong.includes(key) ? { text, strong: true } : { text });
    rest = rest.slice(match.index + match[0].length);
  }
  if (rest) out.push({ text: rest });
  return out;
}

const two = (n: number) => String(n).padStart(2, "0");
export const clock = (time: number | string | Date) => {
  const date = new Date(time);
  return `${two(date.getHours())}:${two(date.getMinutes())}`;
};
export const shortDate = (time: number | string | Date) => {
  const date = new Date(time);
  return `${two(date.getDate())}/${two(date.getMonth() + 1)}`;
};
export const startOfDay = (time: number): number => {
  const date = new Date(time);
  date.setHours(0, 0, 0, 0);
  return date.getTime();
};
const DAY = 24 * 60 * 60 * 1000;
const dayDiff = (at: number, now: number) =>
  Math.round((startOfDay(now) - startOfDay(at)) / DAY);

/** "12 phút", "1 giờ", "09:12", "Hôm qua", "Thứ Tư", "09/10". */
export function timeLabel(createdAt: string, now: number): string {
  const at = Date.parse(createdAt);
  if (Number.isNaN(at)) return "";
  const days = dayDiff(at, now);
  const minutes = Math.floor((now - at) / 60_000);
  if (days === 0) {
    if (minutes < 1) return copy.time.now;
    if (minutes < 60) return copy.time.minutes(minutes);
    if (minutes < 180) return copy.time.hours(Math.floor(minutes / 60));
    return clock(at);
  }
  if (days === 1) return copy.time.yesterday;
  if (days > 1 && days < 7) return copy.weekdays[new Date(at).getDay()]!;
  return shortDate(at);
}

export function toInboxRows(
  entries: readonly InboxEntryDto[],
  boardTitles: ReadonlyMap<string, string>,
  now: number,
): InboxRow[] {
  return entries.map((entry): InboxRow => {
    const { target } = entry;
    const { template, strong } = templateFor(entry);
    const segments = sentenceSegments(
      template,
      {
        actor: entry.actor?.name ?? "",
        title:
          target.title ||
          (target.kind === "chat" ? copy.feed.chatConversation : ""),
        excerpt: entry.excerpt ?? "",
        status: entry.excerpt ?? "",
        form: entry.excerpt ?? "",
        detail: entry.excerpt ?? "",
      },
      strong,
    );
    const boardTitle = target.boardId
      ? (boardTitles.get(target.boardId) ?? null)
      : null;
    const context =
      target.kind === "doc"
        ? copy.feed.doc
        : target.kind === "item"
          ? [boardTitle, target.key].filter(Boolean).join(" · ") || null
          : null;
    const open: InboxOpenTarget =
      // A connection is mended on the web Integrations page; the app has no screen for it.
      target.id === null || target.kind === "connection"
        ? { kind: "none" }
        : target.kind === "item"
          ? { kind: "item", itemId: target.id, boardId: target.boardId }
          : target.kind === "doc"
            ? { kind: "doc", docId: target.id }
            : target.kind === "board"
              ? { kind: "board", boardId: target.id }
              : { kind: "chat", channelId: target.id };
    return {
      id: entry.id,
      unread: entry.unread,
      createdAt: entry.createdAt,
      type: entry.type,
      actorName: entry.actor?.name ?? null,
      mark:
        entry.type === "overdue" ||
        entry.type === "due_tomorrow" ||
        entry.type === "due_reminder"
          ? "overdue"
          : "system",
      segments,
      text: segments.map((segment) => segment.text).join(""),
      context,
      time: timeLabel(entry.createdAt, now),
      isMention:
        entry.type === "mention" ||
        entry.type === "chat_mention" ||
        entry.type === "comment_reply",
      pendingApproval:
        entry.type === "approval_requested" &&
        entry.approval?.status === "pending"
          ? { requestId: entry.approval.requestId }
          : null,
      target: open,
    };
  });
}

export function filterRows(
  rows: readonly InboxRow[],
  filter: InboxFilterId,
): InboxRow[] {
  if (filter === "unread") return rows.filter((row) => row.unread);
  if (filter === "mentions") return rows.filter((row) => row.isMention);
  return [...rows];
}

export function unreadCount(rows: readonly InboxRow[]): number {
  return rows.filter((row) => row.unread).length;
}

export interface InboxSection {
  readonly key: string;
  readonly title: string;
  readonly rows: readonly InboxRow[];
}

/** Newest first, grouped "Hôm nay", "Hôm qua", then one section per earlier date. */
export function toSections(
  rows: readonly InboxRow[],
  now: number,
): InboxSection[] {
  const sorted = [...rows].sort(
    (a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt),
  );
  const sections: { key: string; title: string; rows: InboxRow[] }[] = [];
  for (const row of sorted) {
    const at = Date.parse(row.createdAt);
    const days = Number.isNaN(at) ? 99 : dayDiff(at, now);
    const key = days === 0 ? "today" : days === 1 ? "yesterday" : shortDate(at);
    const title =
      days === 0
        ? copy.sections.today
        : days === 1
          ? copy.sections.yesterday
          : `${copy.weekdays[new Date(at).getDay()]!}, ${shortDate(at)}`;
    const last = sections.at(-1);
    if (last && last.key === key) last.rows.push(row);
    else sections.push({ key, title, rows: [row] });
  }
  return sections;
}

export type InboxListEntry =
  | { readonly kind: "section"; readonly section: InboxSection }
  | { readonly kind: "row"; readonly row: InboxRow };

export function flatten(sections: readonly InboxSection[]): InboxListEntry[] {
  return sections.flatMap((section) => [
    { kind: "section" as const, section },
    ...section.rows.map((row) => ({ kind: "row" as const, row })),
  ]);
}
