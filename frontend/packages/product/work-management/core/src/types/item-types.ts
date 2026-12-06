import type { Checklist, ChecklistDtoApi } from "./checklist-types";
import type { ComputedValue } from "./field-types";
import type { CardLabel } from "./label-types";

export interface CardMember {
  id: string;
  userId: string;
  name: string;
  initials: string;
  avatarUrl?: string;
  color: string;
}

/** The ten cover colours (design tokens `--cover-<id>`). */
export const CARD_COVER_COLORS = [
  "blue",
  "teal",
  "violet",
  "amber",
  "rose",
  "gray",
  "orange",
  "green",
  "indigo",
  "red",
] as const;
export type CardCoverColor = (typeof CARD_COVER_COLORS)[number];
export type CardCoverStyle = "strip" | "full";

/** An item cover: a colour or an image attachment of the item, as a top strip or over the whole card. */
export interface CardCover {
  color: CardCoverColor | null;
  attachmentId: string | null;
  style: CardCoverStyle;
}

export const CARD_REPEAT_RULES = [
  "daily",
  "weekdays",
  "weekly",
  "biweekly",
  "monthly",
] as const;
export type CardRepeatRule = (typeof CARD_REPEAT_RULES)[number];

/** Minutes before the due time: -1 off, 0 at the due time, 1440 the default. */
export const CARD_REMINDER_OFFSETS = [
  -1, 0, 15, 60, 1440, 2880, 10080,
] as const;
export const CARD_REMINDER_DEFAULT = 1440;

/** The value of a Vote field on an item: how many voted and whether the viewer did. */
export interface CardVoteValue {
  count: number;
  voted: boolean;
}

/** One item a Relation field links to; `locked` = the reader cannot see its board, so no key and no title. */
export interface RelationLink {
  itemId: string;
  itemKey: string | null;
  title: string | null;
  locked: boolean;
}

/** The most items one Relation field links to. */
export const RELATION_LINK_LIMIT = 100;

export interface Card {
  id: string;
  listId: string;
  boardId: string;
  workspaceId: string;
  title: string;
  descriptionMd?: string;
  linkedPageId?: string;
  position: number;
  priority?: "urgent" | "high" | "medium" | "low";
  status: string;
  dueDate?: string;
  startDate?: string;
  completedAt?: string;
  isArchived: boolean;
  /** Who archived the item, when the server names them (it names no one to a Guest reader). */
  archivedByName?: string | null;
  isDeleted: boolean;
  members: CardMember[];
  labels: CardLabel[];
  checklists: Checklist[];
  fieldValues: Record<string, unknown>;
  /** Formula and Rollup results by field id; never written back. */
  computedValues?: Record<string, ComputedValue>;
  /** The items each Relation field links to, by field id. A locked link carries no key and no title. */
  relationLinks?: Record<string, RelationLink[]>;
  _count: {
    comments: number;
    /** Comments by someone else after the viewer's read boundary (UC-COL-G14); board reads only. */
    unreadComments?: number;
    attachments: number;
    checklistItems: number;
  };
  createdAt: string;
  updatedAt?: string;
  /**
   * The item aggregate version from the board read; a move sends it as
   * `expectedVersion`. Absent on reads that do not carry it.
   */
  version?: number | null;
  /** The user who last changed the item; names who a refused competing write lost to. Absent on reads that do not carry it. */
  updatedBy?: string | null;
  /** The display name of `updatedBy`, resolved by the server (the user may not be a member of the board). */
  updatedByName?: string | null;
  /** Board item key such as "ERP-142", or a plain number on a board without a prefix. */
  itemKey?: string | null;
  /** Parent item id when this item is a child item; child items are not top-level cards. */
  parentItemId?: string | null;
  /** Selected option of the board's Status field. */
  statusOptionId?: string | null;
  /** Selected option of the board's priority field, when the read carries it. */
  priorityOptionId?: string | null;
  /** Work status category of the selected Status option. */
  statusCategory?: "todo" | "in_progress" | "review" | "done" | null;
  /** Due date and time as an ISO 8601 string. */
  dueAt?: string | null;
  /** Checklist items done over all items; null when the item has no checklist item. */
  checklistProgress?: { done: number; total: number } | null;
  /** Live, not-completed items that block this one; the card shows "Bị chặn" when above 0. */
  openBlockerCount?: number;
  /** Key of the first open blocker on this board; absent when none is on this board (the count still shows). */
  openBlockerKey?: string | null;
  /** Child item progress; a card shows it only when `total > 0`. */
  childProgress?: { done: number; total: number } | null;
  /** The item cover; null or absent when it has none. */
  cover?: CardCover | null;
  /** How the item repeats; null or absent when it does not. */
  repeatRule?: CardRepeatRule | null;
  /** Minutes before the due time for the reminder (default 1440, -1 off). */
  reminderOffsetMinutes?: number;
}

