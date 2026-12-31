import { useEffect, useRef, useState, type ReactNode } from "react";
import type { Editor } from "@tiptap/react";
import type { BlockType, VersionComparison } from "@notrelix/docs-core";
import { Button, NotFoundState, Skeleton, cn } from "@notrelix/ui-web";
import type { DocPageCopy } from "./doc-page.copy";
import {
  DocArticleSurface,
  type DocArticleSurfaceProps,
} from "./doc-article-surface";
import { DocAccessNoticeSurface } from "./doc-access-notice-surface";
import { DocPageBarSurface } from "./doc-page-bar-surface";
import {
  DocPageSetupDialogSurface,
  DocShortcutsDialogSurface,
  DocStatsDialogSurface,
  type PageSetup,
} from "./doc-tools-dialogs-surface";
import type { InsertHosts } from "../editor/block-insert";
import type { DocStatsView } from "../editor/doc-stats";
import type {
  DocBlockView,
  DocChip,
  DocCommentView,
  DocConvertView,
  DocMarkTargets,
  DocMentionPeople,
  DocPickerPageView,
  DocMovePageView,
  DocTrashConfirmView,
  DocTrashedView,
  DocTrashView,
  DocHeaderView,
  DocExportView,
  DocOverlay,
  DocPageCallbacks,
  DocPickerBoardView,
  DocRecoveryView,
  DocPanelTab,
  DocActivityPanel,
  DocFilesPanel,
  DocRelatedDoc,
  DocSaveState,
  DocShareView,
  DocTaskRef,
  DocTaskResolution,
  DocTocEntry,
  DocVersionView,
  DocHistoryActionView,
  DocImportView,
  DocTemplateActionView,
  DocTemplatesView,
} from "./doc-page-models";
import {
  DocBoardPickerDialogSurface,
  DocConvertTaskDialogSurface,
  DocMovePageDialogSurface,
  DocPagePickerDialogSurface,
  DocTrashConfirmDialogSurface,
  DocTrashDialogSurface,
} from "./doc-dialogs-surface";
import {
  DocImportDialogSurface,
  DocRestoreVersionDialogSurface,
  DocSaveTemplateDialogSurface,
  DocSaveVersionDialogSurface,
} from "./doc-history-dialogs-surface";
import { DocExportDialogSurface } from "./doc-export-dialog-surface";
import { DocShareDialogSurface } from "./doc-share-dialog-surface";
import { DocTemplatesDialogSurface } from "./doc-templates-dialog-surface";
import { DocSidePanelSurface } from "./doc-side-panel-surface";
import {
  DEFAULT_TOOLBAR_CURRENT,
  DocMenuBar,
  DocToolbarSurface,
  type DocToolbarCurrent,
} from "./doc-toolbar-surface";
import {
  DocVersionBarSurface,
  DocVersionPanelSurface,
  type DocVersionPanelCompare,
} from "./doc-versions-surface";
import { DocVersionCompareSurface } from "./doc-version-compare-surface";

export interface DocVersionsState {
  readonly list: readonly DocVersionView[];
  /** The version the page shows; null while it shows its current content. */
  readonly selectedId: string | null;
  readonly namedOnly: boolean;
  readonly onNamedOnlyChange?: (value: boolean) => void;
  /** Whether the viewer may save a named version. */
  readonly canSave?: boolean;
  /** The chosen version's content: `loading` and `error` replace the page. */
  readonly snapshotStatus?: "ready" | "loading" | "error";
  readonly onSnapshotRetry?: () => void;
  /** The list read: `loading` and `error` replace the entries. */
  readonly status?: "ready" | "loading" | "error";
  readonly onRetry?: () => void;
  /** Compare two entries: the panel's picking, then the comparison in the page area. */
  readonly compare?: DocVersionsCompareState;
}

