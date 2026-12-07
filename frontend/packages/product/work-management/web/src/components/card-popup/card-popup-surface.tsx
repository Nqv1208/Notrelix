import type { ClipboardEvent, DragEvent, ReactNode } from "react";
import { X } from "lucide-react";
import { Dialog, DialogContent, DialogTitle, cn } from "@notrelix/ui-web";
import {
  CardPopupProvider,
  StaleSchemaProvider,
  type CardPopupModel,
  type PopupStaleSchema,
} from "./card-popup-context";
import { useCardPopup } from "./card-popup-context";
import { PopupHeader } from "./popup-header";
import { PopupTitleRow } from "./popup-title-row";
import { PopupQuickRow } from "./popup-quick-row";
import { IconBtn } from "./popup-ui";
import { ChipsRow } from "./chips-row";
import { DescriptionSection } from "./sections/description-section";
import { FieldsSection } from "./sections/fields-section";
import { ChecklistsSection } from "./sections/checklists-section";
import { AttachmentsSection } from "./sections/attachments-section";
import { LinksSection } from "./sections/links-section";
import { ApprovalSection } from "./approval/approval-section";
import { CommentsBar, CommentsColumn } from "./comments/comments-column";
import {
  PopupBanners,
  PopupDeleted,
  PopupGone,
  PopupLoadError,
  PopupMoved,
  PopupSkeleton,
} from "./states/popup-states";
import { useCardPopupCopy } from "./use-card-popup-copy";

export type CardPopupStatus =
  "loading" | "error" | "gone" | "deleted" | "moved" | "ready";

export interface CardPopupSurfaceProps {
  readonly status: CardPopupStatus;
  /** The model; required once the card is `ready`. */
  readonly model?: CardPopupModel;
  readonly onClose: () => void;
  readonly onRetry?: () => void;
  /** Gives focus back to the opener as the popup closes. */
  readonly onCloseAutoFocus?: (event: Event) => void;
  /** The bar under the columns (create mode: "Tạo tiếp thẻ khác", Huỷ, Tạo thẻ). */
  readonly footer?: ReactNode;
  /** Another person's save won: the notice shows and the fields are fresh. */
  readonly conflict?: boolean;
  /** Who saved first, when the server named them. */
  readonly conflictBy?: string | null;
  /** Who deleted the card (status `deleted`); null: the server named no one. */
  readonly deletedBy?: string | null;
  /** Restores the deleted card (status `deleted`); absent for a person who may not. Rejects with the refusal reason key. */
  readonly onRestoreDeleted?: () => Promise<void>;
  /** The board the card was moved to (status `moved`) and the way to open it there. */
  readonly movedTo?: {
    readonly boardTitle: string;
    readonly onOpen?: () => void;
  };
  /** The comment the person had typed and not sent on a card that is gone: kept to copy. */
  readonly keptDraft?: string;
  /** The conflict is a field the board no longer has (D12): names who changed it. */
  readonly staleSchema?: PopupStaleSchema | null;
  readonly onReloadConflict?: () => void | Promise<unknown>;
  /** Dialogs of the host that must sit inside the popup (the draft confirm). */
  readonly overlays?: ReactNode;
  /**
   * `modal` (the default): a dialog over the page. `pane`: a region beside the
   * view that opened it (the tablet Table's split, `Final-T-Table` chia-doi),
   * one column, no backdrop or focus trap; Escape still closes it.
   */
  readonly presentation?: "modal" | "pane";
}

/**
 * The card popup: a modal over the board (a full-height sheet on a phone).
 * Radix traps focus, Escape closes and focus returns to the card that opened
 * it. The left column holds the card, the right one its comments and activity.
 */