export type CardDetailTab =
  "updates" | "files" | "activity" | "linked-docs" | "subtasks";

export interface CardComment {
  id: string;
  cardId: string;
  author: string;
  body: string;
  createdAt: string;
}

export interface CardUpdate {
  id: string;
  cardId: string;
  author: CardMember;
  body: string;
  mentionUserIds: string[];
  attachmentIds: string[];
  createdAt: string;
  updatedAt?: string;
  /** The top-level comment this one answers; replies are one level deep. */
  parentId?: string;
  /** One entry per emoji anyone chose, with who and whether the viewer did. */
  reactions?: CardReaction[];
  /** The comment's version as the list returned it; edit and delete quote it. */
  version?: number;
  /** A deleted comment that still has replies: a placeholder, with no author or text. */
  deleted?: boolean;
  /** A top-level thread that was resolved (UC-COL-A07); reopening it clears this. */
  resolved?: boolean;
  /** The reader may delete it: its author, or a moderator of the item (owner decision 2026-12-06). The server decides. */
  canDelete?: boolean;
}

/** The fixed palette a person may react with. */
export const REACTION_PALETTE = ["👍", "❤️", "😄", "🎉", "👀", "🚀"] as const;

export interface CardReaction {
  emoji: string;
  count: number;
  reactedByMe: boolean;
  users: { userId: string; name: string }[];
}

/**
 * What a history line changed beyond its sentence (gap
 * `CTR-GAP-WM-ITEM-DETAIL`): a before and after, a link, a file or an edited
 * description.
 */
export type ActivityDetail =
  | {
      readonly kind: "diff";
      readonly label?: string;
      readonly from: string;
      readonly to: string;
      readonly note?: string;
    }
  | {
      readonly kind: "link";
      readonly relation: string;
      readonly key: string;
      readonly title: string;
    }
  | { readonly kind: "file"; readonly name: string }
  | {
      readonly kind: "description";
      readonly label: string;
      readonly added: string;
    };

/** How the "Tất cả" tab words a history line when it differs from the history tab's. */
export interface ActivityCompact {
  readonly verb: string;
  readonly target?: string;
  /** The line shows no before/after on that tab. */
  readonly hideDetail?: boolean;
}

/**
 * What a history line changed, without sentences (the backend's `ActivityChangeDto`): names and short values
 * only. The client words it in the viewer's language from the line's type.
 */
export interface ActivityChange {
  readonly fieldName?: string;
  readonly from?: string;
  readonly to?: string;
  readonly personId?: string;
  readonly personName?: string;
  readonly itemKey?: string;
  /** The Automation rule that made the change; absent for a person's own change. */
  readonly ruleName?: string;
}

/** The API's change: a side with no value (a first status, a label's "from") arrives as null. */
export type ActivityChangeApi = {
  readonly [K in keyof ActivityChange]?: string | null;
};

export interface CardActivity {
  id: string;
  cardId: string;
  actor: string;
  action: string;
  type?: "created" | "updated" | "commented" | "file" | "automation" | "system";
  metadata?: Record<string, unknown>;
  createdAt: string;
  /** The rule's name when an automation made the change. */
  automationName?: string;
  /** The short verb ("đổi Hạn chót"); absent: `action` is the whole sentence. */
  verb?: string;
  /** What the verb names, drawn in the accent ("ERP-142.3"). */
  target?: string;
  /** Text after the verb on the "Tất cả" tab only ("và nhắc Trần Minh Quân"). */
  notified?: string;
  detail?: ActivityDetail;
  compact?: ActivityCompact;
  /** The stable type of the fact ("work.item-status-changed"); the client words it in its language. */
  code?: string;
  change?: ActivityChange;
}

