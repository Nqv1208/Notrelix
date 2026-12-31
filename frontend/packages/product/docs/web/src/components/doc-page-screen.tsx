import { useDocLive } from "./use-doc-live";
import { useCollabSession } from "../collab/use-collab-session";
import { useDocPresence } from "./use-doc-presence";
import { useOnline } from "./use-online";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  AttachmentUploads,
  createAttachmentApi,
  createUseAttachmentContent,
  createUseCreatePageLink,
  createUseDeletePageAttachment,
  classifyPageFilesFailure,
  createUsePageAttachments,
  createUsePageActivity,
  useRememberPageAttachment,
  type DocsFileClient,
  createUseCreateComment,
  createUseDeleteComment,
  createUseRestoreComment,
  createUseReopenComment,
  createUseResolveComment,
  createUseReactToComment,
  createUsePageFollowing,
  createUseCreatePage,
  createUseDocEditor,
  createUseDocSaver,
  createCollabApi,
  useRefreshPageBlocks,
  createUseVersionSnapshot,
  createUsePageNewestVersion,
  createUsePageVersions,
  createUseCreateVersion,
  createUseRestoreVersion,
  createUseCreatePageTemplate,
  createUseManagePageTemplates,
  createUsePageTemplates,
  createUseDuplicatePage,
  createUseImportPage,
  createUsePage,
  createUsePageBlocks,
  createUseArchivePage,
  createUseMovePage,
  convertTodoFailedStep,
  createUseConvertTodo,
  createUseDeletePage,
  createUsePageBacklinks,
  createUsePageLinkedItems,
  createUsePageList,
  createUseRestorePage,
  createUseTrashedPages,
  createUsePageBreadcrumb,
  createUsePageComments,
  createUsePageCommentReadState,
  type Block,
  type BlockType,
  type DocsApiClient,
  type PageApiEndpoints,
} from "@notrelix/docs-state";
import {
  draftEquals,
  draftOfBlock,
  plainTextOf,
  type BlockDraft,
  type CommentAnchor,
  type PageAttachment,
  compareVersions,
} from "@notrelix/docs-core";
import { fillDocCopy, type DocPageCopy } from "./doc-page.copy";
import { useLocale } from "@notrelix/i18n";
import { useDocPageCopy } from "./use-doc-page-copy";
import { filesStatusOf, linkHost, toFileEntries } from "./doc-files-mapping";
import {
  activityStatusOf,
  editedLineOf,
  toActivityEntries,
} from "./doc-activity-mapping";
import type { UseDocPageHost } from "./doc-page-host";
import {
  blockText,
  clock,
  dayMonth,
  editedAtLabel,
  referencesOf,
  toBlockViews,
  toCommentViews,
  toMarkdown,
  toHtml,
  toTocEntries,
  toVersionViews,
  toolbarCurrent,
} from "./doc-page-mapping";
import type {
  DocChip,
  DocHeaderView,
  DocImportView,
  DocOverlay,
  DocPageCallbacks,
  DocActivityPanel,
  DocFilesPanel,
  DocPanelTab,
  DocRelatedDoc,
  DocTaskRef,
  DocTaskResolution,
  DocMentionPeople,
  DocMarkTargets,
  DocTemplatesView,
} from "./doc-page-models";
import { isRestrictedTask, type DocSaveState } from "./doc-page-models";
import { readImportFile } from "../import/read-import-file";
import { DocPageScreenSurface } from "./doc-page-screen-surface";
import { customPageIcon } from "./doc-page-icon-surface";
import { createUseDocExportZip } from "./use-doc-export-zip";
import { useDocPanelOpen } from "./use-doc-panel-open";
import { useDocViewPrefs } from "./use-doc-view-prefs";
import { runClipboardAction } from "../editor/clipboard-actions";
import { docStats } from "../editor/doc-stats";
import { OPEN_LINK_EVENT, editorDom } from "../editor/editor-toolbar";
import type { DocMediaHost } from "../editor/media-host";
import { PENDING_ID, anchorFromSelection } from "../editor/comment-anchors";
import { revealHeading, useDocSummary } from "../editor/outline";
import {
  revealComment,
  useDetachedComments,
  useShowCommentAnchors,
} from "../editor/use-comment-anchors";
import { useDocRichEditor } from "../editor/use-doc-rich-editor";
import { draftRecoveryText, taskToken } from "./doc-page-text";
import {
  NO_COMPARE,
  compareStateFor,
  type VersionCompareChoice,
} from "./doc-version-compare-state";

interface CreateDocPageScreenDeps {
  api: DocsApiClient & DocsFileClient;
  endpoints: PageApiEndpoints;
  /** Host-composed facts (department, people, tasks, viewer). */
  useHost: UseDocPageHost;
}

const NONE: DocOverlay = { kind: "none" };

/** Types whose Enter makes another block of the same kind. */
const REPEATING: ReadonlySet<BlockType> = new Set([
  "numbered_list",
  "bulleted_list",
  "todo",
]);

/** The page is not there for this viewer (404) or not theirs to read (403), as opposed to a failed read. */
function isGone(error: unknown): boolean {
  const { status } = (error ?? {}) as { status?: unknown };
  return status === 404 || status === 403;
}

/** Why a template write was refused, as its row words it. */
function templateWriteFailure(
  error: unknown,
): "conflict" | "forbidden" | "notFound" | "failed" {
  const { status } = (error ?? {}) as { status?: unknown };
  if (status === 412) return "conflict";
  if (status === 403) return "forbidden";
  return status === 404 ? "notFound" : "failed";
}

/** Why a move was refused, as the dialog words it. */
function moveFailure(
  error: unknown,
): "conflict" | "subtree" | "rule" | "failed" {
  const { status, code } = (error ?? {}) as {
    status?: unknown;
    code?: unknown;
  };
  if (status === 412) return "conflict";
  if (code === "documents.page.subtree-not-permitted") return "subtree";
  return status === 400 ? "rule" : "failed";
}

/** How many blocks a refused restore found changed, added or gone since the person read the page. */
function conflictCountOf(error: unknown, seen: readonly Block[]): number {
  const details = (error as { details?: { extensions?: unknown } } | null)
    ?.details;
  const current = (
    details?.extensions as { currentBlocks?: unknown } | undefined
  )?.currentBlocks;
  if (!Array.isArray(current)) return 0;
  const was = new Map(seen.map((block) => [block.id, block.version]));
  const now = new Map(
    (current as Array<{ id: string; version: number }>).map((block) => [
      block.id,
      block.version,
    ]),
  );
  let changed = 0;
  for (const [id, version] of now) if (was.get(id) !== version) changed += 1;
  for (const id of was.keys()) if (!now.has(id)) changed += 1;
  return changed;
}

/** The producer refused a trash, restore or delete because some page under the page is not the caller's to change. */
function isSubtreeRefusal(error: unknown): boolean {
  return (
    (error as { code?: unknown } | null)?.code ===
    "documents.page.subtree-not-permitted"
  );
}

/** The sentence that says why a subpage was not added, by the kind of refusal. */
function subpageFailureText(
  error: unknown,
  header: DocPageCopy["header"],
): string {
  const { status, details } = (error ?? {}) as {
    status?: number;
    details?: { ruleCode?: unknown };
  };
  return details?.ruleCode === "Documents_PageTree_MaxDepthExceeded"
    ? header.subpageTooDeep
    : status === 403
      ? header.subpageDenied
      : status === 404
        ? header.subpageGone
        : header.subpageFailed;
}

/** The ids of the pages the list holds below `rootId`, at any depth. */
function pageIdsBelow(
  pages: readonly { id: string; parentId: string | null }[],
  rootId: string,
): ReadonlySet<string> {
  const below = new Set<string>();
  let frontier = [rootId];
  while (frontier.length > 0) {
    const parents = new Set(frontier);
    frontier = pages
      .filter(
        (entry) =>
          entry.parentId !== null &&
          parents.has(entry.parentId) &&
          !below.has(entry.id),
      )
      .map((entry) => entry.id);
    for (const id of frontier) below.add(id);
  }
  return below;
}

function saveBlob(name: string, blob: Blob): void {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = name;
  anchor.click();
  URL.revokeObjectURL(url);
}

function saveFile(name: string, mime: string, content: string): void {
  const url = URL.createObjectURL(new Blob([content], { type: mime }));
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = name;
  anchor.click();
  URL.revokeObjectURL(url);
}

/** Puts the caret at the end of a block's editable text. */
function focusBlock(blockId: string): boolean {
  const element = document.querySelector<HTMLElement>(
    `[data-block-id="${CSS.escape(blockId)}"]`,
  );
  if (!element) return false;
  element.focus();
  const selection = window.getSelection();
  if (selection) {
    const range = document.createRange();
    range.selectNodeContents(element);
    range.collapse(false);
    selection.removeAllRanges();
    selection.addRange(range);
  }
  return true;
}