export interface DocVersionsCompareState extends DocVersionPanelCompare {
  /** Whether the comparison replaces the page area. */
  readonly showing: boolean;
  readonly older?: DocVersionView;
  readonly newer?: DocVersionView;
  readonly status: "loading" | "error" | "ready";
  /** The entry that could not be read. */
  readonly failedNumber?: number;
  readonly comparison: VersionComparison | null;
  readonly changesOnly: boolean;
  readonly onChangesOnlyChange: (value: boolean) => void;
  readonly onClose: () => void;
  readonly onRetry: () => void;
  readonly taskLabel?: (taskId: string) => string;
}

export interface DocPageScreenSurfaceProps {
  readonly status?: "ready" | "loading" | "notFound" | "loadFailed";
  readonly copy: DocPageCopy;
  readonly header: DocHeaderView;
  readonly saveState: DocSaveState;
  /** Who is typing, or why live editing is off; said aloud politely. */
  readonly liveNote?: string;
  readonly chips: readonly DocChip[];
  readonly why: string | null;
  readonly blocks: readonly DocBlockView[];
  readonly tasks: readonly DocTaskResolution[];
  readonly relatedDocs: readonly DocRelatedDoc[];
  readonly toc: readonly DocTocEntry[];
  /** Word and character counts of the page, shown by the document bar. */
  readonly stats?: { readonly words: number; readonly characters: number };
  /** A host action in the page header (see `DocPageHost.headerAction`). */
  readonly headerAction?: ReactNode;
  readonly comments: readonly DocCommentView[];
  /** The selected text a comment is being written on. */
  readonly pendingQuote?: string | null;
  readonly panelTab: DocPanelTab;
  /** The page's attachments for the side panel's Files tab. */
  readonly files?: DocFilesPanel;
  /** The page's activity feed for the side panel's Activity tab. */
  readonly activity?: DocActivityPanel;
  /** Whether the side panel shows; the host owns and remembers it. */
  readonly panelOpen?: boolean;
  readonly overlay: DocOverlay;
  readonly mentionTasks: readonly DocTaskRef[];
  /** Members the typed "@" may mention. */
  readonly mentionPeople?: DocMentionPeople;
  /** Members "@" may mention in a comment field of the side panel. */
  readonly commentMentionPeople?: DocMentionPeople;
  /** Where the viewer had read the comments when the page opened. */
  readonly commentsReadBoundary?: string | null;
  /** New comments from someone else wait in the Comments tab. */
  readonly commentsUnread?: boolean;
  /** Where mention chips and page references in the text lead. */
  readonly markTargets?: DocMarkTargets;
  readonly blockTypes?: readonly BlockType[];
  readonly toolbar?: DocToolbarCurrent;
  /** The page's editor; absent keeps the plain per-block surface. */
  readonly editor?: Editor | null;
  readonly recoveries?: readonly DocRecoveryView[];
  readonly copiedRecoveryId?: string | null;
  /** The right to edit was lost while the page was open (see `DocAccessNoticeSurface`). */
  readonly accessLost?: { readonly text: string; readonly copied: boolean };
  /** The page is in the trash (see `DocAccessNoticeSurface`). */
  readonly trashed?: DocTrashedView;
  readonly versions?: DocVersionsState;
  /** The history dialogs' write state (save version, restore). */
  readonly history?: DocHistoryActionView;
  /** The "Save as template" dialog's write state. */
  readonly templateAction?: DocTemplateActionView;
  /** The ZIP download in progress or failed; absent draws no dialog. */
  readonly exportState?: DocExportView | null;
  /** The templates dialog's list and write state. */
  readonly templates?: DocTemplatesView;
  /** The import dialog's state. */
  readonly importState?: DocImportView;
  readonly share?: DocShareView;
  /** The trash list the trash dialog shows. */
  readonly trash?: DocTrashView;
  /** The confirmation before the open page and the pages under it go to the trash. */
  readonly trashConfirm?: DocTrashConfirmView;
  /** The "Move to" dialog's destinations and write state. */
  readonly movePage?: DocMovePageView;
  /** The pages the page picker offers. */
  readonly pickerPages?: readonly DocPickerPageView[];
  /** The boards the board picker offers. */
  readonly pickerBoards?: readonly DocPickerBoardView[];
  /** The convert-to-task dialog's boards and groups. */
  readonly convert?: DocConvertView;
  readonly readOnly?: boolean;
  readonly canComment?: boolean;
  readonly canFormat?: boolean;
  readonly callbacks?: DocPageCallbacks;
  readonly onCopyLink?: () => void;
  /** The menu bar's view state and the data of its tool dialogs (needs an editor). */
  readonly tools?: DocPageTools;
}

