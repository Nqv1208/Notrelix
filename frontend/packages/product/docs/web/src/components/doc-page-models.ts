/**
 * View models of the document page (`Final-Docs.dc.html`). The container maps
 * Documents state (page, blocks, comments, history) and the host-composed
 * facts (department, people, referenced tasks) into these; the pure surfaces
 * only render them.
 */
import type { BlockType, Mark } from "@notrelix/docs-core";

/** The department/identity colours of the design (one fill in every appearance). */
export type DocTone = "blue" | "gold" | "coral" | "sage" | "crimson" | "violet";

export interface DocPerson {
  readonly id: string;
  readonly name: string;
  readonly initials: string;
  readonly tone: DocTone;
}

/**
 * The people "@" offers for the typed text, as the server answered (only people who can view the page).
 * `loading`: no answer yet; `error`: the read failed and `onRetry` repeats it.
 */
export interface DocMentionPeople {
  readonly people: readonly DocPerson[];
  /** Teams of the Workspace whose name matches (UC-COL-B04); comment fields only. */
  readonly teams?: readonly DocMentionTeam[];
  readonly status: "loading" | "error" | "success";
  readonly onRetry?: () => void;
}

/** A Team "@" may name in a comment: each member who can open the page is told, once. */
export interface DocMentionTeam {
  readonly id: string;
  readonly name: string;
  readonly memberCount: number;
  readonly tone: DocTone;
}

export type DocTaskStatus = "todo" | "doing" | "review" | "done";

/** How a task's due date reads next to it (the container does the date math). */
export type DocTaskDue =
  | { readonly kind: "overdue"; readonly days: number }
  | { readonly kind: "today" }
  | { readonly kind: "date"; readonly label: string }
  | { readonly kind: "done"; readonly label: string };

export interface DocTaskRef {
  readonly id: string;
  /** Item key such as `ERP-144`. */
  readonly key: string;
  readonly title: string;
  readonly status: DocTaskStatus;
  readonly assignee: DocPerson | null;
  readonly due: DocTaskDue | null;
  readonly href?: string;
}

/** A referenced task the viewer cannot read (never says whether it exists). */
export interface DocTaskRestricted {
  readonly id: string;
  readonly restricted: true;
}

export type DocTaskResolution = DocTaskRef | DocTaskRestricted;

export function isRestrictedTask(
  task: DocTaskResolution,
): task is DocTaskRestricted {
  return "restricted" in task;
}

/** Inline content of a text block. */
export type DocSegment =
  | {
      readonly kind: "text";
      readonly text: string;
      readonly marks?: readonly Mark[];
    }
  | { readonly kind: "task"; readonly task: DocTaskResolution }
  /** Text a comment is anchored to (yellow mark). */
  | { readonly kind: "mark"; readonly text: string }
  /** Version compare: text added since the viewed version / removed since. */
  | { readonly kind: "ins"; readonly text: string }
  | { readonly kind: "del"; readonly text: string };

export type DocBlockFormat = {
  readonly bold?: boolean;
  readonly italic?: boolean;
  readonly underline?: boolean;
  readonly strike?: boolean;
  readonly align?: "left" | "center" | "right" | "justify";
};

interface DocBlockBase {
  readonly id: string;
  /** Rows only present in the version being compared (green). */
  readonly inserted?: boolean;
}

/** A block of inline text: a paragraph, a list item or a quote. */
export interface DocTextBlock extends DocBlockBase {
  readonly kind: "paragraph" | "numbered" | "bulleted" | "quote";
  readonly type: BlockType;
  /** Segments as stored (text and task references). */
  readonly segments: readonly DocSegment[];
  readonly format?: DocBlockFormat;
}