export interface CardFile {
  id: string;
  cardId: string;
  name: string;
  size: number;
  contentType: string;
  url: string;
  source: "upload" | "r2" | "s3" | "link";
  /**
   * "file": bytes held by the API, downloaded through the content route (`url`
   * is empty); "link": opens its `url`. Absent on records that predate it.
   */
  kind?: "file" | "link";
  createdBy: CardMember;
  createdAt: string;
}

export interface CardDetail extends Card {
  boardTitle: string;
  watchers: CardMember[];
  isWatched: boolean;
  updates: CardUpdate[];
  files: CardFile[];
  activity: CardActivity[];
}

// DTOs
export interface CardSummaryDtoApi {
  id: string;
  title: string;
  priority?: string | null;
  status: string;
  dueDate?: string | null;
  cover?: string | null;
  memberCount: number;
  members: CardMemberDtoApi[];
  labels: CardLabelDtoApi[];
  checklistProgress: number;
  checklistTotal: number;
  commentCount: number;
  attachmentCount: number;
  position: number;
  fieldValues?: Record<string, unknown> | string | null;
}

export interface CardDtoApi {
  id: string;
  boardId: string;
  workspaceId: string;
  listId: string;
  title: string;
  descriptionMd?: string | null;
  linkedPageId?: string | null;
  priority?: string | null;
  status: string;
  dueDate?: string | null;
  startDate?: string | null;
  completedAt?: string | null;
  cover?: string | null;
  position: number;
  members: CardMemberDtoApi[];
  labels: CardLabelDtoApi[];
  checklists: ChecklistDtoApi[];
  commentCount: number;
  attachmentCount: number;
  fieldValues?: Record<string, unknown> | string | null;
  createdAt: string;
  updatedAt?: string | null;
}

export interface CardMemberDtoApi {
  userId: string;
  name: string;
  avatar?: string | null;
  assignedAt: string;
}

export interface CardLabelDtoApi {
  labelId: string;
  name?: string | null;
  color: string;
}

export interface CommentDtoApi {
  id: string;
  userId: string;
  userName: string;
  userAvatar?: string | null;
  contentMd: string;
  parentCommentId?: string | null;
  isEdited: boolean;
  resolvedAt?: string | null;
  createdAt: string;
  /** The comment's version; edit and delete quote it. */
  version?: number;
  /** A deleted comment that still has replies: no author or text. */
  isDeleted?: boolean;
  /** Whether the reader may delete it: its author, or a moderator of the item. */
  canDelete?: boolean;
  /** Files that came with the comment (gap `CTR-GAP-WM-ITEM-DETAIL`). */
  attachmentIds?: string[];
  reactions?: {
    emoji: string;
    count: number;
    reactedByMe: boolean;
    users: { userId: string; name: string }[];
  }[];
}

export interface ActivityLogDtoApi {
  id: string;
  actorId: string;
  actorName?: string | null;
  action: string;
  resourceType: string;
  resourceId: string;
  resourceTitle?: string | null;
  createdAt: string;
  /** Gap fields (`CTR-GAP-WM-ITEM-DETAIL`). */
  kind?: "created" | null;
  automationName?: string | null;
  verb?: string | null;
  target?: string | null;
  notified?: string | null;
  detail?: ActivityDetail | null;
  compact?: ActivityCompact | null;
  /** The stable type of the fact and its language-neutral detail (`GET /board-items/{id}/activity`). */
  type?: string | null;
  change?: ActivityChangeApi | null;
  actorAvatarUrl?: string | null;
}

export interface ActivityLogResponseApi {
  data: ActivityLogDtoApi[];
  total: number;
  page: number;
  pageSize: number;
}

/** The schema change a stale write ran into and who made it: a field the board no longer has, an option it no longer lists, or a field whose type changed. */
export interface StaleSchemaDetail {
  readonly kind: "field-deleted" | "option-removed" | "type-changed";
  readonly fieldName: string;
  readonly byName: string | null;
  /** The option the write chose and the field no longer lists (`option-removed`). */
  readonly optionLabel?: string;
  /** The field's type before and after the change (`type-changed`). */
  readonly fromType?: string;
  readonly toType?: string;
}