export interface DocPageTools {
  readonly view: {
    readonly fullWidth: boolean;
    readonly focusMode: boolean;
    readonly toolbarShown: boolean;
    readonly spellcheck: boolean;
  };
  readonly hosts: InsertHosts;
  readonly onSpellcheck: (on: boolean) => void;
  /** Reads the word count of the page now (the editor's current text). */
  readonly stats: () => DocStatsView | null;
  readonly info?: {
    readonly editedBy: string | null;
    readonly editedAt: string | null;
  };
  readonly pageSetup: PageSetup;
  readonly onPageSetupChange: (setup: PageSetup) => void;
}

/**
 * The document page (Final-Docs-2): the document bar, the menu bar and
 * formatting toolbar, the page sheet and the side panel; version history
 * swaps the toolbar for nothing, shows the page read-only, and adds the version bar while a version is open.
 */
export function DocPageScreenSurface(props: DocPageScreenSurfaceProps) {
  const { copy, status = "ready" } = props;

  if (status === "loading") {
    return (
      <div
        role="status"
        aria-label={copy.loading}
        className="flex h-full min-h-0 flex-1 flex-col gap-6 bg-doc-page p-8"
      >
        <Skeleton className="h-8 w-1/3" />
        <Skeleton className="h-6 w-2/3" />
        <Skeleton className="h-6 w-1/2" />
        <Skeleton className="h-40 w-full" />
      </div>
    );
  }

  if (status === "loadFailed") {
    return (
      <div className="grid h-full min-h-0 flex-1 place-items-center bg-doc-page p-8">
        <NotFoundState
          title={copy.loadFailedTitle}
          description={copy.loadFailed}
          action={
            <Button variant="outline" onClick={props.callbacks?.onRetryLoad}>
              {copy.loadRetry}
            </Button>
          }
        />
      </div>
    );
  }

  if (status === "notFound") {
    return (
      <div className="grid h-full min-h-0 flex-1 place-items-center bg-doc-page p-8">
        <NotFoundState
          title={copy.notFoundTitle}
          description={copy.notFound}
          action={
            props.callbacks?.onLeavePage ? (
              <Button variant="outline" onClick={props.callbacks.onLeavePage}>
                {copy.notFoundBack}
              </Button>
            ) : undefined
          }
        />
      </div>
    );
  }

  return <DocPageReady {...props} />;
}

