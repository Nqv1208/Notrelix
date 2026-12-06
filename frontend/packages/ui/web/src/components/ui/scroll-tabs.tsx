import * as React from "react";

import { cn } from "../../lib/cn";

export interface ScrollTabItem {
  readonly id: string;
  readonly label: React.ReactNode;
  /** Shown glued to the label ("Mentions 3"); never wraps away from it. */
  readonly count?: number | null;
  readonly disabled?: boolean;
  /** The id of the panel this tab controls. */
  readonly controls?: string;
}

export interface ScrollTabsProps extends Omit<
  React.ComponentProps<"div">,
  "onChange" | "role"
> {
  readonly items: readonly ScrollTabItem[];
  readonly value: string;
  readonly onValueChange: (id: string) => void;
}

/**
 * A tab set that never wraps: one row, 44 px tall tabs, scrolling sideways with a short fade at an edge that
 * has more behind it. The selected tab is scrolled into view when it changes. Left and Right (and Home and
 * End) move between tabs; the arrow keys select, as a tablist does.
 */
export function ScrollTabs({
  items,
  value,
  onValueChange,
  className,
  ...props
}: ScrollTabsProps) {
  const listRef = React.useRef<HTMLDivElement>(null);
  const [edges, setEdges] = React.useState({ start: false, end: false });

  const measure = React.useCallback(() => {
    const list = listRef.current;
    if (!list) return;
    const start = list.scrollLeft > 1;
    const end = list.scrollLeft + list.clientWidth < list.scrollWidth - 1;
    setEdges((now) =>
      now.start === start && now.end === end ? now : { start, end },
    );
  }, []);

  React.useLayoutEffect(() => {
    measure();
    const list = listRef.current;
    if (!list || typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(measure);
    observer.observe(list);
    return () => observer.disconnect();
  }, [measure, items]);

  React.useEffect(() => {
    const active = listRef.current?.querySelector<HTMLElement>(
      '[role="tab"][aria-selected="true"]',
    );
    // jsdom has no scrollIntoView.
    active?.scrollIntoView?.({ inline: "center", block: "nearest" });
  }, [value]);

  const onKeyDown = (event: React.KeyboardEvent<HTMLDivElement>) => {
    const enabled = items.filter((item) => !item.disabled);
    const at = enabled.findIndex((item) => item.id === value);
    let next: number | null = null;
    if (event.key === "ArrowRight") next = (at + 1) % enabled.length;
    else if (event.key === "ArrowLeft")
      next = (at - 1 + enabled.length) % enabled.length;
    else if (event.key === "Home") next = 0;
    else if (event.key === "End") next = enabled.length - 1;
    if (next === null || enabled.length === 0) return;
    event.preventDefault();
    const target = enabled[next]!;
    onValueChange(target.id);
    requestAnimationFrame(() =>
      listRef.current
        ?.querySelector<HTMLElement>(`[data-tab-id="${CSS.escape(target.id)}"]`)
        ?.focus(),
    );
  };

  const fade = (edge: string) => `transparent 0, black ${edge}`;
  const mask =
    edges.start || edges.end
      ? `linear-gradient(to right, ${edges.start ? fade("8px") : "black 0"}, ${
          edges.end ? "black calc(100% - 8px), transparent 100%" : "black 100%"
        })`
      : undefined;

  return (
    <div
      ref={listRef}
      role="tablist"
      data-slot="scroll-tabs"
      onKeyDown={onKeyDown}
      onScroll={measure}
      style={{ maskImage: mask, WebkitMaskImage: mask }}
      className={cn(
        "flex w-full flex-nowrap items-stretch gap-1 overflow-x-auto overscroll-x-contain [scrollbar-width:none] [&::-webkit-scrollbar]:hidden",
        className,
      )}
      {...props}
    >
      {items.map((item) => {
        const selected = item.id === value;
        return (
          <button
            key={item.id}
            type="button"
            role="tab"
            data-tab-id={item.id}
            aria-selected={selected}
            aria-controls={item.controls}
            tabIndex={selected ? 0 : -1}
            disabled={item.disabled}
            onClick={() => onValueChange(item.id)}
            className={cn(
              "inline-flex min-h-touch shrink-0 items-center gap-1.5 whitespace-nowrap rounded-lg px-3 text-nav font-medium text-muted-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring disabled:opacity-50",
              selected && "bg-state-selected font-semibold text-foreground",
            )}
          >
            <span>{item.label}</span>
            {item.count === undefined || item.count === null ? null : (
              <span className="text-meta-foreground tabular-nums">
                {item.count}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}