export type DocBlockView =
  | (DocBlockBase & {
      readonly kind: "heading";
      readonly level: 1 | 2 | 3;
      readonly text: string;
      readonly format?: DocBlockFormat;
    })
  | DocTextBlock
  | (DocBlockBase & {
      readonly kind: "todo";
      readonly text: string;
      readonly checked: boolean;
      /** The work item the line was turned into (no more "Chuyển thành việc"). */
      readonly linkedTaskId?: string;
    })
  | (DocBlockBase & {
      readonly kind: "callout";
      readonly text: string;
    })
  | (DocBlockBase & {
      readonly kind: "code";
      readonly text: string;
    })
  | (DocBlockBase & { readonly kind: "divider" })
  /** The page's headings as links, in reading order. */
  | (DocBlockBase & {
      readonly kind: "tableOfContents";
      readonly entries: readonly {
        readonly id: string;
        readonly level: 1 | 2 | 3;
        readonly text: string;
      }[];
    })
  /** A link to another page; `title` is null while none is chosen or when it cannot be read. */
  | (DocBlockBase & {
      readonly kind: "pageReference";
      readonly pageId: string | null;
      readonly title: string | null;
      readonly icon: string | null;
      readonly href?: string;
      /** A page is named but the viewer cannot read it (never says whether it exists). */
      readonly unavailable: boolean;
    })
  | (DocBlockBase & {
      readonly kind: "liveTable";
      readonly boardId: string | null;
      /**
       * `unset`: no board chosen. `loading`: the board read is pending.
       * `unavailable`: the viewer cannot read the board (never says whether
       * it exists). `ready`: the board's own facts follow.
       */
      readonly state: "unset" | "loading" | "ready" | "unavailable";
      readonly boardName: string;
      readonly filterLabel: string;
      readonly boardHref?: string;
      /** Items on the board by status, for the compact summary. */
      readonly counts?: Readonly<Record<DocTaskStatus, number>>;
      readonly total?: number;
      readonly tasks: readonly DocTaskResolution[];
    });

/** What the host knows of an embedded board, read with the viewer's own access. */
export interface DocBoardEmbed {
  readonly state: "loading" | "ready" | "unavailable";
  readonly name: string;
  readonly href?: string;
  readonly counts: Readonly<Record<DocTaskStatus, number>>;
  readonly total: number;
  /** The first few items, in board order. */
  readonly tasks: readonly DocTaskRef[];
}

/** A board the picker offers for a board reference. */
export interface DocPickerBoardView {
  readonly id: string;
  readonly title: string;
}

/** The viewer-facing facts of the document's department (Space). */
export interface DocSpaceView {
  readonly id: string;
  readonly name: string;
  readonly mark: string;
  readonly tone: DocTone;
  readonly visibility: "private" | "workspace";
  /** A top-level department (named "Phòng …"), not a group inside one. */
  readonly department?: boolean;
}

export interface DocChip {
  readonly id: string;
  readonly kind: "scope" | "date" | "board" | "version";
  readonly label: string;
  readonly href?: string;
}

export interface DocHeaderView {
  readonly title: string;
  readonly crumbs: readonly string[];
  /** "Đỗ Khánh Linh sửa lúc 16:40 hôm qua" parts. */
  readonly editedBy: string | null;
  readonly editedAt: string | null;
  readonly presence: readonly DocPerson[];
  /** The page's icon; the producer's default (a plain page) reads as none. */
  readonly icon?: string | null;
}

export type DocSaveState = "saved" | "saving" | "error" | "offline";

export interface DocTocEntry {
  readonly id: string;
  readonly level: 1 | 2 | 3 | 4;
  readonly text: string;
  readonly active?: boolean;
}

/** What a mention chip or a page reference in the text points at, from the host. */
export interface DocMarkTargets {
  /** The member behind a mention (a neutral entry when not known). */
  readonly person: (userId: string) => DocPerson;
  /** The page when the viewer can read it; `null` reads as unavailable. */
  readonly page: (pageId: string) => { readonly title: string } | null;
  readonly openPage?: (pageId: string) => void;
}

export interface DocCommentView {
  readonly id: string;
  readonly author: DocPerson;
  /** Text the comment is anchored to, when it carries one. */
  readonly quote: string | null;
  /** The quote is a stored text anchor (it can be revealed in the page). */
  readonly anchored?: boolean;
  /** The anchored text is no longer on the page. */
  readonly detached?: boolean;
  /** The thread being looked at (clicked in the text or in the panel). */
  readonly active?: boolean;
  readonly body: string;
  readonly when: string;
  /** When it was written (ISO), for the "read up to here" line (UC-COL-G14). */
  readonly at?: string;
  /** The thread was marked resolved; its text is no longer highlighted. */
  readonly resolved?: boolean;
  /** The viewer wrote it. */
  readonly mine?: boolean;
  /** The viewer may delete it: its author, or a moderator of the page (the server decides; owner decision 2026-12-06). */
  readonly canDelete?: boolean;
  /** The viewer started the thread or may edit the page: only they resolve or reopen it. */
  readonly canResolve?: boolean;
  /** Answers to this comment, oldest first (one level deep). */
  readonly replies?: readonly DocCommentView[];
  /** Emoji on the comment (UC-COL-A11), palette order. */
  readonly reactions?: readonly DocCommentReactionView[];
}