/** The ready page; its hooks live here so loading and not-found stay hook-free. */
function DocPageReady(props: DocPageScreenSurfaceProps) {
  const { copy } = props;
  const {
    header,
    saveState,
    liveNote,
    chips,
    why,
    blocks,
    tasks,
    relatedDocs,
    toc,
    stats,
    headerAction,
    comments,
    pendingQuote,
    panelTab,
    files,
    activity,
    panelOpen = true,
    overlay,
    mentionTasks,
    mentionPeople,
    commentMentionPeople,
    commentsReadBoundary,
    commentsUnread,
    markTargets,
    blockTypes,
    toolbar = DEFAULT_TOOLBAR_CURRENT,
    editor,
    recoveries,
    copiedRecoveryId,
    accessLost,
    trashed,
    versions,
    history,
    templateAction,
    exportState,
    templates,
    importState,
    share,
    trash,
    trashConfirm,
    movePage,
    pickerPages,
    pickerBoards,
    convert,
    readOnly = false,
    canComment = false,
    canFormat = false,
    callbacks,
    onCopyLink,
    tools,
  } = props;
  const focusMode = tools?.view.focusMode === true;
  const toolbarMenu = tools
    ? {
        view: {
          ...tools.view,
          panelOpen,
          panelTab,
        },
        hosts: tools.hosts,
        onSpellcheck: tools.onSpellcheck,
      }
    : undefined;

  const scroller = useRef<HTMLDivElement | null>(null);
  const [spyId, setSpyId] = useState<string | null>(null);
  const tocIds = toc.map((entry) => entry.id).join("|");

  // Scroll spy: the contents entry of the last heading above the fold.
  useEffect(() => {
    const element = scroller.current;
    if (!element) return;
    const update = () => {
      const top = element.getBoundingClientRect().top + 80;
      let current: string | null = null;
      for (const id of tocIds.split("|")) {
        if (id === "title") continue;
        const heading = element.querySelector<HTMLElement>(
          `[data-block="${CSS.escape(id)}"]`,
        );
        if (heading && heading.getBoundingClientRect().top <= top) current = id;
      }
      setSpyId(current);
    };
    update();
    element.addEventListener("scroll", update, { passive: true });
    return () => element.removeEventListener("scroll", update);
  }, [tocIds]);

  const viewing =
    !versions?.compare?.showing && versions && versions.selectedId
      ? (versions.list.find((entry) => entry.id === versions.selectedId) ??
        null)
      : null;
  // The comparison takes the page area once both entries are known.
  const compareState = versions?.compare;
  const comparing =
    compareState?.showing && compareState.older && compareState.newer
      ? {
          ...compareState,
          older: compareState.older,
          newer: compareState.newer,
        }
      : null;
  const shareOpen = overlay.kind === "share" && share !== undefined;
  const dialogOpen =
    shareOpen ||
    (overlay.kind === "trash" && trash !== undefined) ||
    (overlay.kind === "trashPage" && trashConfirm !== undefined) ||
    (overlay.kind === "movePage" && movePage !== undefined) ||
    (overlay.kind === "saveVersion" && history !== undefined) ||
    (overlay.kind === "restoreVersion" && history !== undefined) ||
    (exportState !== undefined && exportState !== null) ||
    (overlay.kind === "saveTemplate" && templateAction !== undefined) ||
    (overlay.kind === "templates" && templates !== undefined) ||
    (overlay.kind === "importPage" && importState !== undefined) ||
    (overlay.kind === "pagePicker" && pickerPages !== undefined) ||
    (overlay.kind === "boardPicker" && pickerBoards !== undefined) ||
    (overlay.kind === "convertTask" && convert !== undefined) ||
    (tools !== undefined &&
      (overlay.kind === "shortcuts" ||
        overlay.kind === "wordCount" ||
        overlay.kind === "pageInfo" ||
        overlay.kind === "pageSetup"));
  const articleProps: DocArticleSurfaceProps = {
    copy,
    title: header.title,
    icon: header.icon,
    chips,
    why,
    blocks,
    readOnly: readOnly || versions !== undefined,
    compare: versions !== undefined,
    fullWidth: tools?.view.fullWidth === true,
    overlay,
    mentionTasks,
    mentionPeople,
    markTargets,
    blockTypes,
    editor,
    recoveries,
    copiedRecoveryId,
    callbacks,
  };

  return (
    <>
      <div
        className="flex h-full min-h-0 min-w-0 flex-1 flex-col bg-doc-page text-body leading-[1.45] text-foreground"
        aria-hidden={dialogOpen || undefined}
        inert={dialogOpen || undefined}
      >
        {focusMode || !viewing ? null : (
          <DocVersionBarSurface
            copy={copy}
            version={viewing}
            callbacks={callbacks}
          />
        )}
        {focusMode || versions ? null : (
          <DocAccessNoticeSurface
            copy={copy}
            accessLost={accessLost}
            trashed={trashed}
            readOnly={readOnly}
            callbacks={callbacks}
          />
        )}
        <p
          role="status"
          className="px-4 text-crumb text-meta-foreground empty:hidden"
        >
          {liveNote}
        </p>
        {focusMode ? (
          <button
            type="button"
            onClick={callbacks?.onToggleFocusMode}
            className="fixed top-3 right-4 z-dropdown inline-flex h-8 items-center gap-1.5 rounded-[8px] border border-line-strong bg-doc-panel px-3 text-compact font-medium text-foreground shadow-popover outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            {copy.menubar.view.exitFocus}
          </button>
        ) : (
          // On a phone the comparison has its own bar with a way back (artboard Doc-Version-Compare-M).
          <div className={cn("contents", comparing && "max-sm:hidden")}>
            <DocPageBarSurface
              copy={copy}
              header={header}
              saveState={saveState}
              stats={stats}
              headerAction={headerAction}
              shareOpen={shareOpen}
              canShare={share !== undefined}
              panelOpen={versions ? undefined : panelOpen}
              commentCount={comments.filter((c) => !c.resolved).length}
              menus={
                editor && toolbarMenu ? (
                  <DocMenuBar
                    copy={copy}
                    editor={editor}
                    fileMenuOpen={overlay.kind === "fileMenu"}
                    canEdit={canFormat && !readOnly}
                    menu={toolbarMenu}
                    callbacks={callbacks}
                  />
                ) : undefined
              }
              callbacks={callbacks}
            />
          </div>
        )}
        {focusMode || versions ? null : (
          <DocToolbarSurface
            copy={copy}
            current={toolbar}
            fileMenuOpen={overlay.kind === "fileMenu"}
            downloadOpen={overlay.kind === "fileMenu" && overlay.downloadOpen}
            canShare={share !== undefined}
            canFormat={canFormat && !readOnly}
            editor={editor}
            callbacks={callbacks}
            menu={toolbarMenu}
          />
        )}
        <div className="relative flex min-h-0 flex-1">
          {comparing ? (
            <DocVersionCompareSurface
              copy={copy}
              older={comparing.older}
              newer={comparing.newer}
              status={comparing.status}
              failedNumber={comparing.failedNumber}
              comparison={comparing.comparison}
              changesOnly={comparing.changesOnly}
              onChangesOnlyChange={comparing.onChangesOnlyChange}
              onClose={comparing.onClose}
              onRetry={comparing.onRetry}
              taskLabel={comparing.taskLabel}
            />
          ) : null}
          <div
            ref={scroller}
            className={cn(
              "flex min-w-0 flex-1 justify-center overflow-auto px-8 pt-9 pb-16",
              comparing && "hidden",
            )}
          >
            {viewing && versions?.snapshotStatus === "loading" ? (
              <p
                role="status"
                className="m-0 text-compact text-meta-foreground"
              >
                {copy.versions.snapshotLoading}
              </p>
            ) : viewing && versions?.snapshotStatus === "error" ? (
              <div
                role="alert"
                className="flex flex-col items-start gap-2 text-compact text-meta-foreground"
              >
                <p className="m-0">{copy.versions.snapshotError}</p>
                <button
                  type="button"
                  onClick={versions.onSnapshotRetry}
                  className="inline-flex h-7.5 items-center rounded-[7px] border border-line-strong bg-doc-panel px-3 font-medium text-foreground outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring"
                >
                  {copy.versions.retry}
                </button>
              </div>
            ) : (
              <DocArticleSurface {...articleProps} />
            )}
          </div>
          {versions ? (
            <DocVersionPanelSurface
              copy={copy}
              versions={versions.list}
              selectedId={versions.selectedId}
              namedOnly={versions.namedOnly}
              canSave={versions.canSave}
              onNamedOnlyChange={versions.onNamedOnlyChange}
              status={versions.status}
              onRetry={versions.onRetry}
              compare={versions.compare}
              besideComparison={comparing !== null}
              callbacks={callbacks}
            />
          ) : panelOpen && !focusMode ? (
            <DocSidePanelSurface
              copy={copy}
              tab={panelTab}
              tasks={tasks}
              relatedDocs={relatedDocs}
              toc={toc.map((entry) => ({
                ...entry,
                active: entry.active ?? (entry.id === spyId || undefined),
              }))}
              comments={comments}
              pendingQuote={pendingQuote}
              canComment={canComment && !readOnly}
              files={files}
              activity={activity}
              mentionPeople={commentMentionPeople}
              commentsReadBoundary={commentsReadBoundary}
              commentsUnread={commentsUnread}
              callbacks={callbacks}
            />
          ) : null}
        </div>
      </div>
      {overlay.kind === "trash" && trash ? (
        <DocTrashDialogSurface
          copy={copy}
          trash={trash}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "movePage" && movePage ? (
        <DocMovePageDialogSurface
          copy={copy}
          move={movePage}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "trashPage" && trashConfirm ? (
        <DocTrashConfirmDialogSurface
          copy={copy}
          title={header.title}
          confirm={trashConfirm}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "saveVersion" && history ? (
        <DocSaveVersionDialogSurface
          copy={copy}
          action={history}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "restoreVersion" && history && viewing ? (
        <DocRestoreVersionDialogSurface
          copy={copy}
          version={viewing}
          action={history}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "saveTemplate" && templateAction ? (
        <DocSaveTemplateDialogSurface
          copy={copy}
          action={templateAction}
          callbacks={callbacks}
        />
      ) : null}
      {exportState ? (
        <DocExportDialogSurface
          copy={copy}
          view={exportState}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "templates" && templates ? (
        <DocTemplatesDialogSurface
          copy={copy}
          view={templates}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "importPage" && importState ? (
        <DocImportDialogSurface
          copy={copy}
          state={importState}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "pagePicker" && pickerPages ? (
        <DocPagePickerDialogSurface
          copy={copy}
          blockId={overlay.blockId}
          pages={pickerPages}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "boardPicker" && pickerBoards ? (
        <DocBoardPickerDialogSurface
          copy={copy}
          blockId={overlay.blockId}
          boards={pickerBoards}
          callbacks={callbacks}
        />
      ) : null}
      {overlay.kind === "convertTask" && convert ? (
        <DocConvertTaskDialogSurface
          copy={copy}
          blockId={overlay.blockId}
          convert={convert}
          callbacks={callbacks}
        />
      ) : null}
      {tools && overlay.kind === "shortcuts" ? (
        <DocShortcutsDialogSurface copy={copy} callbacks={callbacks} />
      ) : null}
      {tools && (overlay.kind === "wordCount" || overlay.kind === "pageInfo")
        ? (() => {
            const stats = tools.stats();
            return stats ? (
              <DocStatsDialogSurface
                copy={copy}
                stats={stats}
                info={
                  overlay.kind === "pageInfo"
                    ? (tools.info ?? { editedBy: null, editedAt: null })
                    : undefined
                }
                callbacks={callbacks}
              />
            ) : null;
          })()
        : null}
      {tools && overlay.kind === "pageSetup" ? (
        <DocPageSetupDialogSurface
          copy={copy}
          setup={tools.pageSetup}
          onChange={tools.onPageSetupChange}
          callbacks={callbacks}
        />
      ) : null}
      {shareOpen && share ? (
        <DocShareDialogSurface
          copy={copy}
          pageTitle={header.title}
          share={share}
          callbacks={callbacks}
          onCopyLink={onCopyLink}
        />
      ) : null}
    </>
  );
}
