import { useState } from "react";
import { Popover, PopoverContent, PopoverTrigger, cn } from "@notrelix/ui-web";
import type { DocPageCopy } from "./doc-page.copy";
import type { DocIconOutcome, DocPageCallbacks } from "./doc-page-models";

/** The icon a page has until one is chosen (the producer's `Page.DefaultIcon`); it reads as "no icon". */
export const DEFAULT_PAGE_ICON = "📄";

/**
 * The icon the page head draws, or null. The default 📄 and named icon tokens
 * (`FileText`, `Folder`: what the tree and breadcrumb draw as a glyph) read as
 * no icon, so the head keeps the drawn Final-Docs-2 layout; only an emoji the
 * picker set takes the row above the title.
 */
export function customPageIcon(icon: string | null | undefined): string | null {
  if (!icon || icon === DEFAULT_PAGE_ICON) return null;
  return /\p{Extended_Pictographic}/u.test(icon) ? icon : null;
}

// shortcut: a small fixed set (the chat emoji data belongs to another package and cannot be imported here), no search; add a search box when the set grows past one screen.
const PAGE_ICONS = [
  "📝",
  "📋",
  "📌",
  "📎",
  "📚",
  "📖",
  "📓",
  "🗂️",
  "📁",
  "📊",
  "📈",
  "📅",
  "🗓️",
  "✅",
  "☑️",
  "⭐",
  "🔥",
  "💡",
  "🎯",
  "🚀",
  "🧭",
  "🛠️",
  "⚙️",
  "🔒",
  "🔑",
  "💬",
  "📣",
  "🎨",
  "🧪",
  "🏠",
  "🌱",
  "🌍",
  "❤️",
  "🎉",
  "🧠",
  "👥",
  "💼",
  "💰",
  "🧾",
  "🔍",
] as const;

const ADD =
  "inline-flex h-7 items-center rounded-[6px] border-0 bg-transparent px-2 text-crumb leading-[1.45] font-medium text-meta-foreground opacity-0 outline-none group-hover/page:opacity-100 hover:bg-state-hover hover:text-foreground focus-visible:opacity-100 focus-visible:ring-2 focus-visible:ring-focus-ring data-[state=open]:opacity-100 [@media(hover:none)]:opacity-100";

export interface DocPageIconSurfaceProps {
  readonly copy: DocPageCopy;
  readonly icon: string | null | undefined;
  readonly callbacks?: DocPageCallbacks;
}

/**
 * The page icon above the title. An Editor opens a picker from it (or from "Add icon" while the page has none,
 * shown on hover or focus); everyone else only sees the icon. A write that fails keeps the picker open and says why.
 */
export function DocPageIconSurface({
  copy,
  icon,
  callbacks,
}: DocPageIconSurfaceProps) {
  const c = copy.icon;
  const [open, setOpen] = useState(false);
  const [pending, setPending] = useState(false);
  const [outcome, setOutcome] = useState<DocIconOutcome | null>(null);
  const onChange = callbacks?.onIconChange;
  const shown = customPageIcon(icon);
  const offline = callbacks?.offline === true;

  if (!onChange) {
    return shown ? (
      <span
        role="img"
        aria-label={c.shown}
        className="mb-2 block text-[56px] leading-none"
      >
        {shown}
      </span>
    ) : null;
  }

  const choose = async (next: string | null) => {
    if (pending || offline) return;
    setPending(true);
    setOutcome(null);
    const result = await onChange(next);
    setPending(false);
    if (result === "saved") setOpen(false);
    else setOutcome(result);
  };
  const message = offline
    ? c.offline
    : outcome && outcome !== "saved"
      ? c[outcome]
      : null;

  return (
    <Popover
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        if (!next) setOutcome(null);
      }}
    >
      <PopoverTrigger asChild>
        {shown ? (
          <button
            type="button"
            aria-label={c.change}
            className="mb-2 block rounded-[10px] border-0 bg-transparent p-0 text-[56px] leading-none outline-none hover:bg-state-hover focus-visible:ring-2 focus-visible:ring-focus-ring"
          >
            <span aria-hidden="true">{shown}</span>
          </button>
        ) : (
          <button type="button" className={cn(ADD, "absolute -top-8 left-0")}>
            {c.add}
          </button>
        )}
      </PopoverTrigger>
      <PopoverContent
        align="start"
        aria-label={c.pickerLabel}
        className="flex w-[300px] flex-col gap-2 p-2"
      >
        <div
          role="group"
          aria-label={c.pickerLabel}
          className="grid grid-cols-8 gap-0.5"
        >
          {PAGE_ICONS.map((emoji) => (
            <button
              key={emoji}
              type="button"
              disabled={pending || offline}
              aria-label={emoji}
              aria-pressed={emoji === shown}
              onClick={() => void choose(emoji)}
              className={cn(
                "grid size-8 place-items-center rounded-md border-0 text-lg outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring disabled:cursor-default disabled:opacity-60",
                emoji === shown ? "bg-state-selected" : "bg-transparent",
              )}
            >
              {emoji}
            </button>
          ))}
        </div>
        {pending ? (
          <p role="status" className="m-0 text-crumb text-meta-foreground">
            {c.saving}
          </p>
        ) : null}
        {message ? (
          <p
            role="alert"
            className="m-0 text-crumb leading-[1.5] font-semibold text-danger-text"
          >
            {message}
          </p>
        ) : null}
        {shown ? (
          <button
            type="button"
            disabled={pending || offline}
            onClick={() => void choose(null)}
            className="h-8 self-start rounded-[6px] border-0 bg-transparent px-2 text-crumb font-medium text-meta-foreground outline-none hover:bg-state-hover hover:text-foreground focus-visible:ring-2 focus-visible:ring-focus-ring disabled:cursor-default disabled:opacity-60"
          >
            {c.remove}
          </button>
        ) : null}
      </PopoverContent>
    </Popover>
  );
}
