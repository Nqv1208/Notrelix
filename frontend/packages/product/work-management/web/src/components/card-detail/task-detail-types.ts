import type { ItemPageCopy } from "../item-page/item-page.copy";
import type { ItemChecklistsModel } from "../checklists/item-checklists.model";
import type {
  ItemPagePeople,
  ItemPageUpload,
} from "../item-page/item-page-types";
import type {
  CardActivity,
  CardLabel,
  CardDetailTab,
  CardFile,
  CardUpdate,
  CreateCardUpdateInput,
  UpdateCardInput,
  UpdateFieldValueInput,
} from "@notrelix/work-management-core";

export interface TaskDetailCapabilities {
  readonly canCreateCard: boolean;
  readonly canMoveCard: boolean;
  readonly canRenameGroup: boolean;
  readonly canDelete: boolean;
  readonly canEditFields: boolean;
  /**
   * Writing comments. A commenter has it without `canEditFields`: every
   * property is read-only while the composer stays. When omitted, commenting
   * follows `canEditFields`.
   */
  readonly canComment?: boolean;
  /**
   * Moderating others' comments: a Board manager may delete a comment they did
   * not write. Only shapes the control; the server decides the delete.
   */
  readonly canModerateComments?: boolean;
  /**
   * The board, or the item's group, is archived: the server refuses every write
   * on it except a person's own preference and follow, so remind is off while a
   * plain viewer, who cannot remind either, keeps follow.
   */
  readonly frozen?: boolean;
}

/**
 * Edit and delete on a comment belong to its author alone (the server answers
 * 403 to anyone else); a viewer who cannot comment has neither.
 */
export function canChangeOwnComment(
  capabilities: TaskDetailCapabilities,
  authorUserId: string,
  viewerUserId?: string | null,
): boolean {
  return (
    canWriteComment(capabilities) &&
    Boolean(viewerUserId) &&
    authorUserId === viewerUserId
  );
}

/**
 * Delete on a comment: its author, or a moderator (a Board manager) while the
 * viewer can write comments. Edit stays with the author alone.
 */
export function canDeleteComment(
  capabilities: TaskDetailCapabilities,
  authorUserId: string,
  viewerUserId?: string | null,
): boolean {
  if (canChangeOwnComment(capabilities, authorUserId, viewerUserId))
    return true;
  return (
    canWriteComment(capabilities) && capabilities.canModerateComments === true
  );
}

/** Whether the composer is available for these capabilities. */
export function canWriteComment(capabilities: TaskDetailCapabilities): boolean {
  return capabilities.canComment ?? capabilities.canEditFields;
}

/**
 * Who may resolve or reopen a top-level thread (UC-COL-A07, A08): its starter, or an editor of the item. A
 * Viewer who did not start the thread gets no control.
 */
export function canResolveComment(
  capabilities: TaskDetailCapabilities,
  authorUserId: string,
  viewerUserId?: string | null,
): boolean {
  if (capabilities.canEditFields) return true;
  return (
    canWriteComment(capabilities) &&
    Boolean(viewerUserId) &&
    authorUserId === viewerUserId
  );
}

/** A child item listed under "Việc con"; `done` = done category. */
export interface ItemSheetChildItem {
  readonly id: string;
  readonly title: string;
  readonly done: boolean;
  /** Item key such as "ERP-142.1"; the item page shows it when known. */
  readonly itemKey?: string | null;
  /** Due date and time (ISO 8601); the item page shows it when known. */
  readonly dueAt?: string | null;
  /** Assignee; the item page shows their mark when known. */
  readonly assignee?: {
    readonly id: string;
    readonly userId: string;
    readonly name: string;
    readonly initials: string;
  } | null;
}

/** A link between this item and another, as the item page lists it. */
export interface ItemSheetLink {
  readonly id: string;
  /** "blocked-by": this item waits for it; "blocks": it waits for this one. */
  readonly relation: "blocked-by" | "blocks" | "related";
  readonly item: {
    readonly id: string;
    readonly key: string | null;
    readonly title: string;
    readonly statusName: string | null;
    readonly statusCategory: "todo" | "in_progress" | "review" | "done" | null;
    readonly isArchived?: boolean;
    /** Its first assignee, when it has one. */
    readonly assigneeId?: string | null;
    readonly assigneeName?: string | null;
  };
}