export interface DocCommentReactionView {
  readonly emoji: string;
  readonly count: number;
  /** The viewer chose this emoji. */
  readonly mine: boolean;
  /** Who chose it, for the chip's title. */
  readonly names: readonly string[];
}

export interface DocVersionView {
  readonly id: string;
  /** The number the history gives the entry ("phiên bản 12"). */
  readonly number: number;
  readonly kind: "automatic" | "named" | "restore";
  readonly author: DocPerson;
  readonly time: string;
  /** Day group heading ("Hôm qua", "03/11/2026"). */
  readonly day: string;
  /** The moment as the viewing bar says it ("11:05 ngày 03/11"). */
  readonly stamp: string;
  /** What the entry is, beside its time ("Tự động", "Trước khi khôi phục phiên bản 9"). */
  readonly tag: string;
  readonly name?: string;
  readonly current?: boolean;
}

export interface DocRelatedDoc {
  readonly id: string;
  readonly kind: "doc" | "task";
  readonly title: string;
  readonly detail: string;
  readonly href?: string;
}

/** The levels the Share dialog gives when inviting; Manager stays with the page creator and the workspace admins. */
export type DocShareInviteLevel = "view" | "comment" | "edit";

export interface DocShareMember {
  readonly id: string;
  readonly kind: "person" | "team";
  readonly person?: DocPerson;
  readonly name: string;
  readonly detail: string;
  readonly outside?: boolean;
  readonly you?: boolean;
  /** The member who created the page (shows the creator label). */
  readonly creator?: boolean;
  readonly level: "manage" | "edit" | "comment" | "view";
  /** The page creator's level is fixed and not a menu. */
  readonly fixed?: boolean;
}

/**
 * The public link section of the Share dialog (owner decision 2026-12-06): the workspace switch, the page's open public
 * links and, for a moment after one is made, its address. Absent for a person who may not share the page.
 */
export interface DocPublicLinkView {
  readonly status: "loading" | "ready" | "error";
  /** The workspace setting "Allow public page links"; `null` while it is unknown. */
  readonly allowed: boolean | null;
  readonly links: readonly {
    readonly id: string;
    readonly createdAt: string | null;
    readonly expiresAt: string | null;
  }[];
  /** The address of the link made a moment ago: shown once, never read back from the server. */
  readonly createdUrl: string | null;
  readonly busy: boolean;
  readonly failed: "create" | "revoke" | "rotate" | null;
}

export interface DocShareView {
  readonly space: DocSpaceView;
  readonly publicLink?: DocPublicLinkView;
  readonly spaceMemberCount: number | null;
  readonly members: readonly DocShareMember[];
  /**
   * Workspace members the viewer may give access to; omitted keeps the invite
   * field disabled (the viewer cannot manage the page's permissions).
   */
  readonly candidates?: readonly DocPerson[];
}

/** A trashed page in the trash list. */
export interface DocTrashPageView {
  readonly id: string;
  readonly title: string;
  readonly icon: string | null;
}

export interface DocTrashView {
  readonly pages: readonly DocTrashPageView[];
  readonly loading: boolean;
  /** A restore or delete failed. */
  readonly failed: boolean;
  /** It failed because the caller may not change some page under the page. */
  readonly subtreeRefused: boolean;
  /** The page a write is running on. */
  readonly busyId: string | null;
  /** The list itself could not be read. */
  readonly listFailed: boolean;
  /** More trashed pages can be read. */
  readonly hasMore: boolean;
  /** The next page of the list is being read. */
  readonly loadingMore: boolean;
}

/** The "Move to" dialog: where the open page and the pages under it can go. */
export interface DocMovePageView {
  /** Pages the open page may be put under (not itself, its own pages or its current parent). */
  readonly pages: readonly DocPickerPageView[];
  /** The page is nested, so it can also go to the top of its Space. */
  readonly canTopLevel: boolean;
  readonly busy: boolean;
  /** Why the last move failed. */
  readonly failure: "conflict" | "subtree" | "rule" | "failed" | null;
}

