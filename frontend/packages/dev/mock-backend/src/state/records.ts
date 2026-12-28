export interface MockUserRecord {
  id: string;
  email: string;
  name: string;
  avatarUrl: string | null;
}

export interface MockWorkspaceRecord {
  id: string;
  name: string;
  slug: string;
  plan: "free" | "pro" | "business" | "enterprise";
  icon: string;
  isPersonal: boolean;
}

export interface MockMembershipRecord {
  id: string;
  workspaceId: string;
  userId: string;
  role: "owner" | "admin" | "member" | "guest";
  status: "active" | "idle" | "offline" | "in-call";
  workload: number;
  color: string;
  joinedAt: string;
}

export interface MockWorkspaceViewRecord {
  id: string;
  workspaceId: string;
  name: string;
  type: "kanban" | "table" | "doc" | "calendar" | "timeline";
  icon: string;
  description: string;
  visibility: "private" | "workspace" | "public";
  isDefault: boolean;
  position: number;
  createdAt: string;
}

export interface MockBoardRecord {
  id: string;
  workspaceId: string;
  title: string;
  description?: string;
  background: { type: "color" | "image"; value: string };
  visibility: "private" | "workspace" | "public";
  isArchived: boolean;
  createdAt: string;
  updatedAt: string;
  /** The Space the Board is placed in (OT-4); absent = workspace level. */
  spaceId?: string | null;
  /** Board aggregate version (move-to-space `expectedVersion`). */
  version?: number;
  /** Item key prefix ("ERP" gives "ERP-142"); absent = plain numbers. */
  itemKeyPrefix?: string | null;
}

export interface MockListRecord {
  id: string;
  boardId: string;
  title: string;
  color?: string;
  position: number;
  isCollapsed: boolean;
}

export interface MockCardRecord {
  id: string;
  boardId: string;
  listId: string;
  title: string;
  description?: string;
  position: number;
  createdAt: string;
  updatedAt: string;
  /** Board item key ("ERP-142"); absent on cards seeded without one. */
  itemKey?: string | null;
  /** Parent item; a child item is never a top-level card of a group. */
  parentItemId?: string | null;
  dueAt?: string | null;
  startedAt?: string | null;
  completedAt?: string | null;
  /** Assigned people (user ids), shown as the item's members. */
  assigneeUserIds?: string[];
  /** Child progress of an item whose children are not seeded as cards. */
  childProgress?: { done: number; total: number } | null;
  /** Item aggregate version (a move's `expectedVersion`); absent = 1. */
  version?: number;
  /** Archived items leave the board read; they are not deleted. */
  isArchived?: boolean;
  /** When and by whom the item was archived (gap `CTR-GAP-WM-ITEM-STATES`). */
  archivedAt?: string | null;
  archivedByUserId?: string | null;
  /** Opens by its address but is left out of every board read (the States mockup items). */
  unlisted?: boolean;
}

export interface MockPageRecord {
  id: string;
  workspaceId: string;
  title: string;
  icon?: string;
  parentId?: string;
  /** The Space the page is placed in (OT-4); absent = workspace root. */
  spaceId?: string | null;
  /** Page aggregate version (move-to-space `expectedVersion`); absent = 1. */
  version?: number;
  /** Sibling order among pages of one parent; absent = 0. */
  position?: number;
  /** Label the tree and the breadcrumb show when it differs from the title (gap `CTR-GAP-DOCS-PAGE-EXT`). */
  navTitle?: string;
  /** Review state of the document (gap `CTR-GAP-DOCS-PAGE-EXT`); absent = draft. */
  status?: "draft" | "review" | "published";
  /** People viewing or editing the page now (gap `CTR-GAP-DOCS-PAGE-EXT`). */
  activeUserIds?: string[];
  /** Date the document takes effect; absent = none. */
  deadline?: string | null;
  /** When the page moved to the trash; absent = not in the trash. */
  trashedAt?: string | null;
  createdAt: string;
  updatedAt: string;
}

/** A notification as the app's own type reads it (`body`, never `message`). */
export interface MockNotificationRecord {
  id: string;
  workspaceId: string;
  userId: string;
  type:
    | "mention"
    | "comment"
    | "assignment"
    | "status_change"
    | "invitation"
    | "system";
  title: string;
  body: string;
  link?: string;
  isRead: boolean;
  isArchived: boolean;
  createdAt: string;
}

export interface MockBoardViewRecord {
  boardId: string;
  viewMode: string;
  viewConfig: string;
  filters?: string;
}

/** An option of a Status or Select field; Status options carry a category. */
export interface MockFieldOptionRecord {
  id: string;
  name: string;
  color: string;
  /** Fractional-index ordering key. */
  position: string;
  category?: "todo" | "in_progress" | "review" | "done";
}

export interface MockColumnRecord {
  id: string;
  boardId: string;
  name: string;
  fieldType: string;
  settings?: string;
  /** The default value for a new item, a JSON value (what `defaultValueJson` stores). */
  defaultValue?: string;
  position: number;
  isHidden?: boolean;
  /** Options of a Status or Select field, in position order. */
  options?: MockFieldOptionRecord[];
  /** Field aggregate version (an option write's `expectedVersion`); absent = 1. */
  version?: number;
}

/** A field deleted from a board, kept for 30 days (`WorkManagement.BoardFields.Deleted`). */
export interface MockDeletedColumnRecord {
  column: MockColumnRecord;
  deletedAt: string;
  restorableUntil: string;
  deletedByName: string;
  valueCount: number;
}