/** An item the page can link to (the other items of the board). */
export interface ItemSheetLinkCandidate {
  readonly id: string;
  readonly key: string | null;
  readonly title: string;
  readonly statusCategory?: "todo" | "in_progress" | "review" | "done" | null;
  /** The column the card sits in (its status on a status-grouped board). */
  readonly statusName?: string | null;
}

/** A person who follows the item. */
export interface ItemSheetFollower {
  readonly userId: string;
  readonly name: string;
  readonly initials: string;
}

/** How one calendar binding holds the item. Only a person who manages integrations is sent the conflict. */
export interface ItemSheetCalendarLink {
  readonly integrationId: string;
  readonly calendarId?: string | null;
  readonly direction: "Push" | "Pull" | "Both";
  /** The binding holds the item (false: it is only offered, and the item can be added to it). */
  readonly linked?: boolean;
  /** The provider removed the event; the item and the link stay. */
  readonly providerDeleted: boolean;
  /** What the calendar copy holds while it differs from the item (plain text); Notrelix keeps its own value. */
  readonly conflict: {
    readonly providerTitle: string | null;
    readonly providerDueDate: string | null;
  } | null;
}

/** An approval asked about the item, with the name of the person asked. */
export interface ItemSheetApproval {
  readonly id: string;
  readonly status: "pending" | "approved" | "rejected" | "cancelled";
  readonly approverUserId: string | null;
  readonly approverName: string | null;
  /** Who asked: only they may cancel a pending request. */
  readonly requestedByUserId?: string | null;
  readonly requestedByName?: string | null;
  /** The requester's note and when the request was sent. */
  readonly note?: string | null;
  readonly requestedAt?: string | null;
  /** When the approver answered. */
  readonly decidedAt?: string | null;
  /** The approver's comment with the decision. */
  readonly decisionNote?: string | null;
  /** The rejected or cancelled request this one asks again. */
  readonly previousRequestId?: string | null;
}

/** Board group offered by "Chuyển nhóm"; the item's own group is excluded. */
export interface ItemSheetGroup {
  readonly id: string;
  readonly title: string;
}

export type ItemSheetMarkTone =
  "blue" | "gold" | "coral" | "sage" | "crimson" | "violet";

/** Department (Space) mark shown before the board name in the crumb. */
export interface ItemSheetMark {
  readonly initials: string;
  readonly tone: ItemSheetMarkTone;
}

