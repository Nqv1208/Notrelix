import type { ID } from "./ids";
import type { DocsUser } from "./user";
import type { LinkedTask, LinkedBoard } from "./integration";
import type { Block } from "./block";

export type PageStatus = "active" | "archived";

export interface CollaborativeMetadata {
  version: number;
  lockOwnerId: ID | null;
  activeUserIds: ID[];
  lastSyncedAt: string;
  realtimeChannel: string;
  aiSummaryStatus: "idle" | "queued" | "ready";
}

export interface Page {
  id: ID;
  workspaceId: ID;
  workspaceSlug: string;
  title: string;
  /** Short name the tree and breadcrumb show when it differs from the title. */
  navTitle?: string;
  icon: string | null;
  coverUrl: string | null;
  coverColor: string;
  parentId: ID | null;
  position: number;
  /** Date the document takes effect (`PageDto.deadline`), when set. */
  deadline: string | null;
  status: PageStatus;
  isPublished: boolean;
  isShared: boolean;
  tags: string[];
  authorId: ID;
  lastEditedById: ID;
  lastEditedAt: string;
  createdAt: string;
  updatedAt: string;
  collaboratorIds: ID[];
  metadata: CollaborativeMetadata;
  linkedTaskIds: ID[];
  linkedBoardIds: ID[];
  /**
   * The Page aggregate version (`PageDto.version`), sent back as the
   * `expectedVersion` of a versioned write such as a move to a Space; `null`
   * when the producer did not report it, in which case no versioned write is
   * offered.
   */
  version: number | null;
  /**
   * The Workspaces Space the page is placed in; `null` at the workspace root
   * and when the caller cannot see that Space (GOV-029).
   */
  spaceId?: ID | null;
  /** Whether the caller may edit the page, as the server decides it for a write; absent when it did not say. */
  canEdit?: boolean;
  /** `live` once the page is edited in a shared document. */
  editMode?: "classic" | "live";
  /** When the page went to the trash; absent for an active page. */
  trashedAt?: string;
  /** Whether the caller may restore the trashed page; absent when the server did not say. */
  canRestore?: boolean;
  /** People the page names (on it, editors, commenters) with their names (gap `CTR-GAP-DOCS-PAGE-EXT`). */
  people?: { id: ID; name: string }[];
}

/** `Documents.Pages.MoveToSpace`: a root page moves with its subtree. */
export interface MovePageToSpacePayload {
  pageId: ID;
  /** `null` moves the page back to the workspace level. */
  spaceId: ID | null;
  expectedVersion: number;
}

/** `Documents.Pages.Move`: a page moves with its subtree under another page, or to the top of its Space. */
export interface MovePagePayload {
  pageId: ID;
  /** `null` makes the page a root page of its Space. */
  parentId: ID | null;
  expectedVersion: number;
}

export interface BreadcrumbItem {
  id: ID;
  title: string;
  icon: string | null;
  /** The viewer may not see this ancestor: no id, title or icon; a run of them is one crumb. */
  unavailable?: boolean;
}

export interface PageDetail extends Page {
  blocks: Block[];
  breadcrumb: BreadcrumbItem[];
  collaborators: DocsUser[];
  linkedTasks: LinkedTask[];
  linkedBoards: LinkedBoard[];
}

export interface PageActivity {
  id: ID;
  pageId: ID;
  actorId: ID;
  action: "created" | "edited" | "commented" | "shared" | "moved" | "published";
  targetLabel: string;
  /** The name a member gave this version, when they did. */
  versionName?: string;
  createdAt: string;
}

export interface CreatePagePayload {
  title: string;
  workspaceId: ID;
  workspaceSlug?: string;
  parentId?: ID | null;
  templateId?: ID;
  /** Create a root page in this Space (a nested page follows its parent). */
  spaceId?: ID | null;
  /** One per user action; the same key only to retry that action (the producer replays it for a day). */
  idempotencyKey?: string;
}

export interface UpdatePagePayload {
  title?: string;
  /** The page `version` the editor read; a rename sends it and a stale one answers 412. */
  expectedVersion?: number | null;
  icon?: string | null;
  coverUrl?: string | null;
  coverColor?: string;
  status?: PageStatus;
  isPublished?: boolean;
  tags?: string[];
}
