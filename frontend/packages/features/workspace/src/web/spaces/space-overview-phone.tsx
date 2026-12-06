import type { ReactNode } from "react";
import { cn } from "@notrelix/ui-web";
import type { WorkspaceDestination } from "../../core/model/navigation";
import { formatCopy, type ShellNavigation } from "../shell/shell-models";
import { ShellLink } from "../shell/shell-link";
import { AvatarStack, FOCUS, Glyph, SpaceAvatar } from "./space-page-parts";
import {
  spaceWhenLabel,
  type SpaceAttentionRowView,
  type SpaceBoardRowView,
  type SpaceWorkloadRowView,
} from "./space-page-models";
import type { WorkspaceSpacesCopy } from "./workspace-spaces.copy";

/**
 * The overview of a Space on a phone (Mobile `Space-Overview`): "Needs attention" as rows with a count and a
 * chevron, the running Boards as cards (name, line, progress, overdue, people), then the open work by person.
 * The same views the desktop column and aside read; only the arrangement differs.
 */
const CARD =
  "mx-4 overflow-hidden rounded-[16px] border border-line bg-popover dark:bg-card";
const HEAD =
  "flex items-center justify-between px-4 pt-5 pb-2 text-(length:--type-scale-13) leading-[18px] font-semibold text-muted-foreground";
const RULE =
  "relative not-last:after:absolute not-last:after:right-0 not-last:after:bottom-0 not-last:after:left-4 not-last:after:h-px not-last:after:bg-line";
const TONE = {
  over: "text-danger-text",
  warn: "text-warning-text",
  mute: "text-foreground",
} as const;

function Chevron() {
  return (
    <Glyph
      name="chevronRight"
      className="size-[18px] shrink-0 text-meta-foreground"
    />
  );
}

export function PhoneAttention({
  title,
  rows,
}: {
  title: string;
  rows: readonly SpaceAttentionRowView[];
}) {
  if (rows.length === 0) return null;
  return (
    <section aria-label={title}>
      <h2 className={HEAD}>{title}</h2>
      <div className={CARD}>
        {rows.map((row) => (
          <a
            key={row.id}
            href={row.href ?? undefined}
            aria-disabled={row.href ? undefined : true}
            className={cn(
              "flex min-h-[52px] items-center gap-3 px-4 text-base leading-[22px]",
              RULE,
              FOCUS,
            )}
          >
            <span className="min-w-0 flex-1">{row.label}</span>
            <span className={cn("font-semibold", TONE[row.tone])}>
              {row.count}
            </span>
            <Chevron />
          </a>
        ))}
      </div>
    </section>
  );
}

function BoardCard({
  row,
  navigation,
  copy,
  now,
}: {
  row: SpaceBoardRowView;
  navigation: ShellNavigation;
  copy: WorkspaceSpacesCopy;
  now: number;
}) {
  const o = copy.overview;
  const line = row.meta
    ? row.meta
    : row.isPrivate
      ? row.addedCount === null
        ? o.privateLineNoCount
        : formatCopy(o.privateLine, { count: row.addedCount })
      : null;
  const p = row.progress;
  const pct =
    p && p.kind !== "text" && p.total > 0 ? (p.done / p.total) * 100 : 0;
  return (
    <ShellLink
      data-f="br"
      destination={{ section: "board", boardId: row.id }}
      navigation={navigation}
      className={cn(
        "block px-4 py-3.5",
        RULE,
        FOCUS,
        "focus-visible:ring-inset",
      )}
    >
      <div className="flex items-center gap-2">
        <b className="min-w-0 flex-1 truncate text-base leading-[22px] font-semibold">
          {row.name}
        </b>
        <Chevron />
      </div>
      {line ? (
        <div className="truncate text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
          {line}
        </div>
      ) : null}
      {p ? (
        <div className="mt-2.5 flex items-center gap-2.5">
          {p.kind === "text" ? (
            <span className="text-(length:--type-scale-13) leading-[18px] text-foreground">
              {p.text}
            </span>
          ) : (
            <>
              <span className="h-1.5 flex-1 overflow-hidden rounded-[3px] bg-state-hover">
                <span
                  className="block h-full rounded-[3px] bg-primary"
                  style={{ width: `${Math.round(pct)}%` }}
                />
              </span>
              <span className="min-w-[76px] text-right text-(length:--type-scale-13) leading-[18px] text-muted-foreground tabular-nums">
                {p.done}/{p.total}
              </span>
            </>
          )}
        </div>
      ) : null}
      <div className="mt-2.5 flex items-center gap-2">
        {row.attention ? (
          <span
            className={cn(
              "text-(length:--type-scale-13) leading-[18px] font-semibold",
              TONE[
                row.attention.tone === "ok"
                  ? "mute"
                  : row.attention.tone === "warn"
                    ? "warn"
                    : "over"
              ],
            )}
          >
            {row.attention.text}
          </span>
        ) : null}
        <span className="ml-auto flex">
          {row.people ? (
            <AvatarStack
              dataF="bstack"
              people={row.people}
              ringClass="ring-2 ring-popover dark:ring-card"
              avatarClass="size-7 text-avatar-sm"
            />
          ) : null}
        </span>
        <span className="ml-2 text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
          {spaceWhenLabel(copy, row.updatedAt, now)}
        </span>
      </div>
    </ShellLink>
  );
}