export interface TaskDetailData {
  readonly updates: readonly CardUpdate[];
  readonly updatesLoading: boolean;
  /** The comments could not be read and there is nothing to show instead. */
  readonly updatesError?: boolean;
  /** More comments wait on the server: "Show more" reads the next page. */
  readonly updatesMore?: {
    readonly loading: boolean;
    readonly onMore: () => void;
  };
  /**
   * Where the viewer had read the comments when the item opened (UC-COL-G14): newer comments by
   * someone else sit above the "read up to here" line. Null when nothing was read before; absent
   * while it is being read or where the surface keeps no read state.
   */
  readonly commentsReadBoundary?: string | null;
  readonly files: readonly CardFile[];
  readonly filesLoading: boolean;
  /** The files could not be read: a refusal, the item gone, or a failure that Retry can answer. */
  readonly filesError?: "forbidden" | "notFound" | "failed" | null;
  readonly activity: readonly CardActivity[];
  readonly activityLoading: boolean;
  readonly activityFetching: boolean;
  /** The history could not be read and there is nothing to show instead. */
  readonly activityError?: boolean;
  /** Child items when the item detail carries them; the count falls back to `childProgress`. */
  readonly childItems?: readonly ItemSheetChildItem[];
  /** Whether the member follows the item; `null`/absent hides the follow chip. */
  readonly following?: boolean | null;
  /** Everyone who follows the item (the page's stack of faces). */
  readonly followers?: readonly ItemSheetFollower[];
  /** The calendar bindings that hold the item; absent or empty: no calendar notice. */
  readonly calendarLinks?: readonly ItemSheetCalendarLink[];
  /** Approvals asked about the item; absent: the page offers none. */
  readonly approvals?: readonly ItemSheetApproval[];
  /** Why the last approval request was refused, when it was. */
  readonly approvalError?: "alreadyAsked" | "failed" | null;
  /** The approvals are being read for the first time. */
  readonly approvalsLoading?: boolean;
  /** A decision or a cancel is on its way: its buttons wait. */
  readonly approvalAnswering?: boolean;
  /** The approvals could not be read and there is nothing to show instead. */
  readonly approvalsFailed?: boolean;
  /**
   * Why the last approve, reject or cancel was refused: someone decided first (`conflict`), the viewer is
   * not the person asked (`forbidden`), or anything else.
   */
  readonly approvalAnswerError?: "conflict" | "forbidden" | "failed" | null;
  /** The signed-in member: the named approver decides, the requester cancels. */
  readonly viewerUserId?: string | null;
  /** Links to other items; absent: the page says links are not available. */
  readonly links?: readonly ItemSheetLink[];
  /** Items a new link can point at. */
  readonly linkCandidates?: readonly ItemSheetLinkCandidate[];
  /** The item page's words for the links section; without it the sheet shows none. */
  readonly linksCopy?: ItemPageCopy;
  /** The labels the board offers; absent: labels cannot be edited here. */
  readonly boardLabels?: readonly CardLabel[];
  /** Files on their way to the item (progress, failures); absent: none. */
  readonly uploads?: readonly ItemPageUpload[];
  /** Why the last download did not go through, when it did not. */
  readonly fileNotice?: string | null;
  /** Who a comment can mention (people who can view the board); absent: the item's own people. */
  readonly people?: ItemPagePeople;
  /** The item's checklists with their writes; absent: the section is not shown. */
  readonly checklists?: ItemChecklistsModel;
}

/** A custom property the sheet asks the board to create. */
export interface ItemSheetNewField {
  readonly name: string;
  readonly fieldType:
    | "text"
    | "long_text"
    | "number"
    | "checkbox"
    | "select"
    | "multi_select"
    | "date"
    | "person"
    | "link"
    | "vote";
  /** Select and MultiSelect only: the first choices, each with its colour. */
  readonly options: readonly {
    readonly name: string;
    readonly color: string;
  }[];
}

