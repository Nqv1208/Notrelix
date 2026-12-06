import * as React from "react";
import { X } from "lucide-react";
import {
  Button,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogClose,
  DialogTitle,
  Kbd,
  useIsMobile,
} from "@notrelix/ui-web";
import type { WorkspaceShellCopy } from "./workspace-shell.copy";

export interface WorkspaceShortcutSheetSurfaceProps {
  readonly copy: WorkspaceShellCopy;
  readonly open: boolean;
  readonly onOpenChange: (open: boolean) => void;
  /** Platform label of the palette chord, e.g. "⌘K" or "Ctrl K". */
  readonly commandShortcut: string;
}

interface ShortcutRow {
  readonly id: string;
  readonly label: string;
  /** Each inner array is one chord; several chords form a sequence. */
  readonly sequence: readonly string[];
}

function ShortcutKeys({
  sequence,
  then,
}: {
  sequence: readonly string[];
  then: string;
}) {
  return (
    <span className="inline-flex items-center gap-1">
      {sequence.map((key, index) => (
        <React.Fragment key={`${key}-${index}`}>
          {index > 0 ? (
            <span className="px-0.5 text-metadata text-muted-foreground">
              {then}
            </span>
          ) : null}
          <Kbd className="max-md:h-7 max-md:min-w-7 max-md:rounded-md max-md:px-2 max-md:whitespace-nowrap">
            {key}
          </Kbd>
        </React.Fragment>
      ))}
    </span>
  );
}

/** Discoverable list of the shell keyboard shortcuts (WX-SHELL-005). */
export function WorkspaceShortcutSheetSurface({
  copy,
  open,
  onOpenChange,
  commandShortcut,
}: WorkspaceShortcutSheetSurfaceProps) {
  const phone = useIsMobile();
  const groups: { id: string; title: string; rows: ShortcutRow[] }[] = [
    {
      id: "navigation",
      title: copy.shortcuts.navigation,
      rows: [
        { id: "home", label: copy.shortcuts.goHome, sequence: ["G", "H"] },
        { id: "my-work", label: copy.shortcuts.goMyWork, sequence: ["G", "M"] },
        { id: "inbox", label: copy.shortcuts.goInbox, sequence: ["G", "I"] },
      ],
    },
    {
      id: "boards",
      title: copy.shortcuts.boards,
      rows: [
        { id: "add-item", label: copy.shortcuts.addItem, sequence: ["C"] },
        { id: "quick-add", label: copy.shortcuts.quickAdd, sequence: ["N"] },
        {
          id: "move-card",
          label: copy.shortcuts.moveCard,
          sequence: ["Alt →"],
        },
        { id: "assign-me", label: copy.shortcuts.assignMe, sequence: ["A"] },
        { id: "set-due", label: copy.shortcuts.setDue, sequence: ["D"] },
      ],
    },
    {
      id: "general",
      title: copy.shortcuts.general,
      rows: [
        {
          id: "palette",
          label: copy.shortcuts.openPalette,
          sequence: [commandShortcut],
        },
        {
          id: "shortcuts",
          label: copy.shortcuts.showShortcuts,
          sequence: ["?"],
        },
      ],
    },
  ];

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      {/* Phone: the Mobile canvas Shortcuts-Sheet, a bottom sheet 6 px under the status inset whose list
          scrolls while the title and Close stay put. */}
      <DialogContent
        showCloseButton={false}
        className="gap-5 sm:max-w-md max-md:top-[calc(var(--safe-top)+6px)] max-md:bottom-0 max-md:left-0 max-md:h-[calc(100dvh-var(--safe-top)-6px)] max-md:max-h-none max-md:w-full max-md:max-w-none max-md:translate-x-0 max-md:translate-y-0 max-md:gap-0 max-md:rounded-b-none max-md:rounded-t-[22px] max-md:p-0 max-md:pb-[var(--safe-bottom)]"
      >
        <span
          aria-hidden="true"
          className="mx-auto mt-2 hidden h-[5px] w-9 shrink-0 rounded-full bg-border max-md:block"
        />
        <DialogHeader className="max-md:contents">
          <div className="contents max-md:sticky max-md:top-0 max-md:z-10 max-md:flex max-md:min-h-13 max-md:items-center max-md:justify-between max-md:bg-background max-md:py-1 max-md:pr-2 max-md:pl-5">
            <DialogTitle className="text-section-heading max-md:text-xl max-md:leading-[26px] max-md:font-bold">
              {copy.shortcuts.title}
            </DialogTitle>
            {phone ? (
              <DialogClose asChild>
                <button
                  type="button"
                  aria-label={copy.shortcuts.close}
                  className="flex size-11 items-center justify-center rounded-full text-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                >
                  <X aria-hidden="true" className="size-6" />
                </button>
              </DialogClose>
            ) : null}
          </div>
          <DialogDescription className="text-body text-muted-foreground max-md:px-5 max-md:pb-1 max-md:text-base max-md:leading-[21px]">
            {copy.shortcuts.description}
          </DialogDescription>
        </DialogHeader>
        {groups.map((group) => (
          <section
            key={group.id}
            aria-labelledby={`shortcut-group-${group.id}`}
          >
            <h3
              id={`shortcut-group-${group.id}`}
              className="mb-1 text-metadata font-medium text-muted-foreground max-md:mb-0 max-md:px-4 max-md:pt-4 max-md:pb-1.5 max-md:leading-[18px]"
            >
              {group.title}
            </h3>
            <dl className="divide-y divide-border max-md:divide-y-0">
              {group.rows.map((row) => (
                <div
                  key={row.id}
                  className="relative flex items-center justify-between gap-4 py-2 max-md:min-h-13 max-md:px-4 max-md:py-1.5 max-md:not-last:after:absolute max-md:not-last:after:right-0 max-md:not-last:after:bottom-0 max-md:not-last:after:left-4 max-md:not-last:after:h-px max-md:not-last:after:bg-border"
                >
                  <dt className="text-body text-foreground max-md:text-base max-md:leading-[21px]">
                    {row.label}
                  </dt>
                  <dd>
                    <ShortcutKeys
                      sequence={row.sequence}
                      then={copy.shortcuts.then}
                    />
                  </dd>
                </div>
              ))}
            </dl>
          </section>
        ))}
        {phone ? null : (
          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)}>
              {copy.shortcuts.close}
            </Button>
          </DialogFooter>
        )}
      </DialogContent>
    </Dialog>
  );
}