export function createDocPageScreen({
  api,
  endpoints,
  useHost,
}: CreateDocPageScreenDeps) {
  const attachmentApi = createAttachmentApi(api, endpoints);
  const collabApi = createCollabApi(api, endpoints);
  const usePageAttachments = createUsePageAttachments(api, endpoints);
  const usePageActivity = createUsePageActivity(api, endpoints);
  const useDeletePageAttachment = createUseDeletePageAttachment(api, endpoints);
  const useCreatePageLink = createUseCreatePageLink(api, endpoints);
  const useAttachmentContent = createUseAttachmentContent(api, endpoints);
  const usePage = createUsePage(api, endpoints);
  const usePageBlocks = createUsePageBlocks(api, endpoints);
  const usePageBreadcrumb = createUsePageBreadcrumb(api, endpoints);
  const usePageComments = createUsePageComments(api, endpoints);
  const usePageCommentReadState = createUsePageCommentReadState(api, endpoints);
  const useDocEditor = createUseDocEditor(api, endpoints);
  const useDocExportZip = createUseDocExportZip(api, endpoints);
  const useDocSaver = createUseDocSaver(api, endpoints);
  const useCreateComment = createUseCreateComment(api, endpoints);
  const useDeleteComment = createUseDeleteComment(api, endpoints);
  const useRestoreComment = createUseRestoreComment(api, endpoints);
  const useResolveComment = createUseResolveComment(api, endpoints);
  const useReopenComment = createUseReopenComment(api, endpoints);
  const useReactToComment = createUseReactToComment(api, endpoints);
  const usePageFollowing = createUsePageFollowing(api, endpoints);
  const useCreatePage = createUseCreatePage(api, endpoints);
  const usePageBacklinks = createUsePageBacklinks(api, endpoints);
  const usePageLinkedItems = createUsePageLinkedItems(api, endpoints);
  const useConvertTodo = createUseConvertTodo(api, endpoints);
  const useVersionSnapshot = createUseVersionSnapshot(api, endpoints);
  const usePageVersions = createUsePageVersions(api, endpoints);
  const usePageNewestVersion = createUsePageNewestVersion(api, endpoints);
  const useCreateVersion = createUseCreateVersion(api, endpoints);
  const useRestoreVersion = createUseRestoreVersion(api, endpoints);
  const useCreatePageTemplate = createUseCreatePageTemplate(api, endpoints);
  const usePageTemplates = createUsePageTemplates(api, endpoints);
  const useManagePageTemplates = createUseManagePageTemplates(api, endpoints);
  const useImportPage = createUseImportPage(api, endpoints);
  const useDuplicatePage = createUseDuplicatePage(api, endpoints);
  const usePageList = createUsePageList(api, endpoints);
  const useArchivePage = createUseArchivePage(api, endpoints);
  const useMovePage = createUseMovePage(api, endpoints);
  const useRestorePage = createUseRestorePage(api, endpoints);
  const useDeletePage = createUseDeletePage(api, endpoints);
  const useTrashedPages = createUseTrashedPages(api, endpoints);

  return function DocPageScreen({
    workspaceId,
    pageId,
  }: {
    workspaceId: string;
    pageId: string;
  }) {
    const copy = useDocPageCopy();
    const pageQuery = usePage(workspaceId, pageId);
    const blocksQuery = usePageBlocks(workspaceId, pageId) as {
      data: Block[] | undefined;
      isLoading: boolean;
      isError: boolean;
      error?: unknown;
      refetch: () => unknown;
      retryRest?: () => void;
    };
    const breadcrumbQuery = usePageBreadcrumb(workspaceId, pageId);
    const newestVersionQuery = usePageNewestVersion(workspaceId, pageId);
    const commentsQuery = usePageComments(workspaceId, pageId);
    const editor = useDocEditor(workspaceId, pageId);
    const createComment = useCreateComment(workspaceId, pageId);
    const deleteComment = useDeleteComment(workspaceId, pageId);
    const restoreComment = useRestoreComment(workspaceId, pageId);
    const resolveComment = useResolveComment(workspaceId, pageId);
    const reopenComment = useReopenComment(workspaceId, pageId);
    const reactToComment = useReactToComment(workspaceId, pageId);
    const pageFollowing = usePageFollowing(workspaceId, pageId);
    const createPage = useCreatePage(workspaceId);
    const backlinksQuery = usePageBacklinks(workspaceId, pageId);
    const linkedItemsQuery = usePageLinkedItems(workspaceId, pageId);
    const convertTodo = useConvertTodo(workspaceId, pageId);
    const pageListQuery = usePageList(workspaceId);
    const archivePage = useArchivePage(workspaceId);
    const movePageMutation = useMovePage(workspaceId);
    const restorePage = useRestorePage(workspaceId);
    const deletePage = useDeletePage(workspaceId);
    const createVersion = useCreateVersion(workspaceId, pageId);
    const restoreVersion = useRestoreVersion(workspaceId, pageId);
    const createTemplate = useCreatePageTemplate(workspaceId);
    const manageTemplates = useManagePageTemplates(workspaceId);
    const [templateFailure, setTemplateFailure] =
      useState<DocTemplatesView["failure"]>(null);
    const [templateBusy, setTemplateBusy] = useState<string | null>(null);
    const importPage = useImportPage(workspaceId);
    const duplicatePage = useDuplicatePage(workspaceId);
    const [importing, setImporting] = useState<DocImportView>(IDLE_IMPORT);

    const page = pageQuery.data ?? null;
    const blocks = useMemo(() => blocksQuery.data ?? [], [blocksQuery.data]);

    const [overlay, setOverlay] = useState<DocOverlay>(NONE);
    const templatesQuery = usePageTemplates(
      workspaceId,
      overlay.kind === "templates",
    );
    /** One template write: it quotes the version the list holds, and a refusal says why on that row. */
    const runTemplateWrite = (
      id: string,
      write: (version: number) => Promise<unknown>,
    ) => {
      const template = templatesQuery.data?.find((item) => item.id === id);
      if (!template) return;
      setTemplateFailure(null);
      setTemplateBusy(id);
      void write(template.version)
        .catch((error: unknown) =>
          setTemplateFailure({ id, kind: templateWriteFailure(error) }),
        )
        .finally(() => setTemplateBusy(null));
    };
    const [panelTab, setPanelTab] = useState<DocPanelTab>("links");
    const [focusedId, setFocusedId] = useState<string | null>(null);
    const [versions, setVersions] = useState<{
      selectedId: string | null;
      namedOnly: boolean;
      /** the entries picked to compare, and whether the comparison shows. */
      compare: VersionCompareChoice;
    } | null>(null);
    const [activeTocId, setActiveTocId] = useState<string | null>(null);
    // A heading picked in the contents stays the current one while the page
    // scrolls to it (the scroll passes other headings, and can be cut short by
    // a layout shift); the viewer's own wheel, touch, key or click releases it.
    const tocPinned = useRef(false);
    // The selection a comment is being written on, and the thread being looked at.
    const [pendingAnchor, setPendingAnchor] = useState<CommentAnchor | null>(
      null,
    );
    const [activeCommentId, setActiveCommentId] = useState<string | null>(null);

    // The text after "@" in a comment field of the side panel, else null.
    const [commentMentionQuery, setCommentMentionQuery] = useState<
      string | null
    >(null);

    const pendingFocus = useRef<string | null>(null);

    const { taskIds: mentionedTaskIds, boardIds } = useMemo(
      () => referencesOf(blocks),
      [blocks],
    );
    // Tasks named in the text, then the items Work Management linked to the page.
    const linkedItems = linkedItemsQuery.data?.items;
    const taskIds = useMemo(
      () => [
        ...new Set([
          ...mentionedTaskIds,
          ...(linkedItems ?? []).map((item) => item.itemId),
        ]),
      ],
      [mentionedTaskIds, linkedItems],
    );
    const host = useHost({
      workspaceId,
      pageId,
      page,
      taskIds,
      boardIds,
      mentionQuery:
        overlay.kind === "mention" ? overlay.query : commentMentionQuery,
      convertBoardId: overlay.kind === "convertTask" ? overlay.boardId : null,
    });
    const refreshBlocks = useRefreshPageBlocks(workspaceId, pageId);
    // A reread refused with 404 or 403 after the page was shown: the person lost
    // the page while it was open. Live updates stop.
    const pageGone =
      (pageQuery.isError && isGone(pageQuery.error)) ||
      (blocksQuery.isError && isGone(blocksQuery.error));
    useDocLive({
      realtime: pageGone ? undefined : host.realtime,
      workspaceId,
      pageId,
      refresh: refreshBlocks,
    });
    const livePresence = useDocPresence({
      realtime: pageGone ? undefined : host.realtime,
      workspaceId,
      pageId,
    });
    const [panelOpen, setPanelOpen] = useDocPanelOpen(host.viewerId ?? null);
    const viewPrefs = useDocViewPrefs(host.viewerId ?? null);
    const trashQuery = useTrashedPages(workspaceId, overlay.kind === "trash");
    const now = host.now;

    // A block created or retyped takes the caret once it is on screen.
    useEffect(() => {
      const target = pendingFocus.current;
      if (target && focusBlock(target)) pendingFocus.current = null;
    }, [blocks]);

    // Escape and outside clicks close the File menu.
    useEffect(() => {
      if (overlay.kind !== "fileMenu") return;
      const onKey = (event: KeyboardEvent) => {
        if (event.key === "Escape") setOverlay(NONE);
      };
      const onPointer = (event: MouseEvent) => {
        const target = event.target as Element | null;
        if (!target?.closest('[role="menu"],[aria-haspopup="menu"]')) {
          setOverlay(NONE);
        }
      };
      window.addEventListener("keydown", onKey);
      window.addEventListener("mousedown", onPointer);
      return () => {
        window.removeEventListener("keydown", onKey);
        window.removeEventListener("mousedown", onPointer);
      };
    }, [overlay.kind]);

    const resolveTask = useCallback(
      (taskId: string): DocTaskResolution => {
        const known = host.tasks.get(taskId);
        if (known) return known;
        if (host.tasksReady) return { id: taskId, restricted: true };
        return {
          id: taskId,
          key: "…",
          title: "…",
          status: "todo",
          assignee: null,
          due: null,
        };
      },
      [host.tasks, host.tasksReady],
    );
    const exportZip = useDocExportZip({
      workspaceId,
      pageId,
      fileName: (scope) =>
        scope === "workspace" ? "workspace" : (page?.title ?? "page"),
      toMarkdown: (title, pageBlocks) =>
        toMarkdown(title, pageBlocks, resolveTask),
      save: saveBlob,
    });

    const comments = useMemo(
      () =>
        toCommentViews(
          commentsQuery.data ?? [],
          copy,
          now,
          host.personFor,
          host.viewerId,
          host.canEdit,
        ),
      [
        commentsQuery.data,
        copy,
        host.personFor,
        host.viewerId,
        host.canEdit,
        now,
      ],
    );

    const versionsQuery = usePageVersions(
      workspaceId,
      pageId,
      versions !== null,
    );
    const versionList = useMemo(
      () => toVersionViews(versionsQuery.data ?? [], copy, now, host.personFor),
      [copy, versionsQuery.data, host.personFor, now],
    );
    // The version the page shows: none while it shows its current content.
    const selectedVersionId = versions?.selectedId ?? null;
    // The blocks the viewer saw when a restore was asked (a conflict counts what changed).
    const restoreSeen = useRef<readonly Block[]>([]);
    const snapshotQuery = useVersionSnapshot(
      workspaceId,
      pageId,
      selectedVersionId,
    );
    // the two picked entries, the older first, read once the comparison shows.
    const comparePicked = useMemo(() => {
      const numberOf = (id: string) =>
        versionList.find((entry) => entry.id === id)?.number ?? 0;
      return [...(versions?.compare.picked ?? [])].sort(
        (x, y) => numberOf(x) - numberOf(y),
      );
    }, [versionList, versions?.compare.picked]);
    const compareShowing =
      versions?.compare.showing === true && comparePicked.length === 2;
    const olderSnapshot = useVersionSnapshot(
      workspaceId,
      pageId,
      compareShowing ? (comparePicked[0] ?? null) : null,
    );
    const newerSnapshot = useVersionSnapshot(
      workspaceId,
      pageId,
      compareShowing ? (comparePicked[1] ?? null) : null,
    );
    const comparison = useMemo(
      () =>
        olderSnapshot.data && newerSnapshot.data
          ? compareVersions(olderSnapshot.data, newerSnapshot.data)
          : null,
      [olderSnapshot.data, newerSnapshot.data],
    );

    // The pages the viewer can read (a page reference to any other reads as unavailable).
    const readablePages = useMemo(
      () =>
        new Map(
          (pageListQuery.data ?? []).map((entry) => [
            entry.id,
            { title: entry.title, icon: entry.icon },
          ]),
        ),
      [pageListQuery.data],
    );
    const markTargets = useMemo<DocMarkTargets>(
      () => ({
        person: host.personFor,
        page: (id) => readablePages.get(id) ?? null,
        openPage: host.openPage,
      }),
      [host.personFor, host.openPage, readablePages],
    );

    const pickerPages = useMemo(
      () =>
        (pageListQuery.data ?? [])
          .filter((entry) => entry.id !== pageId)
          .map((entry) => ({
            id: entry.id,
            title: entry.title,
            icon: entry.icon,
            detail: entry.spaceId
              ? (host.spaceNameFor?.(entry.spaceId) ?? null)
              : null,
          })),
      [host, pageId, pageListQuery.data],
    );

    const pickerBoards = host.boardChoices;

    const blockViews = useMemo(() => {
      const views = toBlockViews(
        selectedVersionId && snapshotQuery.data
          ? snapshotQuery.data.blocks
          : blocks,
        {
          boards: host.boards,
          resolveTask,
          pages: readablePages,
          pageHref: host.pageHref,
          board: host.board,
          quotes:
            panelTab === "comments" && !versions
              ? comments.flatMap((comment) =>
                  comment.quote ? [comment.quote] : [],
                )
              : [],
        },
      );
      return views;
    }, [
      selectedVersionId,
      blocks,
      comments,
      host.board,
      host.boards,
      host.pageHref,
      panelTab,
      readablePages,
      resolveTask,
      snapshotQuery.data,
      versions,
    ]);

    // The tasks the page mentions: the ones that have the page attached are
    // listed under "Được nhắc tới ở"; open work reads before finished work and
    // a task the viewer cannot read comes last.
    const backlinkTaskIds = useMemo(() => new Set<string>(), []);
    const mentionedTasks = useMemo(() => {
      const rank = (task: DocTaskResolution): number =>
        isRestrictedTask(task)
          ? 4
          : ({ doing: 0, review: 1, todo: 2, done: 3 } as const)[task.status];
      // A linked item the reader may not see, or one deleted, is a locked row without a name.
      const hidden = Array.from(
        { length: linkedItemsQuery.data?.hiddenCount ?? 0 },
        (_, index): DocTaskResolution => ({
          id: `linked-hidden-${index}`,
          restricted: true,
        }),
      );
      return [
        ...taskIds.filter((id) => !backlinkTaskIds.has(id)).map(resolveTask),
        ...hidden,
      ]
        .map((task, index) => ({ task, index }))
        .sort((a, b) => rank(a.task) - rank(b.task) || a.index - b.index)
        .map((entry) => entry.task);
    }, [backlinkTaskIds, linkedItemsQuery.data, resolveTask, taskIds]);
    const relatedDocs = useMemo<readonly DocRelatedDoc[]>(
      () => [
        ...(backlinksQuery.data?.docs ?? []).map((doc) => {
          const space = doc.spaceId
            ? (host.spaceNameFor?.(doc.spaceId) ?? null)
            : null;
          return {
            id: doc.id,
            kind: "doc" as const,
            title: doc.title,
            detail: space
              ? fillDocCopy(copy.panel.relatedDocDetail, { space })
              : copy.panel.relatedDocDetailNoSpace,
            href: host.pageHref?.(doc.id),
          };
        }),
      ],
      [backlinksQuery.data, copy, host],
    );

    // The page's editor: built once per page from the loaded blocks, saved
    // by a debounced diff. The callbacks it needs are filled in below.
    const callbacksRef = useRef<DocPageCallbacks | undefined>(undefined);
    const richRef = useRef<{
      completeUpload: (
        upload: Parameters<(typeof richEditor)["completeUpload"]>[0],
        attachment: PageAttachment,
      ) => void;
      applyDrafts: (drafts: readonly BlockDraft[]) => void;
      currentDrafts: () => BlockDraft[];
    } | null>(null);
    // What a stored change replaced stays here until the member copies,
    // re-applies or drops it.
    const [recoveries, setRecoveries] = useState<
      readonly { id: string; draft: BlockDraft | null }[]
    >([]);
    const [copiedRecoveryId, setCopiedRecoveryId] = useState<string | null>(
      null,
    );
    const toastedRef = useRef(false);
    // The right to edit was lost while the page was open: saving stopped and
    // what was never stored waits here to copy.
    const [accessLost, setAccessLost] = useState<{
      readonly text: string;
      readonly copied: boolean;
    } | null>(null);
    const online = useOnline();
    const unsavedRef = useRef(false);
    const refetchPage = pageQuery.refetch;
    const keepUnsaved = (unsaved: readonly BlockDraft[], message: string) => {
      setRecoveries((current) => [
        ...current,
        ...unsaved.map((draft, index) => ({
          id: `${draft.id}:${current.length + index}:${Date.now()}`,
          draft,
        })),
      ]);
      host.notify?.(message);
    };
    const collab = useCollabSession({
      api: collabApi,
      pageId,
      ready: pageQuery.data !== undefined && !pageGone,
      canEdit: host.canEdit,
      isLive: pageQuery.data?.editMode === "live",
      onEnded: (unsent) => {
        if (unsent.length > 0) keepUnsaved(unsent, copy.live.ended);
        void refetchPage();
        refreshBlocks();
      },
    });
    const liveEditing =
      collab.status !== "classic" && collab.status !== "checking";
    const saver = useDocSaver(workspaceId, pageId, blocksQuery.data, {
      live: liveEditing,
      onLiveTakeover: (unsaved) => {
        keepUnsaved(unsaved, copy.live.takeover);
        void refetchPage();
      },
      onAccessLost: (unsaved) =>
        setAccessLost({
          text: unsaved.map(draftRecoveryText).filter(Boolean).join("\n\n"),
          copied: false,
        }),
      onConflict: ({ blockId, local, server }) => {
        const changed = !local || !draftEquals(local, server);
        if (!changed) return;
        setRecoveries((current) => [
          ...current,
          { id: `${blockId}:${current.length}:${Date.now()}`, draft: local },
        ]);
        if (!toastedRef.current) {
          toastedRef.current = true;
          host.notify?.(copy.recovery.toast);
        }
      },
      onRebased: (drafts) => richRef.current?.applyDrafts(drafts),
    });
    // Unsent typing stays in the open tab: the browser warns before it closes, and
    // the connection coming back sends it with its expected versions (conflicts follow the rebase).
    useEffect(() => {
      const warn = (event: BeforeUnloadEvent) => {
        if (!unsavedRef.current) return;
        event.preventDefault();
        event.returnValue = "";
      };
      window.addEventListener("beforeunload", warn);
      return () => window.removeEventListener("beforeunload", warn);
    }, []);
    const wasOnlineRef = useRef(online);
    const { retry: retryEditor } = editor;
    const { retry: retrySaver } = saver;
    useEffect(() => {
      if (online && !wasOnlineRef.current) {
        retryEditor();
        void retrySaver();
      }
      wasOnlineRef.current = online;
    }, [online, retryEditor, retrySaver]);
    const initialDrafts = useMemo(
      () =>
        [...blocks].sort((a, b) => a.position - b.position).map(draftOfBlock),
      [blocks],
    );
    const contextKey = useMemo(
      () => ({}),
      [
        host.tasks,
        host.tasksReady,
        host.board,
        host.boards,
        readablePages,
        online,
      ],
    );
    // The page's files: uploads in flight, the stored files and their bytes.
    const rememberAttachment = useRememberPageAttachment(workspaceId, pageId);
    const mediaRef = useRef({ copy, notify: host.notify });
    mediaRef.current = { copy, notify: host.notify };
    // Another editor renamed the page first: the stored title is back; say so once.
    const { titleConflict, clearTitleConflict } = editor;
    useEffect(() => {
      if (!titleConflict) return;
      mediaRef.current.notify?.(mediaRef.current.copy.header.titleConflict);
      clearTitleConflict();
    }, [titleConflict, clearTitleConflict]);
    const uploads = useMemo(
      () =>
        new AttachmentUploads({
          upload: (file, options) =>
            attachmentApi.upload(pageId, file, options),
          onUploaded: (upload, attachment) => {
            rememberAttachment(attachment);
            richRef.current?.completeUpload(upload, attachment);
          },
          onFailed: (_upload, failure) => {
            const { copy: current, notify } = mediaRef.current;
            notify?.(
              fillDocCopy(current.media.upload.failed, {
                reason: current.media.upload.reasons[failure],
              }),
            );
          },
        }),
      [pageId, rememberAttachment],
    );
    useEffect(() => () => uploads.dispose(), [uploads]);
    const deleteAttachment = useDeletePageAttachment(workspaceId, pageId);
    const deleteAttachmentAsync = deleteAttachment.mutateAsync;
    const media = useMemo<DocMediaHost>(
      () => ({
        uploads,
        onRefused: (file, refusal) => {
          const { copy: current, notify } = mediaRef.current;
          notify?.(
            fillDocCopy(current.media.upload.refused[refusal], {
              name: file.name,
            }),
          );
        },
        useFiles: () => {
          const query = usePageAttachments(workspaceId, pageId);
          const files = useMemo(
            () => new Map((query.data ?? []).map((file) => [file.id, file])),
            [query.data],
          );
          return {
            files,
            loading: query.isLoading,
            failed: query.isError && query.data === undefined,
            retry: () => void query.refetch(),
          };
        },
        useContent: (attachmentId) => {
          const query = useAttachmentContent(workspaceId, pageId, attachmentId);
          return {
            status: query.isError ? "error" : query.data ? "ready" : "loading",
            blob: query.data ?? null,
            retry: () => void query.refetch(),
          };
        },
        download: async (attachment) => {
          try {
            saveBlob(
              attachment.fileName,
              await attachmentApi.content(pageId, attachment.id),
            );
          } catch {
            const { copy: current, notify } = mediaRef.current;
            notify?.(current.media.file.downloadFailed);
          }
        },
        remove: async (attachment) => {
          try {
            await deleteAttachmentAsync(attachment.id);
          } catch {
            const { copy: current, notify } = mediaRef.current;
            notify?.(current.media.file.deleteFailed);
          }
        },
      }),
      [pageId, uploads, workspaceId, deleteAttachmentAsync],
    );
    // The page's attachments: the Files tab lists them, an editor adds a link.
    const { locale } = useLocale();
    const filesQuery = usePageAttachments(workspaceId, pageId);
    const createLink = useCreatePageLink(workspaceId, pageId);
    const createLinkAsync = createLink.mutateAsync;
    const { data: attachments, error: filesError } = filesQuery;
    const refetchFiles = filesQuery.refetch;
    const filesPanel = useMemo<DocFilesPanel>(
      () => ({
        status: filesStatusOf({
          isLoading: filesQuery.isLoading,
          isError: filesQuery.isError,
          data: attachments,
          error: filesError,
        }),
        entries: toFileEntries(attachments ?? [], locale),
        canEdit: host.canEdit && !accessLost,
        onRetry: () => void refetchFiles(),
        onDownload: async (id) => {
          const file = attachments?.find((entry) => entry.id === id);
          if (file) await media.download(file);
        },
        onDelete: async (id) => {
          const file = attachments?.find((entry) => entry.id === id);
          if (file) await media.remove(file);
        },
        onAddLink: async ({ url, name }) => {
          try {
            await createLinkAsync({ url, name: name || linkHost(url) });
            return null;
          } catch (error) {
            return classifyPageFilesFailure(error);
          }
        },
      }),
      [
        filesQuery.isLoading,
        filesQuery.isError,
        attachments,
        filesError,
        locale,
        host.canEdit,
        accessLost,
        refetchFiles,
        media,
        createLinkAsync,
      ],
    );
    const activityQuery = usePageActivity(
      workspaceId,
      pageId,
      1,
      panelTab === "activity",
    );
    const refetchActivity = activityQuery.refetch;
    const activityPanel = useMemo<DocActivityPanel>(
      () => ({
        status: activityStatusOf({
          isLoading: activityQuery.isLoading,
          isError: activityQuery.isError,
          hasData: activityQuery.data !== undefined,
        }),
        entries: toActivityEntries(activityQuery.data?.data ?? [], copy),
        onRetry: () => void refetchActivity(),
      }),
      [
        activityQuery.isLoading,
        activityQuery.isError,
        activityQuery.data,
        copy,
        refetchActivity,
      ],
    );
    const richEditor = useDocRichEditor({
      pageId,
      ready:
        !pageQuery.isLoading &&
        !blocksQuery.isLoading &&
        page !== null &&
        collab.status !== "checking" &&
        collab.status !== "connecting",
      initial: initialDrafts,
      live: collab.session,
      onTyping: collab.noteTyping,
      editable:
        host.canEdit &&
        !accessLost &&
        collab.status !== "unavailable" &&
        !(liveEditing && collab.viewOnly),
      placeholder: copy.blockPlaceholder,
      emptyPlaceholder: copy.blocks.emptyDoc,
      label: copy.blockPlaceholder,
      contextKey,
      context: {
        copy,
        readOnly: !host.canEdit || !!accessLost,
        media,
        callbacks: {
          onOpenPagePicker: (blockId) =>
            callbacksRef.current?.onOpenPagePicker?.(blockId),
          onOpenBoardPicker: (blockId) =>
            callbacksRef.current?.onOpenBoardPicker?.(blockId),
          onOpenComment: (id) => callbacksRef.current?.onOpenComment?.(id),
          onTodoConvert:
            host.canEdit && host.canConvertTodo !== false && online
              ? (blockId) => callbacksRef.current?.onTodoConvert?.(blockId)
              : undefined,
          offline: !online,
          onEditorCommand: (command) =>
            callbacksRef.current?.onEditorCommand?.(command),
        },
        resolveTask,
        viewOf: (draft: BlockDraft) =>
          toBlockViews(
            [
              {
                id: draft.id,
                pageId,
                type: draft.type,
                content: draft.content,
                properties: {
                  ...draft.properties,
                  text: plainTextOf(draft.content),
                },
                position: 0,
                parentId: null,
                createdById: "",
                updatedById: "",
                createdAt: "",
                updatedAt: "",
              },
            ],
            {
              boards: host.boards,
              resolveTask,
              pages: readablePages,
              pageHref: host.pageHref,
              board: host.board,
              quotes: [],
            },
          )[0],
      },
      // The shared document saves itself.
      onDrafts: liveEditing ? () => undefined : saver.change,
    });
    richRef.current = richEditor;
    const anchoredComments = useMemo(
      () =>
        (commentsQuery.data ?? []).flatMap((comment) =>
          // A resolved thread stops marking the text.
          comment.anchor && !comment.resolved
            ? [{ id: comment.id, ...comment.anchor }]
            : [],
        ),
      [commentsQuery.data],
    );
    useShowCommentAnchors(
      richEditor.editor,
      anchoredComments,
      pendingAnchor,
      activeCommentId,
    );
    const detachedComments = useDetachedComments(richEditor.editor);
    const commentViews = useMemo(
      () =>
        comments.map((comment) => ({
          ...comment,
          ...(detachedComments.includes(comment.id) ? { detached: true } : {}),
          ...(comment.id === activeCommentId ? { active: true } : {}),
        })),
      [comments, detachedComments, activeCommentId],
    );
    const summary = useDocSummary(richEditor.editor);
    const outlineIds = (summary?.outline ?? [])
      .map((entry) => entry.id)
      .join("|");

    // The contents follow the reading position: the heading nearest the middle
    // of the visible page is the current one.
    useEffect(() => {
      if (panelTab !== "toc") return;
      const ids = outlineIds ? outlineIds.split("|") : [];
      const article = document.querySelector("article");
      let scroller: HTMLElement | null = article?.parentElement ?? null;
      while (scroller && scroller.scrollHeight <= scroller.clientHeight) {
        scroller = scroller.parentElement;
      }
      const target: HTMLElement | Window = scroller ?? window;
      tocPinned.current = false;
      const update = () => {
        if (tocPinned.current) return;
        const box = scroller?.getBoundingClientRect();
        const top = box?.top ?? 0;
        const middle = top + (box?.height ?? window.innerHeight) / 2;
        let best: { id: string; distance: number } | null = null;
        for (const id of ids) {
          const element = document.querySelector(
            `[data-block="${CSS.escape(id)}"]`,
          );
          if (!element) continue;
          const distance = Math.abs(
            element.getBoundingClientRect().top - middle,
          );
          if (!best || distance < best.distance) best = { id, distance };
        }
        if (best) setActiveTocId(best.id);
      };
      const release = () => {
        tocPinned.current = false;
      };
      const viewerInput = ["wheel", "touchstart", "keydown", "pointerdown"];
      update();
      target.addEventListener("scroll", update, { passive: true });
      for (const type of viewerInput) {
        target.addEventListener(type, release, { passive: true });
      }
      return () => {
        target.removeEventListener("scroll", update);
        for (const type of viewerInput)
          target.removeEventListener(type, release);
      };
    }, [outlineIds, panelTab]);

    // Spell check follows the viewer's choice (Tools menu).
    const spellcheck = viewPrefs.prefs.spellcheck;
    useEffect(() => {
      const dom = richEditor.editor ? editorDom(richEditor.editor) : null;
      dom?.setAttribute("spellcheck", String(spellcheck));
    }, [richEditor.editor, spellcheck]);

    // Page-level keys that work outside the text too: new page, version
    // history, the shortcut sheet and leaving focus mode.
    const focusMode = viewPrefs.focusMode;
    const setFocusMode = viewPrefs.setFocusMode;
    // the Comments tab reads the page's comments once it shows them.
    const commentRead = usePageCommentReadState({
      workspaceId,
      pageId,
      comments: commentsQuery.data,
      showing: panelOpen && !focusMode && !versions && panelTab === "comments",
    });
    useEffect(() => {
      const onKey = (event: KeyboardEvent) => {
        // The editor's own key map already handled this one.
        if (event.defaultPrevented) return;
        const mod = event.metaKey || event.ctrlKey;
        const key = event.key.toLowerCase();
        const code = event.code;
        const callbacks = callbacksRef.current;
        if (event.key === "Escape" && focusMode) {
          setFocusMode(false);
        } else if (event.altKey && !mod && !event.shiftKey && code === "KeyN") {
          if (callbacks?.onNewDoc) {
            event.preventDefault();
            callbacks.onNewDoc();
          }
        } else if (mod && event.altKey && event.shiftKey && code === "KeyH") {
          event.preventDefault();
          callbacks?.onOpenVersions?.();
        } else if (mod && key === "/" && !event.altKey) {
          event.preventDefault();
          callbacks?.onEditorCommand?.("shortcuts");
        } else if (mod && event.shiftKey && !event.altKey && key === "c") {
          // Leave the browser's own Copy-as shortcuts alone while text is selected elsewhere.
          if (
            (event.target as HTMLElement | null)?.closest?.("input,textarea")
          ) {
            return;
          }
          event.preventDefault();
          callbacks?.onEditorCommand?.("wordCount");
        } else if (mod && event.shiftKey && !event.altKey && key === "f") {
          event.preventDefault();
          callbacks?.onEditorCommand?.("focusMode");
        }
      };
      window.addEventListener("keydown", onKey);
      return () => window.removeEventListener("keydown", onKey);
    }, [focusMode, setFocusMode]);

    const recoveryViews = recoveries.map((entry) => ({
      id: entry.id,
      text: entry.draft ? draftRecoveryText(entry.draft) : "",
      table: entry.draft?.type === "table",
    }));
    const dropRecovery = (id: string) =>
      setRecoveries((current) => current.filter((entry) => entry.id !== id));

    if (pageQuery.isLoading || blocksQuery.isLoading) {
      return <DocPageScreenSurface status="loading" copy={copy} {...EMPTY} />;
    }
    // Blocks that failed to read are not an empty page: typing there would write beside the stored blocks.
    if (!page && pageQuery.isError && !isGone(pageQuery.error)) {
      return (
        <DocPageScreenSurface
          status="loadFailed"
          copy={copy}
          callbacks={{ onRetryLoad: () => void pageQuery.refetch() }}
          {...EMPTY}
        />
      );
    }
    // Blocks that failed to read (not 404/403) can be read again; the page is not an empty one to type in.
    if (
      page &&
      blocksQuery.isError &&
      !blocksQuery.data &&
      !isGone(blocksQuery.error)
    ) {
      return (
        <DocPageScreenSurface
          status="loadFailed"
          copy={copy}
          callbacks={{ onRetryLoad: () => void blocksQuery.refetch() }}
          {...EMPTY}
        />
      );
    }
    // Lost while open: the stored copy on screen is no longer the person's to
    // read. Unsent text keeps the page up, read-only, until it is copied.
    if (
      !page ||
      (blocksQuery.isError && !blocksQuery.data) ||
      (pageGone && !accessLost && !unsavedRef.current)
    ) {
      return (
        <DocPageScreenSurface
          status="notFound"
          copy={copy}
          callbacks={{ onLeavePage: host.leaveDoc }}
          {...EMPTY}
        />
      );
    }

    const title = page.title;
    const crumbs = [
      ...(host.space ? [host.space.name] : []),
      ...(breadcrumbQuery.data?.map((item) =>
        item.unavailable
          ? copy.crumbUnavailable
          : customPageIcon(item.icon)
            ? `${item.icon} ${item.title}`
            : item.title,
      ) ?? [title]),
    ];
    const latest = versionList[0];
    const edited = editedLineOf(
      newestVersionQuery.data ?? null,
      page.updatedAt,
      copy,
      now,
      (id) => host.personFor(id).name,
    );
    const viewedVersion = selectedVersionId
      ? (versionList.find((entry) => entry.id === selectedVersionId) ?? null)
      : null;
    const header: DocHeaderView = {
      title: snapshotQuery.data?.title ?? title,
      icon: page.icon,
      crumbs,
      editedBy: edited.by,
      editedAt: edited.at ?? latest?.time ?? null,
      presence: [...new Set([...livePresence, ...page.metadata.activeUserIds])]
        .filter((id) => id !== host.viewerId)
        .map(host.personFor),
    };

    const boardChipSource = host.board;
    const chips: DocChip[] = [
      ...(host.space
        ? [
            {
              id: "scope",
              kind: "scope" as const,
              label: fillDocCopy(copy.meta.chipScope, {
                space: host.space.department
                  ? fillDocCopy(copy.meta.department, {
                      name: host.space.name,
                    })
                  : host.space.name,
                visibility:
                  host.space.visibility === "private"
                    ? copy.meta.private
                    : copy.meta.workspaceVisible,
              }),
            },
          ]
        : []),
      ...(page.deadline
        ? [
            {
              id: "date",
              kind: "date" as const,
              label: fillDocCopy(copy.meta.effective, {
                date: `${dayMonth(new Date(page.deadline))}/${new Date(page.deadline).getFullYear()}`,
              }),
            },
          ]
        : []),
      ...(boardChipSource
        ? [
            {
              id: "board",
              kind: "board" as const,
              label: boardChipSource.name,
              href: boardChipSource.href,
            },
          ]
        : []),
      ...(viewedVersion
        ? [
            {
              id: "version",
              kind: "version" as const,
              label: fillDocCopy(copy.versions.viewingChip, {
                n: viewedVersion.number,
              }),
            },
          ]
        : []),
    ];
    const why =
      host.space && host.viewerReason === "workspace-admin"
        ? fillDocCopy(copy.meta.whyAdmin, {
            space: host.space.department
              ? fillDocCopy(copy.meta.departmentInline, {
                  name: host.space.name,
                })
              : host.space.name,
          })
        : null;

    const focused = blocks.find((block) => block.id === focusedId) ?? null;
    const mentionTasks: readonly DocTaskRef[] =
      overlay.kind === "mention" ? host.suggestTasks(overlay.query) : [];
    const mentionPeople: DocMentionPeople | undefined =
      overlay.kind === "mention" ? host.mentionPeople : undefined;

    const patchBlock = (
      block: Block,
      properties: Partial<Block["properties"]>,
    ) =>
      editor.updateBlock(block.id, {
        properties: { ...block.properties, ...properties },
      });
    const blockById = (id: string) => blocks.find((block) => block.id === id);

    // Where the page may go: not into the pages under it, and not where it already is.
    const pagesUnder = pageIdsBelow(pageListQuery.data ?? [], pageId);
    const movePageDestinations = (pickerPages ?? []).filter(
      (entry) => !pagesUnder.has(entry.id) && entry.id !== page.parentId,
    );
    // The page and the pages under it go to the trash together; the toast offers the way back.
    const trashOpenPage = (below: number) =>
      archivePage.mutate(pageId, {
        // The confirmation shows its own failure; with nothing to confirm the toast does.
        onError: (error) => {
          if (below === 0)
            host.notify?.(
              isSubtreeRefusal(error)
                ? copy.trash.subtreeRefused
                : copy.trash.failed,
            );
        },
        onSuccess: () => {
          setOverlay(NONE);
          host.leaveDoc?.();
          host.notify?.(
            fillDocCopy(
              below > 0 ? copy.trash.movedWithPages : copy.trash.moved,
              { title: title || copy.trash.untitled, count: below },
            ),
            {
              label: copy.trash.undo,
              run: () =>
                void restorePage
                  .mutateAsync(pageId)
                  .then(() => host.openPage?.(pageId))
                  .catch(() => host.notify?.(copy.trash.failed)),
            },
          );
        },
      });
    // An action that reads the stored page waits for the save; if it fails the action does not run.
    const afterSaved = (action: () => void) =>
      void saver.flush().then((stored) => {
        if (stored) action();
        else
          host.notify?.(copy.header.saveBlocked, {
            label: copy.header.retry,
            run: () => afterSaved(action),
          });
      });
    const liveCallbacks: DocPageCallbacks = {
      onRetryBlocks: blocksQuery.retryRest,
      onTitleCommit: host.canEdit ? editor.updateTitle : undefined,
      // A page in the trash is read-only: the producer refuses its icon too.
      onIconChange:
        host.canEdit && page.status === "active" && !accessLost
          ? editor.updateIcon
          : undefined,
      onBlockCommit: host.canEdit
        ? (blockId, text) => {
            const block = blockById(blockId);
            if (block) patchBlock(block, { text });
          }
        : undefined,
      onBlockTrigger: host.canEdit
        ? (blockId, trigger) => setOverlay({ ...trigger, blockId })
        : undefined,
      onBlockTriggerClose: () =>
        setOverlay((current) =>
          current.kind === "slash" || current.kind === "mention"
            ? NONE
            : current,
        ),
      onFocusBlock: (blockId) => setFocusedId(blockId),
      onTodoConvert:
        host.canEdit && host.canConvertTodo !== false
          ? (blockId) =>
              // The line is converted by its stored id: save it first.
              afterSaved(() =>
                setOverlay({ kind: "convertTask", blockId, boardId: null }),
              )
          : undefined,
      onConvertBoard: (boardId) =>
        setOverlay((current) =>
          current.kind === "convertTask" ? { ...current, boardId } : current,
        ),
      onConvertConfirm: (blockId, target) => {
        const block = blockById(blockId);
        if (!block) return;
        convertTodo.mutate(
          { block, target },
          { onSuccess: () => setOverlay(NONE) },
        );
      },
      onTrashPage: host.canEdit
        ? () => {
            setOverlay(NONE);
            const below = pageIdsBelow(pageListQuery.data ?? [], pageId).size;
            if (below > 0) setOverlay({ kind: "trashPage", below });
            else trashOpenPage(0);
          }
        : undefined,
      onConfirmTrashPage: host.canEdit
        ? () => trashOpenPage(overlay.kind === "trashPage" ? overlay.below : 0)
        : undefined,
      onOpenTrash: () => setOverlay({ kind: "trash" }),
      onMovePage: host.canEdit
        ? () => {
            movePageMutation.reset();
            setOverlay({ kind: "movePage" });
          }
        : undefined,
      onMovePageTo: host.canEdit
        ? (parentId) =>
            movePageMutation.mutate(
              {
                pageId,
                parentId,
                // The producer rejects 0 (no version read) instead of guessing.
                expectedVersion: page.version ?? 0,
              },
              {
                onSuccess: () => {
                  setOverlay(NONE);
                  host.notify?.(fillDocCopy(copy.movePage.moved, { title }));
                },
              },
            )
        : undefined,
      onLoadMoreTrash: () => void trashQuery.fetchNextPage(),
      onRetryTrash: () => void trashQuery.refetch(),
      onRestorePage: (id) => restorePage.mutate(id),
      onRestoreOpenPage: () => restorePage.mutate(pageId),
      onDeletePage: (id) => deletePage.mutate(id),
      onOpenPagePicker: host.canEdit
        ? (blockId) => setOverlay({ kind: "pagePicker", blockId })
        : undefined,
      onOpenBoardPicker:
        host.canEdit && pickerBoards
          ? (blockId) => setOverlay({ kind: "boardPicker", blockId })
          : undefined,
      onPickBoard: (blockId, target) => {
        const block = blockById(blockId);
        setOverlay(NONE);
        if (richEditor.editor) {
          richEditor.updateBlockAttrs(blockId, { linkedBoardId: target });
        } else if (block) {
          patchBlock(block, { linkedBoardId: target });
        }
      },
      onPickPage: (blockId, target) => {
        const block = blockById(blockId);
        setOverlay(NONE);
        if (richEditor.editor) {
          richEditor.updateBlockAttrs(blockId, { linkedPageId: target });
        } else if (block) {
          patchBlock(block, { linkedPageId: target });
        }
      },
      onTodoToggle: host.canEdit
        ? (blockId, checked) => {
            const block = blockById(blockId);
            if (block) patchBlock(block, { checked });
          }
        : undefined,
      onSlashSelect: (blockId, type) => {
        const block = blockById(blockId);
        if (!block) return;
        setOverlay(NONE);
        if (type === block.type) {
          pendingFocus.current = blockId;
          patchBlock(block, { text: "" });
          return;
        }
        void editor
          .convertBlock(
            block,
            type,
            type === "todo" ? { text: "", checked: false } : { text: "" },
          )
          .then((created) => {
            if (type === "page_reference") {
              setOverlay({ kind: "pagePicker", blockId: created.id });
              return;
            }
            pendingFocus.current = created.id;
          })
          .catch(() => undefined);
      },
      onMentionSelect: (blockId, taskId) => {
        const block = blockById(blockId);
        if (!block || overlay.kind !== "mention") return;
        const at = overlay.before.lastIndexOf("@");
        const head = overlay.before.slice(0, Math.max(at, 0));
        const tail = overlay.text.slice(overlay.before.length);
        const text = `${head}${taskToken(taskId)} ${tail}`;
        setOverlay(NONE);
        pendingFocus.current = blockId;
        patchBlock(block, { text });
      },
      onAddBlock: host.canEdit
        ? (type) => {
            const after = focusedId ?? blocks[blocks.length - 1]?.id ?? null;
            const reference = after ? blockById(after) : undefined;
            const nextType: BlockType =
              reference && REPEATING.has(reference.type)
                ? reference.type
                : type;
            void editor
              .createBlock({
                type: nextType,
                properties:
                  nextType === "todo"
                    ? { text: "", checked: false }
                    : { text: "" },
                afterBlockId: after,
              })
              .then((created) => {
                pendingFocus.current = created.id;
              })
              .catch(() => undefined);
          }
        : undefined,
      onBlockDeleteEmpty: host.canEdit
        ? (blockId) => {
            const sorted = [...blocks].sort((a, b) => a.position - b.position);
            const index = sorted.findIndex((block) => block.id === blockId);
            if (sorted.length <= 1) return;
            pendingFocus.current =
              sorted[index > 0 ? index - 1 : 1]?.id ?? null;
            editor.deleteBlock(blockId);
          }
        : undefined,
      onBlockDeleted: host.canEdit
        ? (undo) =>
            host.notify?.(copy.blockHandle.deleted, {
              label: copy.blockHandle.undo,
              run: undo,
            })
        : undefined,
      onOpenFileMenu: () => setOverlay({ kind: "fileMenu" }),
      onCloseOverlay: () => setOverlay(NONE),
      onToggleDownload: () =>
        setOverlay((current) =>
          current.kind === "fileMenu"
            ? { kind: "fileMenu", downloadOpen: !current.downloadOpen }
            : current,
        ),
      onSaveVersionOpen: host.canEdit
        ? () => {
            createVersion.reset();
            setOverlay({ kind: "saveVersion" });
          }
        : undefined,
      onSaveVersion: (name) => {
        afterSaved(() =>
          createVersion.mutate(name, {
            onSuccess: () => {
              setOverlay(NONE);
              host.notify?.(fillDocCopy(copy.versions.saved, { name }));
            },
          }),
        );
      },
      // A viewer may open the dialog: it says who can restore.
      onRestoreVersionOpen: () => {
        restoreVersion.reset();
        setOverlay({ kind: "restoreVersion" });
      },
      onRestoreVersion: () => {
        if (!selectedVersionId || !host.canEdit) return;
        const stamp = versionList.find(
          (entry) => entry.id === selectedVersionId,
        )?.stamp;
        restoreSeen.current = blocks;
        afterSaved(() =>
          restoreVersion.mutate(selectedVersionId, {
            onSuccess: () => {
              setOverlay(NONE);
              setVersions(null);
              host.notify?.(
                fillDocCopy(copy.versions.restored, { stamp: stamp ?? "" }),
              );
            },
          }),
        );
      },
      onSaveTemplateOpen: host.canEdit
        ? () => {
            createTemplate.reset();
            setOverlay({ kind: "saveTemplate" });
          }
        : undefined,
      onSaveTemplate: (name, description) => {
        afterSaved(() =>
          createTemplate.mutate(
            { pageId, name, description: description || undefined },
            {
              onSuccess: () => {
                setOverlay(NONE);
                host.notify?.(fillDocCopy(copy.template.saved, { name }));
              },
            },
          ),
        );
      },
      onTemplatesOpen: () => {
        setTemplateFailure(null);
        setOverlay({ kind: "templates" });
      },
      onTemplatesRetry: () => void templatesQuery.refetch(),
      onTemplateRename: (id, name, description) =>
        runTemplateWrite(id, (version) =>
          manageTemplates.rename.mutateAsync({
            templateId: id,
            name,
            description: description || undefined,
            expectedVersion: version,
          }),
        ),
      onTemplateArchive: (id) =>
        runTemplateWrite(id, (version) =>
          manageTemplates.archive.mutateAsync({
            templateId: id,
            expectedVersion: version,
          }),
        ),
      onTemplateDelete: (id) =>
        runTemplateWrite(id, (version) =>
          manageTemplates.remove.mutateAsync({
            templateId: id,
            expectedVersion: version,
          }),
        ),
      onImportOpen: host.canEdit
        ? () => {
            setImporting(IDLE_IMPORT);
            setOverlay({ kind: "importPage" });
          }
        : undefined,
      onImportFile: (file) => {
        setImporting({
          busy: true,
          error: null,
          fileName: file.name,
          imagesDropped: 0,
        });
        void readImportFile(file).then((read) => {
          if (!read.ok) {
            setImporting({
              busy: false,
              error: read.error,
              fileName: file.name,
              imagesDropped: 0,
            });
            return;
          }
          importPage.mutate(
            {
              title: read.title,
              blocks: read.page.blocks,
              spaceId: page.spaceId ?? null,
            },
            {
              onSuccess: (createdId) => {
                setOverlay(NONE);
                setImporting(IDLE_IMPORT);
                const dropped = read.page.imagesDropped;
                host.notify?.(
                  [
                    fillDocCopy(copy.importDialog.done, { name: read.title }),
                    dropped > 0
                      ? fillDocCopy(copy.importDialog.imagesDropped, {
                          count: String(dropped),
                        })
                      : "",
                  ]
                    .filter(Boolean)
                    .join(" "),
                );
                host.openPage?.(createdId);
              },
              onError: () =>
                setImporting({
                  busy: false,
                  error: "failed",
                  fileName: file.name,
                  imagesDropped: read.page.imagesDropped,
                }),
            },
          );
        });
      },
      onDownload: (format) => {
        setOverlay(NONE);
        if (format === "pdf") {
          window.print();
          return;
        }
        if (format === "html") {
          saveFile(
            `${title}.html`,
            "text/html",
            toHtml(
              title,
              blocks,
              resolveTask,
              document.documentElement.lang || "en",
            ),
          );
          return;
        }
        saveFile(
          `${title}.md`,
          "text/markdown",
          toMarkdown(title, blocks, resolveTask),
        );
      },
      canExportWorkspace: host.isWorkspaceAdmin === true,
      onExportZip: (scope) => {
        if (scope === "workspace" && host.isWorkspaceAdmin !== true) return;
        setOverlay(NONE);
        void exportZip.start(scope);
      },
      onExportRetry: exportZip.retry,
      onExportCancel: exportZip.cancel,
      onPrint: () => {
        setOverlay(NONE);
        window.print();
      },
      onNewDoc: host.canEdit
        ? () => {
            setOverlay(NONE);
            createPage.mutate(
              {
                title: copy.untitled,
                workspaceId,
                parentId: page.parentId,
                spaceId: page.spaceId ?? null,
              },
              { onSuccess: (created) => host.openPage?.(created.id) },
            );
          }
        : undefined,
      onNewSubpage: host.canEdit
        ? () =>
            createPage.mutate(
              {
                title: copy.untitled,
                workspaceId,
                parentId: pageId,
                idempotencyKey: crypto.randomUUID(),
              },
              {
                onSuccess: (created) => host.openPage?.(created.id),
                onError: (error) =>
                  host.notify?.(subpageFailureText(error, copy.header)),
              },
            )
        : undefined,
      subpagePending: createPage.isPending,
      onOpenShare: host.share ? () => setOverlay({ kind: "share" }) : undefined,
      ...(pageFollowing.query.data
        ? {
            following: pageFollowing.query.data.following,
            onToggleFollow: () => {
              if (pageFollowing.toggle.isPending) return;
              pageFollowing.toggle.mutate(
                !pageFollowing.query.data?.following,
                {
                  onError: () => host.notify?.(copy.header.followFailed),
                },
              );
            },
          }
        : {}),
      ...(host.pin
        ? {
            pinned: host.pin.pinned,
            pinPending: host.pin.pending,
            onTogglePin: () => {
              if (host.pin?.pending) return;
              host.pin?.toggle(!host.pin.pinned, () =>
                host.notify?.(copy.header.pinFailed),
              );
            },
          }
        : {}),
      onShareInvite: host.onShareInvite,
      onPublicLinkCopy: (url) => navigator.clipboard?.writeText(url),
      ...(host.publicLink
        ? {
            onPublicLinkCreate: host.publicLink.create,
            onPublicLinkRevoke: host.publicLink.revoke,
            onPublicLinkRotate: host.publicLink.rotate,
            onPublicLinkDismiss: host.publicLink.dismissCreated,
            onPublicLinkRetry: host.publicLink.retry,
          }
        : {}),
      onPanelTab: setPanelTab,
      onPanelOpenChange: setPanelOpen,
      onTocSelect: (id) => {
        tocPinned.current = true;
        setActiveTocId(id);
        if (
          id !== "title" &&
          richEditor.editor &&
          revealHeading(richEditor.editor, id)
        ) {
          return;
        }
        const target =
          id === "title"
            ? document.querySelector("article h1")
            : document.querySelector(`[data-block="${CSS.escape(id)}"]`);
        target?.scrollIntoView({ block: "start", behavior: "smooth" });
      },
      onSaveRetry: () => {
        editor.retry();
        void saver.retry();
      },
      onFormat: (format) => {
        if (!focused) return;
        if (format === "left" || format === "center" || format === "right") {
          patchBlock(focused, { align: format });
          return;
        }
        patchBlock(focused, {
          [format === "strike" ? "strike" : format]:
            !focused.properties[format === "strike" ? "strike" : format],
        });
      },
      onParagraphStyle: (type) => {
        if (!focused || focused.type === type) return;
        void editor
          .convertBlock(focused, type, focused.properties)
          .then((created) => {
            pendingFocus.current = created.id;
          })
          .catch(() => undefined);
      },
      onOpenVersions: () => {
        void saver.flush();
        setOverlay(NONE);
        setVersions({
          selectedId: null,
          namedOnly: false,
          compare: NO_COMPARE,
        });
      },
      onCloseVersions: () => setVersions(null),
      onCloseVersionView: () => {
        setOverlay(NONE);
        setVersions((current) =>
          current ? { ...current, selectedId: null } : current,
        );
      },
      // Even the newest entry opens as a copy: the page may have changed since it was captured.
      onSelectVersion: (id) =>
        setVersions((current) =>
          current ? { ...current, selectedId: id } : current,
        ),
      onMentionInsert: () => {
        const target = focusedId ?? blocks[blocks.length - 1]?.id ?? null;
        if (target) {
          const current = blockById(target);
          const base = current ? blockText(current) : "";
          setOverlay({
            kind: "mention",
            blockId: target,
            query: "",
            text: `${base}@`,
            before: `${base}@`,
          });
        }
      },
      onAccessLostCopy: () => {
        const text = accessLost?.text;
        if (!text) return;
        void navigator.clipboard
          ?.writeText(text)
          .then(() => setAccessLost((c) => (c ? { ...c, copied: true } : c)))
          .catch(() => undefined);
      },
      onLeavePage: host.leaveDoc,
      onRecoveryCopy: (id) => {
        const text = recoveries.find((entry) => entry.id === id)?.draft;
        if (!text) return;
        void navigator.clipboard
          ?.writeText(draftRecoveryText(text))
          .then(() => setCopiedRecoveryId(id))
          .catch(() => undefined);
      },
      onRecoveryReapply: (id) => {
        const draft = recoveries.find((entry) => entry.id === id)?.draft;
        const rich = richRef.current;
        if (!draft || !rich) return;
        // The member's text goes back into the block; it saves as a new
        // edit of the stored version.
        rich.applyDrafts(
          rich
            .currentDrafts()
            .map((current) =>
              current.id === draft.id
                ? { ...draft, version: undefined }
                : current,
            ),
        );
        dropRecovery(id);
      },
      onRecoveryDismiss: dropRecovery,
      onOpenComments: () => {
        setPanelTab("comments");
        setPanelOpen(true);
      },
      onNotice: host.notify,
      onClipboardAction: (action) => {
        if (!richEditor.editor) return;
        void runClipboardAction(richEditor.editor, action, () =>
          host.notify?.(copy.menubar.edit.clipboardBlocked),
        );
      },
      onEditorCommand: (command) => {
        const current = richEditor.editor;
        if (command === "wordCount") setOverlay({ kind: "wordCount" });
        else if (command === "shortcuts") setOverlay({ kind: "shortcuts" });
        else if (command === "focusMode") {
          viewPrefs.setFocusMode(!viewPrefs.focusMode);
        } else if (command === "comment") {
          if (current && !current.state.selection.empty) {
            callbacks.onCommentStart?.();
          } else callbacks.onOpenComments?.();
        } else if (command === "link" && current) {
          // The link form lives in the toolbar: show it first when hidden.
          if (!viewPrefs.prefs.toolbarShown) {
            viewPrefs.update({ toolbarShown: true });
          }
          window.setTimeout(
            () =>
              editorDom(current)?.dispatchEvent(
                new CustomEvent(OPEN_LINK_EVENT),
              ),
            0,
          );
        }
      },
      onToggleFullWidth: () =>
        viewPrefs.update({ fullWidth: !viewPrefs.prefs.fullWidth }),
      onToggleFocusMode: () => viewPrefs.setFocusMode(!viewPrefs.focusMode),
      onToggleToolbar: () =>
        viewPrefs.update({ toolbarShown: !viewPrefs.prefs.toolbarShown }),
      onShowShortcuts: () => setOverlay({ kind: "shortcuts" }),
      onShowWordCount: () => setOverlay({ kind: "wordCount" }),
      onShowPageInfo: () => setOverlay({ kind: "pageInfo" }),
      onPageSetupOpen: () => setOverlay({ kind: "pageSetup" }),
      onRenamePage: host.canEdit
        ? () => {
            setOverlay(NONE);
            const heading = document.querySelector<HTMLElement>("article h1");
            heading?.focus();
            if (heading) {
              const range = document.createRange();
              range.selectNodeContents(heading);
              const selection = window.getSelection();
              selection?.removeAllRanges();
              selection?.addRange(range);
            }
          }
        : undefined,
      onDuplicatePage: host.canEdit
        ? () => {
            setOverlay(NONE);
            if (duplicatePage.isPending) return;
            host.notify?.(copy.fileMenu.makeCopyPending);
            // The server copies the saved blocks: write the open edits first.
            afterSaved(() =>
              duplicatePage.mutate(
                {
                  pageId,
                  title: fillDocCopy(copy.fileMenu.copyTitle, { title }),
                },
                {
                  onSuccess: (copied) => {
                    host.notify?.(
                      copied.droppedBlockCount > 0
                        ? fillDocCopy(copy.fileMenu.makeCopyDropped, {
                            count: copied.droppedBlockCount,
                          })
                        : copy.fileMenu.makeCopyDone,
                    );
                    host.openPage?.(copied.pageId);
                  },
                  onError: (error) =>
                    host.notify?.(
                      (error as { status?: unknown }).status === 403
                        ? copy.fileMenu.makeCopyForbidden
                        : copy.fileMenu.makeCopyFailed,
                    ),
                },
              ),
            );
          }
        : undefined,
      onCommentStart: () => {
        const anchor = richEditor.editor
          ? anchorFromSelection(richEditor.editor)
          : null;
        // A selection that cannot be anchored still opens the thread list.
        if (anchor) setPendingAnchor(anchor);
        setPanelTab("comments");
        setPanelOpen(true);
      },
      onCommentCancel: () => setPendingAnchor(null),
      onCommentSelect: (id) => {
        setActiveCommentId(id);
        if (richEditor.editor) revealComment(richEditor.editor, id);
      },
      onOpenComment: (id) => {
        if (id === PENDING_ID) return;
        setActiveCommentId(id);
        setPanelTab("comments");
        setPanelOpen(true);
        document
          .getElementById(`comment-${id}`)
          ?.scrollIntoView?.({ block: "nearest" });
      },
      onCommentResolve: (id) => {
        const version = commentsQuery.data?.find((c) => c.id === id)?.version;
        resolveComment.mutate({ commentId: id, expectedVersion: version ?? 0 });
        if (id === activeCommentId) setActiveCommentId(null);
      },
      onCommentReopen: (id) => {
        const version = commentsQuery.data?.find((c) => c.id === id)?.version;
        reopenComment.mutate({ commentId: id, expectedVersion: version ?? 0 });
      },
      onCommentReact: host.viewerId
        ? (id, emoji, on) => {
            const viewerId = host.viewerId ?? "";
            reactToComment.mutate(
              {
                commentId: id,
                emoji,
                on,
                viewer: {
                  userId: viewerId,
                  name: host.personFor(viewerId).name,
                },
              },
              { onError: () => host.notify?.(copy.comments.reactionFailed) },
            );
          }
        : undefined,
      onCommentDelete: (id) => {
        const version = commentsQuery.data?.find((c) => c.id === id)?.version;
        deleteComment.mutate(
          { commentId: id, expectedVersion: version ?? 0 },
          {
            // Undo for a few seconds (UC-COL-F07): the author's own delete, or a moderator's.
            onSuccess: () =>
              host.notify?.(copy.comments.deletedToast, {
                label: copy.comments.undo,
                run: () => restoreComment.mutate(id),
              }),
          },
        );
        if (id === activeCommentId) setActiveCommentId(null);
      },
      onCommentMentionQuery: setCommentMentionQuery,
      onCommentCreate: (body, parentId, mentionIds, mentionTeamIds) => {
        const anchor = parentId ? null : pendingAnchor;
        const mentions = {
          ...(mentionIds?.length ? { mentionIds: [...mentionIds] } : {}),
          ...(mentionTeamIds?.length
            ? { mentionTeamIds: [...mentionTeamIds] }
            : {}),
        };
        if (!anchor) {
          createComment.mutate({
            pageId,
            body,
            ...(parentId ? { parentId } : {}),
            ...mentions,
          });
          return;
        }
        // The block the comment names must be stored before the producer can check it.
        afterSaved(() =>
          createComment.mutate(
            { pageId, body, anchor, ...mentions },
            { onSuccess: () => setPendingAnchor(null) },
          ),
        );
      },
    };

    // Typing stays on while offline; moving, trashing, copying and converting wait for the connection.
    const callbacks: DocPageCallbacks = online
      ? liveCallbacks
      : {
          ...liveCallbacks,
          offline: true,
          onTodoConvert: undefined,
          onTrashPage: undefined,
          onConfirmTrashPage: undefined,
          onMovePage: undefined,
          onMovePageTo: undefined,
          onDuplicatePage: undefined,
          onImportOpen: undefined,
          onExportZip: undefined,
          onRestoreOpenPage: undefined,
        };
    callbacksRef.current = callbacks;
    const blockSaveState = liveEditing
      ? collab.pending
        ? collab.connected
          ? "saving"
          : "offline"
        : "saved"
      : saver.saveState;
    const saveState: DocSaveState =
      editor.saveState === "error" || blockSaveState === "error"
        ? "error"
        : !online || blockSaveState === "offline"
          ? "offline"
          : editor.saveState === "saving" || blockSaveState === "saving"
            ? "saving"
            : "saved";
    const liveNote =
      collab.status === "unavailable"
        ? copy.live.unavailable
        : collab.typing.length > 0
          ? fillDocCopy(copy.live.typing, { names: collab.typing.join(", ") })
          : undefined;
    unsavedRef.current = saveState !== "saved";

    return (
      <DocPageScreenSurface
        copy={copy}
        header={header}
        saveState={saveState}
        liveNote={liveNote}
        editor={richEditor.editor}
        recoveries={recoveryViews}
        copiedRecoveryId={copiedRecoveryId}
        accessLost={accessLost ?? undefined}
        trashed={
          page.trashedAt
            ? {
                when: editedAtLabel(copy, page.trashedAt, now),
                canRestore: page.canRestore === true,
                busy: restorePage.isPending,
                failed: restorePage.isError,
              }
            : undefined
        }
        chips={chips}
        why={why}
        blocks={blockViews}
        tasks={mentionedTasks}
        relatedDocs={relatedDocs}
        toc={(summary
          ? [
              { id: "title", level: 1 as const, text: title },
              ...summary.outline.map((entry) => ({
                id: entry.id,
                level: (entry.level + 1) as 2 | 3 | 4,
                text: entry.text,
              })),
            ]
          : toTocEntries(title, blocks)
        ).map((entry) => ({
          ...entry,
          active: activeTocId ? entry.id === activeTocId : undefined,
        }))}
        stats={summary?.stats}
        headerAction={host.headerAction}
        comments={commentViews}
        commentsReadBoundary={commentRead.boundary}
        commentsUnread={commentRead.hasUnread}
        pendingQuote={pendingAnchor?.quote ?? null}
        panelTab={panelTab}
        files={filesPanel}
        activity={activityPanel}
        panelOpen={panelOpen}
        overlay={overlay}
        mentionTasks={mentionTasks}
        mentionPeople={mentionPeople}
        commentMentionPeople={host.mentionPeople}
        markTargets={markTargets}
        blockTypes={host.blockTypes}
        toolbar={toolbarCurrent(
          focused ??
            [...blocks].sort((x, y) => x.position - y.position)[0] ??
            null,
        )}
        versions={
          versions
            ? {
                list: versionList,
                selectedId: selectedVersionId,
                namedOnly: versions.namedOnly,
                canSave: host.canEdit,
                snapshotStatus: !selectedVersionId
                  ? "ready"
                  : snapshotQuery.isError
                    ? "error"
                    : snapshotQuery.isPending
                      ? "loading"
                      : "ready",
                onSnapshotRetry: () => void snapshotQuery.refetch(),
                status: versionsQuery.isError
                  ? "error"
                  : versionsQuery.isPending
                    ? "loading"
                    : "ready",
                onRetry: () => void versionsQuery.refetch(),
                onNamedOnlyChange: (namedOnly) =>
                  setVersions((current) =>
                    current ? { ...current, namedOnly } : current,
                  ),
                compare: {
                  // A task the text mentions reads as its key and title.
                  taskLabel: (taskId: string) => {
                    const task = resolveTask(taskId);
                    return isRestrictedTask(task)
                      ? copy.panel.restrictedTask
                      : `${task.key} ${task.title}`;
                  },
                  ...compareStateFor({
                    choice: versions.compare,
                    picked: comparePicked,
                    list: versionList,
                    older: olderSnapshot,
                    newer: newerSnapshot,
                    comparison,
                    update: (next) =>
                      setVersions((current) =>
                        current ? next(current) : current,
                      ),
                  }),
                },
              }
            : undefined
        }
        history={{
          canRestore: host.canEdit,
          saving: createVersion.isPending,
          saveFailed: createVersion.isError,
          restoring: restoreVersion.isPending,
          restoreFailed: restoreVersion.isError
            ? (restoreVersion.error as { status?: unknown }).status === 412
              ? "conflict"
              : "failed"
            : null,
          conflictCount: conflictCountOf(
            restoreVersion.error,
            restoreSeen.current,
          ),
          conflictTime: clock(now),
        }}
        importState={importing}
        templateAction={{
          saving: createTemplate.isPending,
          failed:
            createTemplate.isError &&
            (createTemplate.error as { status?: unknown }).status !== 403,
          forbidden:
            createTemplate.isError &&
            (createTemplate.error as { status?: unknown }).status === 403,
        }}
        exportState={exportZip.view}
        templates={{
          status: templatesQuery.isError
            ? "error"
            : templatesQuery.isPending
              ? "loading"
              : "ready",
          templates: (templatesQuery.data ?? []).map((template) => ({
            id: template.id,
            name: template.name,
            description: template.description,
            blockCount: template.blockCount,
            canManage: template.canManage,
          })),
          busyId: templateBusy,
          failure: templateFailure,
        }}
        share={
          host.share
            ? {
                ...host.share,
                ...(host.publicLink
                  ? { publicLink: host.publicLink.view }
                  : {}),
                space: {
                  ...host.share.space,
                  name: host.share.space.department
                    ? fillDocCopy(copy.meta.department, {
                        name: host.share.space.name,
                      })
                    : host.share.space.name,
                },
              }
            : undefined
        }
        movePage={
          overlay.kind === "movePage"
            ? {
                pages: movePageDestinations,
                canTopLevel: page.parentId !== null,
                busy: movePageMutation.isPending,
                failure: movePageMutation.isError
                  ? moveFailure(movePageMutation.error)
                  : null,
              }
            : undefined
        }
        trashConfirm={
          overlay.kind === "trashPage"
            ? {
                below: overlay.below,
                busy: archivePage.isPending,
                failed: archivePage.isError,
                subtreeRefused: isSubtreeRefusal(archivePage.error),
              }
            : undefined
        }
        trash={{
          pages: (trashQuery.data?.pages ?? [])
            .flatMap((chunk) => chunk.pages)
            .map((entry) => ({
              id: entry.id,
              title: entry.title,
              icon: entry.icon,
            })),
          listFailed: trashQuery.isError,
          hasMore: trashQuery.hasNextPage,
          loadingMore: trashQuery.isFetchingNextPage,
          loading: trashQuery.isLoading,
          failed: restorePage.isError || deletePage.isError,
          subtreeRefused:
            isSubtreeRefusal(restorePage.error) ||
            isSubtreeRefusal(deletePage.error),
          busyId:
            (restorePage.isPending ? restorePage.variables : null) ??
            (deletePage.isPending ? deletePage.variables : null) ??
            null,
        }}
        pickerPages={pickerPages}
        pickerBoards={pickerBoards}
        convert={{
          boards: host.convertBoards ?? [],
          groups: host.convertGroups ?? null,
          boardId: overlay.kind === "convertTask" ? overlay.boardId : null,
          lineText:
            overlay.kind === "convertTask"
              ? (blockById(overlay.blockId)?.properties.text ?? "")
              : "",
          busy: convertTodo.isPending,
          failed: convertTodo.isError,
          failedStep: convertTodo.isError
            ? convertTodoFailedStep(convertTodo.error)
            : null,
        }}
        readOnly={!host.canEdit || !!accessLost}
        canComment
        canFormat={host.canEdit}
        callbacks={callbacks}
        tools={
          richEditor.editor
            ? {
                view: {
                  fullWidth: viewPrefs.prefs.fullWidth,
                  focusMode: viewPrefs.focusMode,
                  toolbarShown: viewPrefs.prefs.toolbarShown,
                  spellcheck: viewPrefs.prefs.spellcheck,
                },
                hosts: {
                  onPickPage: callbacks.onOpenPagePicker,
                  onPickBoard: callbacks.onOpenBoardPicker,
                },
                onSpellcheck: (on) => viewPrefs.update({ spellcheck: on }),
                stats: () =>
                  richEditor.editor ? docStats(richEditor.editor) : null,
                info: {
                  editedBy: header.editedBy,
                  editedAt: header.editedAt,
                },
                pageSetup: viewPrefs.prefs.pageSetup,
                onPageSetupChange: (pageSetup) =>
                  viewPrefs.update({ pageSetup }),
              }
            : undefined
        }
        onCopyLink={() => {
          void navigator.clipboard?.writeText(window.location.href);
        }}
      />
    );
  };
}

const IDLE_IMPORT: DocImportView = {
  busy: false,
  error: null,
  fileName: null,
  imagesDropped: 0,
};

const EMPTY = {
  header: {
    title: "",
    crumbs: [],
    editedBy: null,
    editedAt: null,
    presence: [],
  },
  saveState: "saved",
  chips: [],
  why: null,
  blocks: [],
  tasks: [],
  relatedDocs: [],
  toc: [],
  comments: [],
  panelTab: "links",
  overlay: NONE,
  mentionTasks: [],
} as const;