/** The confirmation before a page with pages under it goes to the trash. */
export interface DocTrashConfirmView {
  /** Pages under the open page that go with it. */
  readonly below: number;
  readonly busy: boolean;
  readonly failed: boolean;
  /** It failed because the caller may not change some page under the page. */
  readonly subtreeRefused: boolean;
}

/** A page the picker offers for a page reference. */
export interface DocPickerPageView {
  readonly id: string;
  readonly title: string;
  readonly icon: string | null;
  /** The department it sits in. */
  readonly detail: string | null;
}

/** The convert-to-task dialog: boards the viewer can add to and the chosen board's groups. */
export interface DocConvertView {
  readonly boards: readonly { readonly id: string; readonly title: string }[];
  /** The groups of the chosen board; `null` while they load. */
  readonly groups:
    readonly { readonly id: string; readonly name: string }[] | null;
  readonly boardId: string | null;
  readonly lineText: string;
  readonly busy: boolean;
  readonly failed: boolean;
  /**
   * The step a failed conversion stopped at; past `item` the task exists and
   * asking again finishes the conversion instead of making another task.
   */
  readonly failedStep?: "item" | "link" | "line" | null;
}

/** The open page is in the trash: readable, never editable (UC-DCT-I06). */
export interface DocTrashedView {
  /** When it went to the trash, worded for the reader. */
  readonly when: string;
  /** The viewer may take it out of the trash (ArchivePage); anyone else only reads the note. */
  readonly canRestore: boolean;
  readonly busy: boolean;
  readonly failed: boolean;
}

/** What the history dialogs show while a write runs or after it failed. */
export interface DocHistoryActionView {
  /** The compared version can be restored (the viewer may edit). */
  readonly canRestore: boolean;
  readonly saving: boolean;
  readonly saveFailed: boolean;
  readonly restoring: boolean;
  /** `conflict` = the page changed since it was read (nothing was restored). */
  readonly restoreFailed: "conflict" | "failed" | null;
  /** How many blocks changed since the page was read, when a restore found a conflict. */
  readonly conflictCount?: number;
  /** The clock time the conflict was found, as the dialog says it. */
  readonly conflictTime?: string;
}

/** The "Save as template" dialog's write state. */
export interface DocTemplateActionView {
  readonly saving: boolean;
  readonly failed: boolean;
  /** The save was refused (403): the caller may not save a template from this page. */
  readonly forbidden?: boolean;
}

/** How an icon write ended; the picker words it. `gone` = the page is in the trash or no longer there. */
export type DocIconOutcome =
  "saved" | "conflict" | "invalid" | "forbidden" | "gone" | "failed";

/** The ZIP export of a subtree or a workspace while it runs or after it failed. */
export interface DocExportView {
  readonly scope: "subtree" | "workspace";
  /** `running` reads the list then each page; `done` is not drawn (the dialog closes when the file is saved). */
  readonly status: "running" | "failed" | "forbidden" | "empty";
  /** Pages written so far and in all (`total` 0 while the list is read). */
  readonly done: number;
  readonly total: number;
}

/** One template of the gallery, as its row shows it. */
export interface DocTemplateRowView {
  readonly id: string;
  readonly name: string;
  readonly description: string | null;
  readonly blockCount: number;
  /** The caller saved it or is a Workspace Admin. */
  readonly canManage: boolean;
}

/** The templates dialog: the list and what the last write on a row answered. */
export interface DocTemplatesView {
  readonly status: "loading" | "error" | "ready";
  readonly templates: readonly DocTemplateRowView[];
  /** The row a write is running on. */
  readonly busyId: string | null;
  /** `conflict` = the template changed since the list was read (nothing was written). */
  readonly failure: {
    readonly id: string;
    readonly kind: "conflict" | "forbidden" | "notFound" | "failed";
  } | null;
}

/** The import dialog's state: reading and cleaning the file, then creating the page. */
export interface DocImportView {
  readonly busy: boolean;
  /** Why the chosen file was refused or could not be imported. */
  readonly error: "unsupported" | "tooLarge" | "empty" | "failed" | null;
  readonly fileName: string | null;
  /** Images of a Word file that were not imported. */
  readonly imagesDropped: number;
}

export type DocPanelTab = "links" | "files" | "toc" | "comments" | "activity";

/** One line of the page's activity feed (UC-DCT-J08): who did what, and when. */
export interface DocActivityEntry {
  readonly id: string;
  readonly actor: string;
  readonly phrase: string;
  /** ISO time for `<time dateTime>`. */
  readonly at: string;
  readonly when: string;
}