export interface TaskDetailCallbacks {
  readonly onClose: () => void;
  readonly onRenameTitle: (cardId: string, patch: UpdateCardInput) => void;
  /**
   * Patches the item itself (title, start and due date). The item page's
   * "Ngày bắt đầu" uses it; the control stays disabled without it.
   */
  readonly onUpdateItem?: (
    cardId: string,
    patch: UpdateCardInput,
  ) => void | Promise<unknown>;
  readonly onToggleWatch: (watched: boolean) => void;
  /** Reads the approvals again after a failed read. */
  readonly onReloadApprovals?: () => void;
  /** Asks a board member to approve the item; "Request approval" is absent without it. */
  readonly onRequestApproval?: (approverUserId: string) => void;
  /** The named approver approves or rejects a pending request; the buttons are absent without it. */
  readonly onDecideApproval?: (
    requestId: string,
    decision: "approve" | "reject",
    comment: string | null,
  ) => void;
  /** The requester cancels a pending request; the button is absent without it. */
  readonly onCancelApproval?: (requestId: string) => void;
  /** Ticks or unticks a child item; the checkboxes stay inert without it. */
  readonly onToggleChildItem?: (childId: string, done: boolean) => void;
  /** Adds a child item with this title; the input stays inert without it. */
  readonly onAddChildItem?: (title: string) => void;
  /** Opens the full create dialog with this item as the fixed parent (a sub-item with details). */
  readonly onAddChildItemWithDetails?: () => void;
  /** Links this item to another; "Thêm" in "Liên kết" stays inert without it. */
  readonly onAddLink?: (
    itemId: string,
    relation: ItemSheetLink["relation"],
  ) => void;
  readonly onRemoveLink?: (linkId: string) => void;
  /** Registers a file chosen or dropped on the page; the drop zone stays inert without it. */
  readonly onAddFile?: (file: File) => void;
  /** Saves a stored file; a file without a public address has no download without it. */
  readonly onDownloadFile?: (file: CardFile) => void;
  readonly onDuplicate: (cardId: string) => void;
  readonly onArchive: (cardId: string) => void;
  /** Marks the item complete; absent: no menu entry. */
  readonly onComplete?: (cardId: string) => void;
  /** Reopens a completed item; absent: no menu entry. */
  readonly onReopen?: (cardId: string) => void;
  /** Opens the reminder confirmation; absent: no menu entry. */
  readonly onRemind?: (cardId: string) => void;
  /** Brings an archived item back; absent: no menu entry. */
  readonly onUnarchive?: (cardId: string) => void;
  /** Asks before deleting the item (it stays restorable for 30 days); absent: no menu entry. */
  readonly onDelete?: (cardId: string) => void;
  /** Opens the board picker for moving the item to another board; absent: no menu entry. */
  readonly onMoveToBoard?: (cardId: string) => void;
  readonly onUpdateFieldValue: (
    payload: UpdateFieldValueInput,
  ) => void | Promise<unknown>;
  /** Puts a board label on the item or takes it off; labels stay read-only without it. */
  readonly onToggleLabel?: (labelId: string, on: boolean) => void;
  /**
   * Creates a label of the board and puts it on the item; resolves false when
   * it did not go through. Without a colour the next palette tone is used.
   */
  readonly onCreateLabel?: (name: string, color?: string) => Promise<boolean>;
  /**
   * Creates a custom property of the board; resolves with its id, or null when
   * it did not go through. Absent: the sheet offers no "Thêm thuộc tính".
   */
  readonly onCreateField?: (input: ItemSheetNewField) => Promise<string | null>;
  /** Retries or drops a file row of `uploads`. */
  readonly onRetryUpload?: (uploadId: string) => void;
  readonly onDismissUpload?: (uploadId: string) => void;
  /** Deletes a stored file; resolves false when it did not go through. */
  readonly onDeleteFile?: (file: CardFile) => Promise<boolean>;
  readonly onRefreshActivity: () => void;
  /** Reads the comments again after their read failed. */
  readonly onRefreshUpdates?: () => void;
  /** Clears the download failure notice. */
  readonly onDismissFileNotice?: () => void;
  /** Reads the files again after their read failed. */
  readonly onRefreshFiles?: () => void;
  /**
   * Posts a comment. `onSuccess` clears the composer; `onSettled` runs after
   * success or failure so the composer can be used again (a failed post keeps
   * the text for a retry).
   */
  readonly onCreateUpdate: (
    input: CreateCardUpdateInput,
    options?: {
      readonly onSuccess?: () => void;
      readonly onSettled?: () => void;
    },
  ) => void;
  /** Adds (`on`) or withdraws the viewer's emoji on a comment; absent: reactions are read-only. */
  readonly onToggleReaction?: (
    updateId: string,
    emoji: string,
    on: boolean,
  ) => void;
  readonly onUpdateUpdate: (
    updateId: string,
    body: string,
    expectedVersion: number,
  ) => void;
  readonly onDeleteUpdate: (updateId: string, expectedVersion: number) => void;
  /** Resolves (`resolved`) or reopens a top-level thread; absent: threads cannot be resolved here. */
  readonly onSetUpdateResolved?: (
    updateId: string,
    resolved: boolean,
    expectedVersion: number,
  ) => void;
  readonly onSelectTab: (tab: CardDetailTab) => void;
  /** Copies the item link; the button is disabled without it. */
  readonly onCopyLink?: (cardId: string) => void;
  /** Moves the item to another board group ("Chuyển nhóm"); the promise lets the popup show the move's state. */
  readonly onMoveToGroup?: (
    cardId: string,
    groupId: string,
  ) => void | Promise<unknown>;
}