export function PhoneBoards({
  copy,
  navigation,
  now,
  rows,
  total,
  libraryHref,
  note,
}: {
  copy: WorkspaceSpacesCopy;
  navigation: ShellNavigation;
  now: number;
  rows: readonly SpaceBoardRowView[];
  total: number;
  libraryHref: WorkspaceDestination | null;
  note: string | null;
}) {
  const o = copy.overview;
  return (
    <section aria-labelledby="space-h-boards">
      <div className={HEAD}>
        <h2 id="space-h-boards">{o.boards}</h2>
        {libraryHref && rows.length > 0 ? (
          <ShellLink
            destination={libraryHref}
            navigation={navigation}
            className={cn(
              "inline-flex h-11 items-center text-sm font-medium text-link",
              FOCUS,
            )}
          >
            {formatCopy(o.boardsAll, { count: total })}
          </ShellLink>
        ) : null}
      </div>
      {rows.length === 0 ? (
        <p className="m-0 mx-4 rounded-[16px] border border-dashed border-line px-4 py-4 text-sm text-muted-foreground">
          {o.boardsEmpty}
        </p>
      ) : (
        <div className={CARD}>
          {rows.map((row) => (
            <BoardCard
              key={row.id}
              row={row}
              navigation={navigation}
              copy={copy}
              now={now}
            />
          ))}
        </div>
      )}
      {note ? (
        <p className="m-0 px-8 pt-2 text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
          {note}
        </p>
      ) : null}
    </section>
  );
}

export function PhoneWorkload({
  copy,
  rows,
}: {
  copy: WorkspaceSpacesCopy;
  rows: readonly SpaceWorkloadRowView[];
}): ReactNode {
  const a = copy.aside;
  if (rows.length === 0) return null;
  return (
    <section aria-label={a.workload}>
      <h2 className={HEAD}>{a.workload}</h2>
      <div className={cn(CARD, "py-1.5")}>
        {rows.map((row) => (
          <div
            key={row.id}
            className="flex min-h-[52px] items-center gap-3 px-4 py-1.5"
          >
            <SpaceAvatar person={row.person} className="size-8 text-mark-xs" />
            <div className="min-w-0 flex-1">
              <div className="truncate text-(length:--type-scale-15) leading-5 font-medium">
                {row.person.name}
              </div>
              <div className="mt-1.5 flex h-1.5 overflow-hidden rounded-[3px] bg-state-hover">
                <span
                  className="bg-primary"
                  style={{ width: `${row.activePct}%` }}
                />
                {row.overdue > 0 ? (
                  <span
                    className="bg-danger-text"
                    style={{ width: `${row.overduePct}%` }}
                  />
                ) : null}
              </div>
            </div>
            <span
              className={cn(
                "text-(length:--type-scale-13) leading-[18px] whitespace-nowrap",
                row.overdue > 0
                  ? "font-semibold text-danger-text"
                  : "text-muted-foreground",
              )}
            >
              {row.overdue > 0
                ? formatCopy(a.workloadOverdue, {
                    count: row.active,
                    overdue: row.overdue,
                  })
                : formatCopy(a.workloadCount, { count: row.active })}
            </span>
          </div>
        ))}
        <p className="m-0 px-4 pt-1.5 pb-2 text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
          {a.legendNote}
        </p>
      </div>
    </section>
  );
}