/** A board member (`WorkManagement.Boards.GetMembers` / `/full` members). */
export interface MockBoardMemberRecord {
  boardId: string;
  userId: string;
  role: "Owner" | "Admin" | "Member" | "Observer" | "Guest";
  joinedAt: string;
}

/** An explicit board access entry for one user (Governance grant). */
export interface MockBoardGrantRecord {
  boardId: string;
  userId: string;
  level: "viewer" | "commenter" | "editor" | "manager";
  grantedByUserId: string;
}

/**
 * The board's audience as the access read reports it. The mock cannot
 * enumerate who reaches a board, so the summary is seeded data.
 */
export interface MockBoardAudienceRecord {
  boardId: string;
  sources: {
    kind: "space" | "team" | "user" | "guest";
    id: string | null;
    name: string | null;
    count: number;
  }[];
  guestCount: number;
}

export interface MockLabelRecord {
  id: string;
  boardId: string;
  name: string;
  color: string;
  /** The label version a write names; starts at 1 and moves on every update. */
  version?: number;
}

export interface MockCardLabelRecord {
  id: string;
  cardId: string;
  labelId: string;
}

export interface MockChecklistRecord {
  id: string;
  cardId: string;
  title: string;
  position: number;
  /** Rises by one with every change to the list or to one of its items. */
  version: number;
}

export interface MockChecklistItemRecord {
  id: string;
  checklistId: string;
  title: string;
  isChecked: boolean;
  dueDate?: string | null;
  assigneeId?: string | null;
  position?: number;
}

export interface MockCommentRecord {
  id: string;
  cardId: string;
  userId: string;
  contentMd: string;
  createdAt: string;
  updatedAt?: string;
  /** Files that came with the comment (ids of the card's attachments). */
  attachmentIds?: string[];
  /** The top-level comment this one answers (replies are one level deep). */
  parentId?: string;
  /** The people the comment mentions (the producer keeps only people who can view the item). */
  mentionedUserIds?: string[];
  /** Who chose which emoji. */
  reactions?: { emoji: string; userId: string }[];
}

/** A file attached to an item (`GET /board-items/{id}/attachments`). */
export interface MockAttachmentRecord {
  id: string;
  cardId: string;
  filename: string;
  sizeBytes: number;
  contentType: string;
  uploadedBy: string;
  createdAt: string;
  /** Set for a web link; a stored file has none. */
  url?: string;
}

/** A file attached to a Documents page (`GET /pages/{id}/attachments`); the bytes are kept. */
export interface MockPageAttachmentRecord {
  id: string;
  pageId: string;
  filename: string;
  sizeBytes: number;
  contentType: string;
  uploadedBy: string;
  createdAt: string;
  bytes: Uint8Array;
  /** Set for a registered link: no bytes are kept, the page opens this address. */
  url?: string;
}

/**
 * A link between two items of a board: a finish-to-start dependency (`to`
 * waits for `from`) or a plain relation (gap `CTR-GAP-WM-ITEM-LINKS`). Ends
 * are item ids or plan item ids.
 */
export interface MockItemLinkRecord {
  id: string;
  boardId: string;
  from: string;
  to: string;
  kind: "dependency" | "related";
}

export interface MockCardFieldValueRecord {
  id: string;
  cardId: string;
  fieldDefinitionId: string;
  value: unknown;
}

export interface MockUserPreferencesRecord {
  userId: string;
  theme: "system" | "light" | "dark";
  colorTheme: string;
  sidebarCollapsed: boolean;
  defaultView: string;
}

export interface MockBlockRecord {
  id: string;
  pageId: string;
  parentBlockId?: string | null;
  type: string;
  properties: string;
  position: number;
  version: number;
  createdByUserId: string;
  createdAt: string;
  updatedAt?: string | null;
}

export interface MockPageCommentRecord {
  id: string;
  pageId: string;
  userId: string;
  contentMd: string;
  createdAt: string;
  updatedAt?: string | null;
  /** When the thread was resolved; absent while it is open. */
  resolvedAt?: string | null;
  /** The quoted range of a block the comment points at (page comments only). */
  anchor?: { blockId: string; quote: string; start: number; end: number };
  /** The people the comment mentions (the producer keeps only people who can view the page). */
  mentionedUserIds?: string[];
}

export interface MockPageHistoryRecord {
  id: string;
  pageId: string;
  actorId: string;
  action: string;
  resourceTitle?: string | null;
  /** A version the member named (gap `CTR-GAP-DOCS-PAGE-EXT`). */
  versionName?: string | null;
  createdAt: string;
}

/** A history entry of a page: the blocks and title the page had when it was taken. */
export interface MockPageVersionRecord {
  id: string;
  pageId: string;
  versionNumber: number;
  kind: "automatic" | "named" | "restore";
  name: string | null;
  createdBy: string | null;
  createdAt: string;
  title: string;
  /** The page's blocks as they were (a copy; never edited). */
  blocks: MockBlockRecord[];
}

/** A workspace page template: a copy of a page's title, icon and blocks. */
export interface MockPageTemplateRecord {
  id: string;
  workspaceId: string;
  name: string;
  description: string | null;
  title: string;
  icon: string;
  createdBy: string | null;
  createdAt: string;
  blocks: MockBlockRecord[];
  /** The version a rename, archive or delete quotes (the producer starts a saved template at 2). */
  version: number;
  /** An archived template leaves the list; pages made from it are unchanged. */
  archived: boolean;
}
