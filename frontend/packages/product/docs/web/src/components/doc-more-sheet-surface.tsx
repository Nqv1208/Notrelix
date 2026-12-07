import { useId, useRef, useState, type ReactNode } from "react";
import { X } from "lucide-react";
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetTitle,
  SheetTrigger,
} from "@notrelix/ui-web";
import type { DocPageCopy } from "./doc-page.copy";
import type { DocPageCallbacks } from "./doc-page-models";

export interface DocMoreSheetProps {
  readonly copy: DocPageCopy;
  /** The header's More button; the sheet opens from it and gives focus back to it. */
  readonly trigger: ReactNode;
  /** Absent: Share stays disabled with the stated reason. */
  readonly canShare?: boolean;
  /** A host action (Discuss); it renders nothing when it has nothing to show. */
  readonly headerAction?: ReactNode;
  /** The document menu bar (File is the page's own sheet): Edit, View, Insert, Format, Tools. */
  readonly menus?: ReactNode;
  readonly callbacks?: DocPageCallbacks;
}

function Row({
  label,
  reason,
  popup,
  pressed,
  disabled = false,
  onSelect,
}: {
  readonly label: string;
  /** Why the row is disabled, shown under its label. */
  readonly reason?: string;
  readonly popup?: "dialog";
  readonly pressed?: boolean;
  readonly disabled?: boolean;
  readonly onSelect?: () => void;
}) {
  const reasonId = useId();
  return (
    <button
      type="button"
      aria-haspopup={popup}
      aria-pressed={pressed}
      aria-disabled={disabled || undefined}
      aria-describedby={disabled && reason ? reasonId : undefined}
      onClick={disabled ? undefined : onSelect}
      className="flex min-h-11 w-full flex-col items-start justify-center rounded-[8px] border-0 bg-transparent px-3 py-1 text-left text-nav leading-[1.45] text-foreground outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring aria-disabled:cursor-default aria-disabled:text-meta-foreground aria-disabled:hover:bg-transparent"
    >
      {label}
      {disabled && reason ? (
        <span
          id={reasonId}
          className="text-crumb leading-[1.45] font-normal text-meta-foreground"
        >
          {reason}
        </span>
      ) : null}
    </button>
  );
}

/**
 * The phone More sheet (Final-Docs-2-320, decision 75): Share, Approve, Contents and History as 44 px rows in a bottom
 * sheet under 85 percent of the screen. Escape or Close dismisses it and focus returns to the More button; a row
 * hands focus to the surface it opens instead.
 */
export function DocMoreSheet({
  copy,
  trigger,
  canShare = false,
  headerAction,
  menus,
  callbacks,
}: DocMoreSheetProps) {
  const h = copy.header;
  const [open, setOpen] = useState(false);
  // A row's action runs once the sheet has let go of the focus, so the surface it opens can take it.
  const pending = useRef<(() => void) | null>(null);
  const choose = (run?: () => void) => () => {
    pending.current = run ?? (() => undefined);
    setOpen(false);
  };

  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>{trigger}</SheetTrigger>
      <SheetContent
        side="bottom"
        showCloseButton={false}
        onCloseAutoFocus={(event) => {
          const run = pending.current;
          if (!run) return;
          pending.current = null;
          event.preventDefault();
          run();
        }}
        className="max-h-[85dvh] gap-0 overflow-y-auto rounded-t-[16px] border-border bg-doc-panel p-0 pb-[env(safe-area-inset-bottom)]"
      >
        <div
          aria-hidden="true"
          className="mx-auto mt-1.5 mb-0.5 h-[5px] w-9 shrink-0 rounded-[3px] bg-line-strong"
        />
        <div className="flex min-h-13 shrink-0 items-center gap-2 pr-2 pl-5">
          <SheetTitle className="m-0 flex-1 text-[17px] leading-[1.45] font-semibold text-foreground">
            {h.moreSheet}
          </SheetTitle>
          <SheetDescription className="sr-only">{h.more}</SheetDescription>
          <SheetClose asChild>
            <button
              type="button"
              aria-label={h.moreSheetClose}
              className="grid size-11 shrink-0 place-items-center rounded-[10px] border-0 bg-transparent text-meta-foreground outline-none hover:bg-state-hover hover:text-foreground focus-visible:ring-2 focus-visible:ring-focus-ring"
            >
              <X aria-hidden="true" className="size-5 stroke-[1.8]" />
            </button>
          </SheetClose>
        </div>
        <div className="flex flex-col px-2 pb-3">
          {menus ? (
            <div className="mb-1 flex flex-col gap-0.5">{menus}</div>
          ) : null}
          {callbacks?.onPrint ? (
            <Row
              label={copy.toolbar.print}
              onSelect={choose(callbacks.onPrint)}
            />
          ) : null}
          <Row
            label={h.share}
            popup="dialog"
            disabled={!canShare}
            reason={h.shareUnavailable}
            onSelect={choose(callbacks?.onOpenShare)}
          />
          <Row label={h.approve} disabled reason={h.approveUnavailable} />
          {callbacks?.onPanelOpenChange && callbacks.onPanelTab ? (
            <Row
              label={h.contents}
              onSelect={choose(() => {
                callbacks.onPanelOpenChange?.(true);
                callbacks.onPanelTab?.("toc");
              })}
            />
          ) : null}
          {callbacks?.onPanelOpenChange && callbacks.onPanelTab ? (
            <Row
              label={copy.panel.activity}
              onSelect={choose(() => {
                callbacks.onPanelOpenChange?.(true);
                callbacks.onPanelTab?.("activity");
              })}
            />
          ) : null}
          {callbacks?.onOpenVersions ? (
            <Row
              label={h.history}
              onSelect={choose(callbacks.onOpenVersions)}
            />
          ) : null}
          {callbacks?.onToggleFollow ? (
            <Row
              label={callbacks.following ? h.following : h.follow}
              pressed={callbacks.following === true}
              onSelect={choose(callbacks.onToggleFollow)}
            />
          ) : null}
          {callbacks?.onNewSubpage ? (
            <Row
              label={callbacks.subpagePending ? h.addingSubpage : h.addSubpage}
              disabled={callbacks.subpagePending}
              onSelect={choose(callbacks.onNewSubpage)}
            />
          ) : null}
          <div className="px-3 empty:hidden">{headerAction}</div>
        </div>
      </SheetContent>
    </Sheet>
  );
}
