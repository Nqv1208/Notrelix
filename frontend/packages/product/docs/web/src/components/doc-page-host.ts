import type { ReactNode } from "react";
import type { BlockType, Page } from "@notrelix/docs-core";
import type { DocsRealtime } from "@notrelix/docs-collaboration";
import type {
  DocBoardEmbed,
  DocMentionPeople,
  DocPerson,
  DocPickerBoardView,
  DocPublicLinkView,
  DocShareInviteLevel,
  DocShareView,
  DocSpaceView,
  DocTaskRef,
  DocTaskResolution,
} from "./doc-page-models";

/**
 * Facts the Documents context does not own, composed by the host app:
 * the department (Workspaces), people (Identity), the tasks a page refers to
 * (Work Management) and who the viewer is. Absent facts hide their part of
 * the page instead of guessing.
 */
export interface DocPageHost {
  /** The department that holds the page; `null` at the workspace level. */
  readonly space: DocSpaceView | null;
  /** A member's initials and colour; unknown people get a neutral entry. */
  readonly personFor: (userId: string) => DocPerson;
  /** Referenced tasks by id; an id the viewer cannot read is restricted. */
  readonly tasks: ReadonlyMap<string, DocTaskResolution>;
  /** Whether the task reads have settled (restricted vs still loading). */
  readonly tasksReady: boolean;
  /** The board the page's task table reads from. */
  readonly board: { readonly name: string; readonly href?: string } | null;
  /** Embedded boards by id, read with the viewer's own access; omitted shows none. */
  readonly boards?: ReadonlyMap<string, DocBoardEmbed>;
  /** Boards the viewer may embed; omitted offers no board reference. */
  readonly boardChoices?: readonly DocPickerBoardView[];
  /** Tasks matching a typed key or title, for the mention list. */
  readonly suggestTasks: (query: string) => readonly DocTaskRef[];
  /**
   * The people the mention list offers for the text after "@" (the host reads them from the server for the
   * `mentionQuery` it was given; only people who can view the page); omitted offers none.
   */
  readonly mentionPeople?: DocMentionPeople;
  /** The share dialog's facts; `null` keeps Share disabled. */
  readonly share: DocShareView | null;
  /** Why the viewer sees a private department's page, when they do. */
  readonly viewerReason: "workspace-admin" | null;
  /** The viewer's own user id (not shown among the people on the page). */
  readonly viewerId?: string;
  /** Whether the viewer may edit the page. */
  readonly canEdit: boolean;
  /** The viewer is an Owner or Admin of the workspace: only they are offered the whole-workspace export. */
  readonly isWorkspaceAdmin?: boolean;
  /** The block types the producer stores; omitted offers every type. */
  readonly blockTypes?: readonly BlockType[];
  /** The page's public link: absent for a person who may not share the page, which hides the section. */
  readonly publicLink?: {
    readonly view: DocPublicLinkView;
    readonly create: (days: number) => void;
    readonly revoke: (linkId: string) => void;
    readonly rotate: (linkId: string) => void;
    readonly dismissCreated: () => void;
    readonly retry: () => void;
  };
  /** Gives a workspace member access to the page at a level; omitted offers no invite. */
  readonly onShareInvite?: (
    userId: string,
    level: DocShareInviteLevel,
  ) => Promise<void>;
  /** Whether a checklist line can become a work item; omitted offers it. */
  readonly canConvertTodo?: boolean;
  /** Boards the viewer may add items to (the convert-to-task dialog); omitted lists none. */
  readonly convertBoards?: readonly {
    readonly id: string;
    readonly title: string;
  }[];
  /** Groups of the board chosen in the convert dialog; `null` while they load. */
  readonly convertGroups?:
    readonly { readonly id: string; readonly name: string }[] | null;
  /** The name of a department (Space) by id, for lists of pages. */
  readonly spaceNameFor?: (spaceId: string) => string | null;
  /** Tells the viewer something that happened outside their action (a toast), with a way back when there is one. */
  readonly notify?: (
    message: string,
    action?: { readonly label: string; readonly run: () => void },
  ) => void;
  /**
   * The viewer's own pin of the page in the workspace navigation (owned by Workspaces); absent while the pins are
   * unavailable, which hides the star. `toggle` saves the wanted state and calls `onError` after rolling back.
   */
  readonly pin?: {
    readonly pinned: boolean;
    readonly pending: boolean;
    readonly toggle: (pinned: boolean, onError: () => void) => void;
  };
  /** Leaves the open page (after it moved to the trash). */
  readonly leaveDoc?: () => void;
  /** The realtime transport; omitted, the page does not follow others' changes. */
  readonly realtime?: DocsRealtime;
  /** The workspace's own locale-independent "now" (tests fix the clock). */
  readonly now: Date;
  /** Opens another page (host routing). */
  readonly openPage?: (pageId: string) => void;
  /** Link of a board, from the host router. */
  readonly pageHref?: (pageId: string) => string;
  /**
   * An action the host adds to the page header, before Share (UC-CHT-H11: the Discuss entry of the channels linked to this
   * page). Documents does not know what it is; it renders nothing around it, so a host action that has nothing to show
   * collapses with no gap. Absent: the header is as before.
   */
  readonly headerAction?: ReactNode;
}

export interface DocPageHostInput {
  readonly workspaceId: string;
  readonly pageId: string;
  readonly page: Page | null;
  /** Task ids the page refers to, in reading order. */
  readonly taskIds: readonly string[];
  /** Linked board ids found on the page's blocks. */
  readonly boardIds: readonly string[];
  /** The text after "@" while the mention list is open, else `null`. */
  readonly mentionQuery: string | null;
  /** The board chosen in the convert-to-task dialog, else `null`. */
  readonly convertBoardId: string | null;
}

export type UseDocPageHost = (input: DocPageHostInput) => DocPageHost;