/** The Activity tab: who renamed, moved, trashed or restored the page, newest first. */
export interface DocActivityPanel {
  readonly status: "loading" | "error" | "ready";
  readonly entries: readonly DocActivityEntry[];
  readonly onRetry: () => void;
}

/** One attachment of the page as the Files tab shows it. */
export interface DocFileEntry {
  readonly id: string;
  readonly name: string;
  /** Size and type, uploader and date, already worded. */
  readonly detail: string;
  readonly kind: "file" | "link";
  /** A link's address, set only when it is an absolute http or https one. */
  readonly href: string | null;
}

export type DocFilesStatus =
  "loading" | "ready" | "error" | "denied" | "notFound";

/** Why a link could not be registered. */
export type DocLinkFailure =
  "invalid" | "limitReached" | "forbidden" | "notFound" | "network" | "failed";

/**
 * The page's attachments (UC-COL-B08 to B10): everyone who can view the page
 * lists and opens them; editors also add a link and delete.
 */
export interface DocFilesPanel {
  readonly status: DocFilesStatus;
  readonly entries: readonly DocFileEntry[];
  readonly canEdit: boolean;
  readonly onRetry: () => void;
  /** Saves a stored file to the device (the page words a failure itself). */
  readonly onDownload: (id: string) => Promise<void>;
  readonly onDelete: (id: string) => Promise<void>;
  /** Registers a link; answers why it failed, or null when it is stored. */
  readonly onAddLink: (link: {
    readonly url: string;
    readonly name: string;
  }) => Promise<DocLinkFailure | null>;
}

export type DocOverlay =
  | { readonly kind: "none" }
  | { readonly kind: "fileMenu"; readonly downloadOpen?: boolean }
  | { readonly kind: "share" }
  | { readonly kind: "trash" }
  | { readonly kind: "trashPage"; readonly below: number }
  | { readonly kind: "movePage" }
  | { readonly kind: "saveVersion" }
  | { readonly kind: "restoreVersion" }
  | { readonly kind: "saveTemplate" }
  | { readonly kind: "templates" }
  | { readonly kind: "importPage" }
  | { readonly kind: "shortcuts" }
  | { readonly kind: "wordCount" }
  | { readonly kind: "pageInfo" }
  | { readonly kind: "pageSetup" }
  | { readonly kind: "pagePicker"; readonly blockId: string }
  | { readonly kind: "boardPicker"; readonly blockId: string }
  | {
      readonly kind: "convertTask";
      readonly blockId: string;
      readonly boardId: string | null;
    }
  | {
      readonly kind: "slash";
      readonly blockId: string;
      readonly query: string;
      /** The text typed in the block so far. */
      readonly text: string;
      readonly before: string;
    }
  | {
      readonly kind: "mention";
      readonly blockId: string;
      readonly query: string;
      readonly text: string;
      /** The text before the caret, where the "@query" ends. */
      readonly before: string;
    };

/** A member's edit a stored change replaced, kept until they use or drop it. */
export interface DocRecoveryView {
  readonly id: string;
  /** The text the member had in the block (empty when they removed it); a table lists its cells. */
  readonly text: string;
  /** The block is a table: one block holds every cell, so edits to different cells conflict. */
  readonly table?: boolean;
}