export function CardPopupSurface({
  status,
  model,
  onClose,
  onRetry,
  onCloseAutoFocus,
  footer,
  conflict,
  conflictBy,
  deletedBy,
  onRestoreDeleted,
  movedTo,
  keptDraft,
  staleSchema,
  onReloadConflict,
  overlays,
  presentation = "modal",
}: CardPopupSurfaceProps) {
  const pane = presentation === "pane";
  const fallbackCopy = useCardPopupCopy();
  const t = (model?.copy ?? fallbackCopy).shell;
  const ready = status === "ready" && model;
  const canAttach = Boolean(
    ready &&
    model.mode === "view" &&
    model.readOnly === null &&
    model.capabilities.canEditFields &&
    model.callbacks.onAddFile,
  );

  // Files dropped or pasted anywhere on the card are attached, like "Chọn tệp" in the attach panel.
  const fileDrop = {
    onDragOver: (event: DragEvent<HTMLElement>) => {
      if (canAttach && event.dataTransfer.types.includes("Files"))
        event.preventDefault();
    },
    onDrop: (event: DragEvent<HTMLElement>) => {
      if (!canAttach || event.dataTransfer.files.length === 0) return;
      event.preventDefault();
      for (const dropped of Array.from(event.dataTransfer.files))
        model?.callbacks.onAddFile?.(dropped);
    },
    onPaste: (event: ClipboardEvent<HTMLElement>) => {
      if (!canAttach || event.clipboardData.files.length === 0) return;
      event.preventDefault();
      for (const pasted of Array.from(event.clipboardData.files))
        model?.callbacks.onAddFile?.(pasted);
    },
  };
  const label = ready ? model.card.title || t.dialogLabel : t.dialogLabel;

  const body = (
    <>
      {ready ? (
        <CardPopupProvider value={model}>
          <StaleSchemaProvider value={staleSchema ?? null}>
            <PopupHeader onClose={onClose} pane={pane} />
            <div
              className={cn(
                "flex min-h-0 flex-1 flex-col overflow-y-auto",
                !pane && "md:flex-row md:overflow-hidden",
              )}
            >
              <div
                // 720 px when the popup is 1120 px wide; the column gives way first when the window is narrower.
                className={cn(
                  "relative box-border min-w-0 pb-6",
                  !pane && "md:flex-[0_1_720px] md:overflow-y-auto",
                  // A new card has no comments yet: on a phone they wait below the fold (Kanban-CardPopup-M-Create).
                  model.mode === "create" &&
                    "max-md:min-h-full max-md:shrink-0",
                )}
                data-popup-left=""
              >
                {model.slots.coverBanner}
                <PopupBanners
                  conflict={conflict}
                  conflictBy={conflictBy}
                  staleSchema={staleSchema}
                  onReload={onReloadConflict}
                />
                <PopupTitleRow />
                <PopupQuickRow />
                <ChipsRow />
                <CreateOptionalSections />
              </div>
              <aside
                aria-label={model.copy.shell.comments}
                className={cn(
                  "relative box-border flex min-w-0 flex-col border-t border-line bg-background px-4 pt-4 pb-6",
                  pane
                    ? "md:px-5"
                    : "md:min-w-[300px] md:flex-[0_1_400px] md:overflow-y-auto md:border-t-0 md:border-l md:px-5",
                  // Every card popup artboard draws a 12 px rhythm in the comments column (`.pop-r{gap:12px}`
                  // overrides the base 14), the open card as the create card.
                  "gap-3",
                )}
              >
                <ApprovalSection />
                <CommentsColumn />
              </aside>
            </div>
            <CommentsBar />
            {footer}
            {overlays}
          </StaleSchemaProvider>
        </CardPopupProvider>
      ) : (
        <>
          <div className="flex h-14 flex-none items-center justify-end border-b border-line pr-3 pl-4">
            <IconBtn aria-label={t.close} onClick={onClose}>
              <X aria-hidden="true" className="size-4" />
            </IconBtn>
          </div>
          {status === "loading" ? <PopupSkeleton /> : null}
          {status === "error" ? (
            <PopupLoadError onRetry={onRetry ?? onClose} onClose={onClose} />
          ) : null}
          {status === "gone" ? (
            <PopupGone onClose={onClose} draft={keptDraft} />
          ) : null}
          {status === "deleted" ? (
            <PopupDeleted
              by={deletedBy ?? null}
              onClose={onClose}
              draft={keptDraft}
              onRestore={onRestoreDeleted}
            />
          ) : null}
          {status === "moved" && movedTo ? (
            <PopupMoved
              boardTitle={movedTo.boardTitle}
              onOpen={movedTo.onOpen}
              onClose={onClose}
              draft={keptDraft}
            />
          ) : null}
        </>
      )}
    </>
  );

  if (pane)
    return (
      <section
        role="region"
        aria-label={label}
        data-popup-pane=""
        // An inline editor closes itself on Escape; otherwise Escape closes the pane.
        onKeyDown={(event) => {
          if (event.key !== "Escape" || event.defaultPrevented) return;
          if (
            (event.target as HTMLElement | null)?.closest?.("[data-popup-esc]")
          )
            return;
          event.preventDefault();
          onClose();
        }}
        {...fileDrop}
        className="flex h-full min-h-0 min-w-0 flex-col overflow-hidden bg-popover text-[14px] text-foreground"
      >
        {body}
      </section>
    );

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent
        showCloseButton={false}
        onCloseAutoFocus={onCloseAutoFocus}
        aria-describedby={undefined}
        // An inline editor closes itself on Escape; the popup stays open.
        onEscapeKeyDown={(event) => {
          if (
            (event.target as HTMLElement | null)?.closest?.("[data-popup-esc]")
          )
            event.preventDefault();
        }}
        {...fileDrop}
        overlayClassName="bg-black/40 backdrop-blur-none"
        className={cn(
          // Full screen on a phone: no gap above, no rounded top, the status bar inset as padding.
          "fixed top-0 left-0 flex h-dvh max-h-none w-screen max-w-none translate-x-0 translate-y-0 flex-col gap-0 overflow-hidden rounded-none bg-popover p-0 pt-(--safe-top) text-[14px] text-foreground ring-0",
          "md:top-1/2 md:left-1/2 md:h-[calc(100dvh-128px)] md:w-[1120px] md:max-w-[calc(100vw-48px)] md:-translate-x-1/2 md:-translate-y-1/2 md:rounded-[16px] md:pt-0 md:shadow-popover",
          "sm:max-w-none",
          // A calmer entrance than the base 100 ms: the card is heavy to draw, and a longer ease hides its first frames.
          "duration-200 ease-out motion-reduce:animate-none",
        )}
      >
        <DialogTitle className="sr-only">{label}</DialogTitle>
        {body}
      </DialogContent>
    </Dialog>
  );
}

/**
 * The optional sections of the left column. In create mode on a phone a section
 * that holds nothing yet stays out of sight: the quick "Add" menu is the one
 * add control until the person adds something (Kanban-CardPopup-M-Create).
 */
function CreateOptionalSections() {
  const { mode, card, data, addedFieldIds } = useCardPopup();
  // Each check runs only in create mode: an open card always shows every section.
  const hidden = (filled: () => boolean) =>
    mode === "create" && !filled() && "max-md:hidden";
  return (
    <>
      <div className={cn(hidden(() => Boolean(card.descriptionMd?.trim())))}>
        <DescriptionSection />
      </div>
      <div className={cn(hidden(() => addedFieldIds.length > 0))}>
        <FieldsSection />
      </div>
      <div className={cn(hidden(() => card.checklists.length > 0))}>
        <ChecklistsSection />
      </div>
      <div className={cn(hidden(() => card.files.length > 0))}>
        <AttachmentsSection />
      </div>
      <div className={cn(hidden(() => (data.links ?? []).length > 0))}>
        <LinksSection />
      </div>
    </>
  );
}
