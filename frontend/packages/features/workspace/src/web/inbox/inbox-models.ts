import type { IdentityTone } from "../../core/model/navigation";
import type { MyWorkDepartment, WorkStatusBucket } from "../home/home-models";

/** What a notification asks of the member (the chip under it). */
export type InboxNeed = "approve" | "reply" | "overdue";

/** The glyph on the avatar's corner and the colour behind it. */
export type InboxKind =
  | "approve"
  | "mention"
  | "assign"
  | "overdue"
  | "invite"
  | "comment"
  | "change"
  | "system";

export type InboxTab = "need" | "mention" | "assigned" | "follow" | "all";

export const INBOX_TABS: readonly InboxTab[] = [
  "need",
  "mention",
  "assigned",
  "follow",
  "all",
];

export interface InboxPerson {
  readonly name: string;
  readonly tone: IdentityTone;
}

/** A line of a notification: the strong parts are the people and the item. */
export interface InboxSegment {
  readonly text: string;
  readonly strong?: boolean;
}

/** Where the notification happened: a department mark and a label. */
export interface InboxContext {
  readonly department: MyWorkDepartment | null;
  readonly label: string;
}

/** The change a notification reports, one line each (`ins` marks what changed). */
export interface InboxChange {
  readonly label: string;
  readonly value: string;
  /** The part of the value that is new, drawn on the soft success tone. */
  readonly changed?: string;
}

export interface InboxCardView {
  readonly title: string;
  readonly status?: {
    readonly bucket: WorkStatusBucket;
    readonly label: string;
  };
  /** `Ưu tiên Cao` is built from this. */
  readonly priority?: string;
  readonly due?: string;
  readonly comments?: number;
  readonly changes: readonly InboxChange[];
  /** The member can approve or ask for changes (an approval request). */
  readonly approvable: boolean;
}

export interface InboxCommentView {
  readonly person: InboxPerson;
  readonly time: string;
  readonly text: string;
}

/** The reading pane of a notification. */
export interface InboxDetailView {
  /** Department, Board and key in the crumb; `null` draws no crumb. */
  readonly crumb: {
    readonly department: MyWorkDepartment | null;
    readonly board: string;
    readonly key: string | null;
  } | null;
  readonly event: {
    readonly person: InboxPerson | null;
    readonly segments: readonly InboxSegment[];
    /** "Hôm nay 10:28 · bạn là người duyệt duy nhất · …". */
    readonly when: string;
  };
  readonly card: InboxCardView | null;
  readonly comment: InboxCommentView | null;
  /** The name in the reply field's placeholder. */
  readonly replyTo: string | null;
  readonly openHref: string | null;
}

/** One change inside an opened bundle. */
export interface InboxChildView {
  readonly id: string;
  readonly at: string;
  readonly person: InboxPerson;
  readonly segments: readonly InboxSegment[];
}

/** A run of small changes grouped into one row. */
export interface InboxBundle {
  readonly count: number;
  readonly summary: string;
  /** The changes shown when the bundle is opened. */
  readonly children?: readonly InboxChildView[];
}

/** When "Nhắc lại sau" brings a notification back. */
export type InboxSnooze = "hour" | "tomorrow" | "next-week";

/** What the member can do with a notification; every write is the host's. */
export interface InboxActions {
  /** Notifications with a write in flight (their buttons wait). */
  readonly pendingIds: ReadonlySet<string>;
  readonly onApprove: (item: InboxItemView) => void;
  readonly onRequestChanges: (item: InboxItemView) => void;
  readonly onReply: (item: InboxItemView, text: string) => void;
  readonly onHandled: (item: InboxItemView) => void;
  readonly onSnooze: (item: InboxItemView, until: InboxSnooze) => void;
  /** Mutes the item's thread, or lifts the mute when it is already muted. */
  readonly onMute: (item: InboxItemView) => void;
  /** Moves the notification to Done; omitted draws the button inert. */
  readonly onDone?: (item: InboxItemView) => void;
  /** Marks a read notification unread again; it stays in the list. */
  readonly onMarkUnread?: (item: InboxItemView) => void;
  /** Takes a done notification back into the inbox. */
  readonly onReopen?: (item: InboxItemView) => void;
}

export interface InboxItemView {
  readonly id: string;
  readonly unread: boolean;
  /** When it happened (ISO); drives the day header and the time. */
  readonly at: string;
  readonly kind: InboxKind;
  /** `null` draws the system avatar. */
  readonly person: InboxPerson | null;
  /** The avatar's text when there is no person ("+4"). */
  readonly avatarText?: string;
  readonly segments: readonly InboxSegment[];
  readonly context: InboxContext | null;
  readonly need: InboxNeed | null;
  /** The member follows the item (the Following tab). */
  readonly following: boolean;
  readonly bundle: InboxBundle | null;
  /** The member muted this notification's thread. */
  readonly muted?: boolean;
  /** The member marked it done (it lives in the Done list). */
  readonly done?: boolean;
  /** It is hidden until a later time; "Done" is true too, so it can be taken back. */
  readonly snoozed?: boolean;
  /** When a snoozed row returns, in words ("08:00 tomorrow"); drawn as the clock pill. */
  readonly snoozedWhen?: string | null;
  /** The item the notification is about, when the reply can go to it. */
  readonly itemId?: string | null;
  /** The page the notification is about, when the reply can go to it. */
  readonly docId?: string | null;
  /** Where the row leads when it is a link; `null` selects it in place. */
  readonly href: string | null;
  readonly detail: InboxDetailView | null;
}

/** Whether a notification belongs to a tab. */
export function inTab(item: InboxItemView, tab: InboxTab): boolean {
  switch (tab) {
    case "need":
      return item.need !== null;
    case "mention":
      return item.kind === "mention";
    case "assigned":
      return item.kind === "assign";
    case "follow":
      return item.following;
    case "all":
      return true;
  }
}

/**
 * The number beside each tab (the design counts three; Following and All carry none). It is the length of
 * the list the tab shows: every tab but All lists unread rows as it opens, and the open tab follows the
 * toggle. `produced` totals (the host's) raise a count only when the loaded rows are not all of them.
 */
export function inboxTabCounts(
  items: readonly InboxItemView[],
  active: InboxTab,
  unreadOnly: boolean,
  produced?: Partial<Record<InboxTab, number>>,
): Partial<Record<InboxTab, number>> {
  const counts: Partial<Record<InboxTab, number>> = {};
  for (const id of INBOX_TABS) {
    if (id === "all" || id === "follow") continue;
    const unread = id === active ? unreadOnly : true;
    const listed = items.filter(
      (item) => inTab(item, id) && (!unread || item.unread),
    ).length;
    counts[id] = Math.max(listed, produced?.[id] ?? 0);
  }
  return counts;
}
