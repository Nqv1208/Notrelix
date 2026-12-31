/**
 * The member's Inbox as a host-neutral read model: the page DTOs, the mapping
 * from the generated `Collaboration.Notifications` reads, the paths, the query
 * keys and the realtime invalidation. The web page and the native app both
 * read and write through these; each host brings only its own hooks.
 */
import type { OperationResponse } from "@notrelix/contracts";

// ─── DTOs ────────────────────────────────────────────────────────────────────

export type InboxTypeDto =
  | "approval_requested"
  | "approval_approved"
  | "approval_rejected"
  | "mention"
  | "overdue"
  | "assigned"
  | "changes_bundle"
  | "board_invited"
  | "followed_status"
  | "followed_comment"
  | "followed_assignee"
  | "comment_reply"
  | "automation"
  | "due_tomorrow"
  | "due_reminder"
  | "nudge"
  | "form_response"
  | "connection_expired"
  | "billing_overdue"
  | "billing_trial"
  | "billing_card"
  | "chat_mention"
  | "chat_direct"
  | "chat_thread"
  | "chat_broadcast"
  | "chat_removed"
  | "system";

export interface InboxPersonDto {
  readonly id: string;
  readonly name: string;
}

export interface InboxTargetDto {
  readonly kind: "item" | "doc" | "board" | "chat" | "connection";
  readonly id: string | null;
  readonly key: string | null;
  readonly title: string;
  readonly boardId: string | null;
  readonly boardName: string | null;
  readonly departmentId: string | null;
  readonly owner: InboxPersonDto | null;
}

export interface InboxBundleChildDto {
  readonly id: string;
  readonly createdAt: string;
  readonly actor: InboxPersonDto;
  readonly kind: "status" | "comment" | "due";
  readonly itemKey: string;
  readonly itemTitle: string;
  readonly detail: string;
}

export interface InboxEntryDto {
  readonly id: string;
  readonly createdAt: string;
  readonly unread: boolean;
  readonly type: InboxTypeDto;
  readonly actor: InboxPersonDto | null;
  readonly need: "approve" | "reply" | "overdue" | null;
  /** The approval request an "approval requested" entry is about, and where it stands. */
  readonly approval: {
    readonly requestId: string;
    readonly status: "pending" | "approved" | "rejected" | "cancelled";
  } | null;
  readonly following: boolean;
  readonly muted: boolean;
  /** The member marked it done; only the Done list holds such entries. */
  readonly done: boolean;
  /** It is hidden until `snoozedUntil`; only the Snoozed list holds such entries. */
  readonly snoozed?: boolean;
  /** When a snoozed entry returns, if it is snoozed. */
  readonly snoozedUntil: string | null;
  readonly target: InboxTargetDto;
  readonly excerpt: string | null;
  readonly dueAt: string | null;
  readonly permission: "view" | "comment" | "edit" | null;
  readonly bundle: {
    readonly actors: readonly InboxPersonDto[];
    readonly moreActors: number;
    readonly statusChanges: number;
    readonly comments: number;
    readonly dueChanges: number;
    readonly children: readonly InboxBundleChildDto[];
  } | null;
  readonly detail: {
    readonly approval: {
      readonly soleApprover: boolean;
      readonly summary: string;
      readonly changes: readonly {
        readonly label: string;
        readonly value: string;
        readonly changed?: string;
      }[];
    } | null;
    readonly item: {
      readonly status: {
        readonly optionId: string;
        readonly label: string;
        readonly bucket: "todo" | "doing" | "review" | "done";
      } | null;
      readonly priority: "urgent" | "high" | "medium" | "low" | null;
      readonly dueAt: string | null;
      readonly commentCount: number;
    } | null;
    readonly latestComment: {
      readonly author: InboxPersonDto;
      readonly createdAt: string;
      readonly text: string;
    } | null;
  } | null;
}

export interface InboxDto {
  readonly workspace: { readonly id: string; readonly name: string };
  readonly items: readonly InboxEntryDto[];
  readonly counts: {
    readonly need: number;
    readonly mention: number;
    readonly assigned: number;
    readonly follow: number;
    readonly all: number;
    readonly unread: number;
  };
}

export interface InboxSummaryDto {
  readonly perWorkspace: readonly {
    readonly workspaceId: string;
    readonly unread: number;
  }[];
  readonly total: number;
}

/** Which list of the inbox is shown: the default one, the done entries or the snoozed ones. */
export type InboxListView = "inbox" | "done" | "snoozed";

// ─── Paths ──────────────────────────────────────────────────────────────────

export const inboxPath = {
  summary: "/inbox/summary",
  list: (workspaceId: string) => `/workspaces/${workspaceId}/inbox`,
  readAll: (workspaceId: string) => `/workspaces/${workspaceId}/inbox/read-all`,
  entry: (
    workspaceId: string,
    id: string,
    action:
      "read" | "unread" | "done" | "reopen" | "snooze" | "mute" | "unmute",
  ) => `/workspaces/${workspaceId}/inbox/${id}/${action}`,
  approvalDecision: (workspaceId: string, requestId: string) =>
    `/workspaces/${workspaceId}/approvals/${requestId}/decision`,
};

/** The most notifications one page of the Inbox loads; the producer pages beyond it. */
export const INBOX_PAGE_LIMIT = 30;