export interface DocPageCallbacks {
  readonly onRecoveryCopy?: (id: string) => void;
  readonly onRecoveryReapply?: (id: string) => void;
  readonly onRecoveryDismiss?: (id: string) => void;
  /** Copies the text that was never stored after the right to edit was lost. */
  readonly onAccessLostCopy?: () => void;
  /** Leaves the page after the right to edit was lost; omitted offers no button. */
  readonly onLeavePage?: () => void;
  /** Reads the page again after a load failed. */
  readonly onRetryLoad?: () => void;
  readonly onTitleCommit?: (title: string) => void;
  readonly onBlockCommit?: (blockId: string, text: string) => void;
  readonly onBlockTrigger?: (
    blockId: string,
    trigger: {
      readonly kind: "slash" | "mention";
      readonly query: string;
      /** The stored text of the block and the part of it before the caret. */
      readonly text: string;
      readonly before: string;
    },
  ) => void;
  readonly onBlockTriggerClose?: () => void;
  readonly onTodoToggle?: (blockId: string, checked: boolean) => void;
  /** Opens the convert-to-task dialog for a checklist line. */
  readonly onTodoConvert?: (blockId: string) => void;
  /** Set while a later window of blocks failed to load; reads it again, keeping what shows. */
  readonly onRetryBlocks?: () => void;
  /** No connection: structural actions are off and say why. */
  readonly offline?: boolean;
  readonly onConvertBoard?: (boardId: string) => void;
  readonly onConvertConfirm?: (
    blockId: string,
    target: { readonly boardId: string; readonly groupId: string },
  ) => void;
  /** Moves the open page to the trash (asks first when pages sit under it). */
  readonly onTrashPage?: () => void;
  /** The person confirmed moving the open page and the pages under it. */
  readonly onConfirmTrashPage?: () => void;
  readonly onOpenTrash?: () => void;
  /** Opens the "Move to" dialog for the open page. */
  readonly onMovePage?: () => void;
  /** Moves the open page under a page (`null` = the top of its Space). */
  readonly onMovePageTo?: (parentId: string | null) => void;
  readonly onLoadMoreTrash?: () => void;
  readonly onRetryTrash?: () => void;
  readonly onRestorePage?: (pageId: string) => void;
  /** Takes the open (trashed) page out of the trash, from the notice above it. */
  readonly onRestoreOpenPage?: () => void;
  readonly onDeletePage?: (pageId: string) => void;
  readonly onOpenPagePicker?: (blockId: string) => void;
  readonly onPickPage?: (blockId: string, pageId: string) => void;
  readonly onOpenBoardPicker?: (blockId: string) => void;
  readonly onPickBoard?: (blockId: string, boardId: string) => void;
  readonly onBlockDeleteEmpty?: (blockId: string) => void;
  /** A block was deleted from the block menu; `undo` puts a copy back in place. */
  readonly onBlockDeleted?: (undo: () => void) => void;
  readonly onSlashSelect?: (blockId: string, type: BlockType) => void;
  readonly onTocSelect?: (id: string) => void;
  readonly onMentionSelect?: (blockId: string, taskId: string) => void;
  readonly onFocusBlock?: (blockId: string | null) => void;
  readonly onOpenFileMenu?: () => void;
  readonly onNewDoc?: () => void;
  /** Adds an empty page inside the open page; absent when the viewer cannot edit it. */
  readonly onNewSubpage?: () => void;
  /** A subpage is being created; the header action waits. */
  readonly subpagePending?: boolean;
  readonly onToggleDownload?: () => void;
  readonly onDownload?: (format: "pdf" | "markdown" | "html") => void;
  /** The Download menu offers the ZIP of the page with its subpages. */
  readonly onExportZip?: (scope: "subtree" | "workspace") => void;
  /** Only a Workspace Admin is offered the whole-workspace ZIP; absent or false hides it. */
  readonly canExportWorkspace?: boolean;
  readonly onExportRetry?: () => void;
  /** Closes the export dialog and stops the export between two pages. */
  readonly onExportCancel?: () => void;
  /**
   * Sets the page icon (`null` clears it back to the default); answers how the write ended.
   * Absent when the viewer cannot edit the page or it is in the trash: the icon is shown, not picked.
   */
  readonly onIconChange?: (icon: string | null) => Promise<DocIconOutcome>;
  readonly onCloseOverlay?: () => void;
  readonly onOpenShare?: () => void;
  /** Whether the viewer follows the page (UC-COL-B17); absent hides the toggle. */
  readonly following?: boolean;
  readonly onToggleFollow?: () => void;
  /** Whether the viewer pinned the page in the workspace navigation; absent hides the star. */
  readonly pinned?: boolean;
  /** A pin change is being saved; the star waits. */
  readonly pinPending?: boolean;
  readonly onTogglePin?: () => void;
  readonly onPanelTab?: (tab: DocPanelTab) => void;
  /** Opens or closes the side panel (the host remembers the choice). */
  readonly onPanelOpenChange?: (open: boolean) => void;
  readonly onSaveRetry?: () => void;
  readonly onFormat?: (
    format:
      "bold" | "italic" | "underline" | "strike" | "left" | "center" | "right",
  ) => void;
  readonly onParagraphStyle?: (type: BlockType) => void;
  readonly onPrint?: () => void;
  readonly onOpenVersions?: () => void;
  readonly onCloseVersions?: () => void;
  /** Leaves the version being viewed and shows the current page again. */
  readonly onCloseVersionView?: () => void;
  readonly onSelectVersion?: (id: string) => void;
  /** "Save version": opens the name dialog. */
  readonly onSaveVersionOpen?: () => void;
  readonly onSaveVersion?: (name: string) => void;
  /** Asks to restore the compared version (the dialog confirms). */
  readonly onRestoreVersionOpen?: () => void;
  readonly onRestoreVersion?: () => void;
  readonly onSaveTemplateOpen?: () => void;
  readonly onSaveTemplate?: (name: string, description: string) => void;
  /** Opens the templates dialog: rename, archive or delete a template. */
  readonly onTemplatesOpen?: () => void;
  readonly onTemplatesRetry?: () => void;
  readonly onTemplateRename?: (
    id: string,
    name: string,
    description: string,
  ) => void;
  readonly onTemplateArchive?: (id: string) => void;
  readonly onTemplateDelete?: (id: string) => void;
  readonly onImportOpen?: () => void;
  readonly onImportFile?: (file: File) => void;
  readonly onCommentCreate?: (
    body: string,
    parentId?: string,
    /** The people the text mentions (only names still in it). */
    mentionIds?: readonly string[],
    /** The Teams the text names (UC-COL-B04, only names still in it). */
    mentionTeamIds?: readonly string[],
  ) => void;
  /** The text after "@" in a comment field (`null` when no list is open): the host reads the people for it. */
  readonly onCommentMentionQuery?: (query: string | null) => void;
  /** Starts a comment on the selected text (the panel then asks for the words). */
  readonly onCommentStart?: () => void;
  /** Drops the selection a comment was being written on. */
  readonly onCommentCancel?: () => void;
  /** A comment was chosen in the panel: show its text on the page. */
  readonly onCommentSelect?: (id: string) => void;
  /** Highlighted text was clicked: show its thread in the panel. */
  readonly onOpenComment?: (id: string) => void;
  readonly onCommentDelete?: (id: string) => void;
  /** Marks a comment thread resolved. */
  readonly onCommentResolve?: (id: string) => void;
  /** Makes a resolved comment thread active again. */
  readonly onCommentReopen?: (id: string) => void;
  /** Adds (`on`) or withdraws the viewer's emoji on a comment (UC-COL-A11). */
  readonly onCommentReact?: (id: string, emoji: string, on: boolean) => void;
  readonly onMentionInsert?: () => void;
  /** A page-level shortcut or menu item that opens something outside the text. */
  readonly onEditorCommand?: (
    command: "link" | "comment" | "wordCount" | "shortcuts" | "focusMode",
  ) => void;
  /** Makes a copy of the page (its text blocks; images and files stay behind). */
  readonly onDuplicatePage?: () => void;
  /** Moves the caret to the page title so it can be renamed. */
  readonly onRenamePage?: () => void;
  /** Cut, copy or paste for the Edit menu (the container owns the clipboard). */
  readonly onClipboardAction?: (
    action: "cut" | "copy" | "paste" | "pastePlain",
  ) => void;
  /** Shows a short message to the member (a toast). */
  readonly onNotice?: (message: string) => void;
  readonly onToggleFullWidth?: () => void;
  readonly onToggleFocusMode?: () => void;
  readonly onToggleToolbar?: () => void;
  readonly onShowShortcuts?: () => void;
  readonly onShowWordCount?: () => void;
  readonly onShowPageInfo?: () => void;
  readonly onPageSetupOpen?: () => void;
  readonly onOpenComments?: () => void;
  readonly onAddBlock?: (type: BlockType) => void;
  /** Gives a workspace member access to the page at the chosen level. */
  readonly onShareInvite?: (
    userId: string,
    level: DocShareInviteLevel,
  ) => Promise<void>;
  /** Makes a read-only public link that ends after this many days. */
  readonly onPublicLinkCreate?: (days: number) => void;
  readonly onPublicLinkRevoke?: (linkId: string) => void;
  /** Replaces the token of an open link: the old address stops working at once and the new one is shown once. */
  readonly onPublicLinkRotate?: (linkId: string) => void;
  /** Forgets the address shown after a link was made. */
  readonly onPublicLinkDismiss?: () => void;
  readonly onPublicLinkRetry?: () => void;
  /** Writes the shown address to the clipboard (the container owns the clipboard); a rejection shows no "copied". */
  readonly onPublicLinkCopy?: (url: string) => Promise<void> | void;
}