/** One page of the Inbox list: the view picks the producer's state filter. */
export function inboxListUrl(
  workspaceId: string,
  view: InboxListView,
  cursor: string,
): string {
  return `${inboxPath.list(workspaceId)}?limit=${INBOX_PAGE_LIMIT}${
    view === "inbox" ? "" : `&state=${view}`
  }${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ""}`;
}

// ─── Generated contract → page DTOs ─────────────────────────────────────────

type InboxSummaryResponse = OperationResponse<
  "Collaboration.Notifications.GetInboxSummary",
  200
>;

export type WorkspaceInboxResponse =
  OperationResponse<"Collaboration.Notifications.GetWorkspaceInbox">;

export function toInboxSummary(
  dto: InboxSummaryResponse | null,
): InboxSummaryDto {
  return {
    perWorkspace: (dto?.perWorkspace ?? []).flatMap((raw) =>
      raw.workspaceId
        ? [{ workspaceId: raw.workspaceId, unread: raw.unread ?? 0 }]
        : [],
    ),
    total: dto?.total ?? 0,
  };
}

/** The producer's notification types the Inbox draws, and how. */
const INBOX_TYPES: Readonly<Record<string, InboxTypeDto>> = {
  "mention.created": "mention",
  "work.item.assigned": "assigned",
  "work.item.assignee-added": "followed_assignee",
  "work.item.status-changed": "followed_status",
  "work.item.commented": "followed_comment",
  // A page the member follows got a comment: the same sentence names the page.
  "documents.page.commented": "followed_comment",
  "collaboration.comment.replied": "comment_reply",
  "work.item.automation": "automation",
  "work.item.due-tomorrow": "due_tomorrow",
  "work.item.overdue": "overdue",
  "work.item.due-reminder": "due_reminder",
  "work.item.reminder": "nudge",
  "work.form.submission-created": "form_response",
  "integrations.connection.expired": "connection_expired",
  "billing.payment.overdue": "billing_overdue",
  "billing.trial.ending": "billing_trial",
  "billing.card.attention": "billing_card",
  "approval.requested": "approval_requested",
  "approval.approved": "approval_approved",
  "approval.rejected": "approval_rejected",
  "chat.mention": "chat_mention",
  "chat.direct-message": "chat_direct",
  "chat.thread-reply": "chat_thread",
  "chat.broadcast": "chat_broadcast",
  "chat.message-removed": "chat_removed",
};

const APPROVAL_STATUSES = {
  pending: "pending",
  approved: "approved",
  rejected: "rejected",
  cancelled: "cancelled",
} as const;

/**
 * The producer's notifications as the Inbox lists them. A type the page does
 * not know is drawn as a generic system row, never dropped. A mention the
 * member has not answered carries the "reply" need; the bundle and detail
 * parts of an entry have no source and stay empty.
 */
export function toInboxDto(
  workspaceId: string,
  dto: WorkspaceInboxResponse | null,
  view: InboxListView = "inbox",
): InboxDto {
  const items = (dto?.items ?? []).map((entry): InboxEntryDto => {
    const type = INBOX_TYPES[entry.type ?? ""] ?? "system";
    const status =
      APPROVAL_STATUSES[
        (
          entry.approval?.status ?? ""
        ).toLowerCase() as keyof typeof APPROVAL_STATUSES
      ];
    const approval =
      entry.approval?.requestId && status
        ? { requestId: entry.approval.requestId, status }
        : null;
    return {
      id: entry.id ?? "",
      createdAt: entry.createdAt ?? "",
      unread: entry.unread === true,
      type,
      actor: entry.actor?.id
        ? { id: entry.actor.id, name: entry.actor.name ?? "" }
        : null,
      need:
        entry.needsReply === true
          ? "reply"
          : type === "approval_requested" && approval?.status === "pending"
            ? "approve"
            : type === "overdue"
              ? "overdue"
              : null,
      approval,
      following: type.startsWith("followed_"),
      muted: entry.muted === true,
      done: view !== "inbox",
      snoozed: view === "snoozed",
      snoozedUntil: entry.snoozedUntil ?? null,
      target: {
        kind:
          entry.target?.kind === "doc"
            ? "doc"
            : entry.target?.kind === "board"
              ? "board"
              : entry.target?.kind === "chat"
                ? "chat"
                : entry.target?.kind === "connection"
                  ? "connection"
                  : "item",
        id: entry.target?.id ?? null,
        key: entry.target?.key ?? null,
        title: entry.target?.title ?? "",
        boardId: entry.target?.boardId ?? null,
        boardName: null,
        departmentId: null,
        owner: null,
      },
      excerpt: entry.excerpt ?? null,
      dueAt: null,
      permission: null,
      bundle: null,
      detail: null,
    };
  });
  const unread = items.filter((entry) => entry.unread).length;
  return {
    workspace: { id: workspaceId, name: "" },
    items,
    counts: {
      need: items.filter((entry) => entry.need !== null).length,
      mention: items.filter(
        (entry) => entry.type === "mention" || entry.type === "chat_mention",
      ).length,
      assigned: items.filter((entry) => entry.type === "assigned").length,
      follow: items.filter((entry) => entry.following).length,
      all: items.length,
      unread,
    },
  };
}

// ─── Realtime ────────────────────────────────────────────────────────────────

/** The fact the backend sends on a person's own stream when their Inbox changed in one workspace. */
export const INBOX_CHANGED_EVENT = "inbox.changed";
