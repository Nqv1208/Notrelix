import { useMemo, useState, type ReactNode } from "react";
import {
  Check,
  ChevronDown,
  ChevronLeft,
  CircleAlert,
  History,
  RefreshCw,
} from "lucide-react";
import type {
  CompareRow,
  ComparedSide,
  VersionComparison,
  WordPart,
} from "@notrelix/docs-core";
import { cn } from "@notrelix/ui-web";
import { fillDocCopy, type DocPageCopy } from "./doc-page.copy";
import type { DocVersionView } from "./doc-page-models";

/**
 * two history entries side by side, read only. The older entry is
 * on the left; added, removed and changed blocks carry a word as well as a
 * colour, and the words that changed inside a block are struck or marked.
 * On a phone the two columns become one list.
 */
export interface DocVersionCompareSurfaceProps {
  readonly copy: DocPageCopy;
  readonly older: DocVersionView;
  readonly newer: DocVersionView;
  readonly status: "loading" | "error" | "ready";
  /** The entry that could not be read, for the error text. */
  readonly failedNumber?: number;
  readonly comparison: VersionComparison | null;
  readonly changesOnly: boolean;
  readonly onChangesOnlyChange: (value: boolean) => void;
  readonly onClose: () => void;
  readonly onRetry: () => void;
  /** How a task the text mentions reads ("ERP-144 Kiểm thử…"); the token stays otherwise. */
  readonly taskLabel?: (taskId: string) => string;
}

const TASK_TOKEN = /\[\[task:([^[\]\s]+)\]\]/g;

/** What one side needs besides its text: how tasks read and its list numbers. */
interface Reading {
  readonly copy: DocPageCopy;
  readonly task: (text: string) => string;
  readonly numbers: ReadonlyMap<ComparedSide, number>;
}

/**
 * The numbers numbered list blocks show on each side: a run at one depth
 * counts from 1, and anything else at that depth or above ends it.
 */
export function listNumbers(
  sides: readonly ComparedSide[],
): Map<ComparedSide, number> {
  const out = new Map<ComparedSide, number>();
  const counters: number[] = [];
  for (const side of sides) {
    counters.length = Math.min(counters.length, side.depth + 1);
    if (side.type === "numbered_list") {
      const next = (counters[side.depth] ?? 0) + 1;
      counters[side.depth] = next;
      out.set(side, next);
    } else counters[side.depth] = 0;
  }
  return out;
}

const BUTTON =
  "relative inline-flex h-8 shrink-0 cursor-pointer items-center gap-1.5 whitespace-nowrap rounded-[7px] border border-line-strong bg-doc-panel px-3 text-compact leading-[1.45] font-medium text-foreground outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring max-sm:after:absolute max-sm:after:-inset-1.5 max-sm:after:content-['']";

const TAG =
  "inline-flex h-5 items-center whitespace-nowrap rounded-[5px] px-[7px] text-mark-md font-semibold";

const TAG_TONE = {
  added: "bg-success-subtle text-success-text",
  removed: "bg-danger-subtle text-danger-text",
  changed: "bg-warning-subtle text-warning-text",
} as const;

const ROW_TONE = {
  added: "bg-success-subtle before:bg-success-text",
  removed: "bg-danger-subtle before:bg-danger-text",
  changed: "bg-warning-subtle before:bg-warning-text",
} as const;

type Mark = keyof typeof ROW_TONE;

/** A run of unchanged rows folded away, or one row. */
type Shown =
  | { readonly kind: "row"; readonly row: CompareRow; readonly index: number }
  | { readonly kind: "fold"; readonly start: number; readonly count: number };

/** The rows to draw: every row, or with "changes only" each run of unchanged rows folded. */
export function shownCompareRows(
  rows: readonly CompareRow[],
  changesOnly: boolean,
  opened: ReadonlySet<number>,
): Shown[] {
  if (!changesOnly)
    return rows.map((row, index) => ({ kind: "row", row, index }));
  const out: Shown[] = [];
  let index = 0;
  while (index < rows.length) {
    if (rows[index]!.kind !== "same") {
      out.push({ kind: "row", row: rows[index]!, index });
      index += 1;
      continue;
    }
    const start = index;
    while (index < rows.length && rows[index]!.kind === "same") index += 1;
    if (opened.has(start))
      for (let at = start; at < index; at += 1)
        out.push({ kind: "row", row: rows[at]!, index: at });
    else out.push({ kind: "fold", start, count: index - start });
  }
  return out;
}

function Parts({
  parts,
  task,
}: {
  parts: readonly WordPart[];
  task: (text: string) => string;
}) {
  return (
    <>
      {parts.map((part, index) =>
        part.change === "removed" ? (
          <del
            key={index}
            className="rounded-[3px] bg-danger-text/15 px-0.5 text-danger-text line-through"
          >
            {task(part.text)}
          </del>
        ) : part.change === "added" ? (
          <ins
            key={index}
            className="rounded-[3px] bg-success-text/20 px-0.5 font-medium text-success-text no-underline"
          >
            {task(part.text)}
          </ins>
        ) : (
          <span key={index}>{task(part.text)}</span>
        ),
      )}
    </>
  );
}

/** The words a side shows: its text, or what the block is when it has none to show. */
function sideText(side: ComparedSide, reading: Reading): string {
  const labels = reading.copy.versions.compare.blocks;
  switch (side.type) {
    case "divider":
    case "page_reference":
    case "board_reference":
    case "table_of_contents":
    case "unsupported":
      return labels[side.type];
    case "image":
    case "video":
    case "file":
    case "table":
      return side.text
        ? `${labels[side.type]}: ${side.text}`
        : labels[side.type];
    default:
      return reading.task(side.text);
  }
}

function SideBody({
  side,
  reading,
  parts,
  struck,
}: {
  side: ComparedSide;
  reading: Reading;
  parts?: readonly WordPart[];
  struck?: boolean;
}) {
  const text = parts ? (
    <Parts parts={parts} task={reading.task} />
  ) : (
    sideText(side, reading)
  );
  const body = struck ? (
    <span className="line-through decoration-danger-text">{text}</span>
  ) : (
    text
  );
  if (side.type === "todo")
    return (
      <span className="flex gap-2">
        <span
          aria-hidden="true"
          className={cn(
            "mt-[5px] grid size-4 shrink-0 place-items-center rounded-[4px] border-[1.5px] border-line-strong",
            side.checked && "border-success-text bg-success-text text-white",
          )}
        >
          {side.checked ? <Check className="size-3 stroke-[3]" /> : null}
        </span>
        <span className="min-w-0">{body}</span>
      </span>
    );
  if (side.type === "bulleted_list" || side.type === "numbered_list")
    return (
      <span className="flex gap-2">
        <span
          aria-hidden="true"
          className="w-[18px] shrink-0 text-meta-foreground"
        >
          {side.type === "bulleted_list"
            ? "•"
            : `${reading.numbers.get(side) ?? 1}.`}
        </span>
        <span className="min-w-0">{body}</span>
      </span>
    );
  return <>{body}</>;
}

const TYPE_CLASS: Partial<Record<ComparedSide["type"], string>> = {
  title:
    "mt-5 text-[24px] leading-[1.3] font-[650] tracking-[-0.01em] text-foreground",
  heading_1: "mt-5 text-[22px] leading-[1.35] font-semibold text-foreground",
  heading_2:
    "mt-[18px] text-[18px] leading-[1.45] font-semibold text-foreground",
  heading_3: "mt-4 text-[16px] leading-[1.45] font-semibold text-foreground",
  code: "font-mono text-[13.5px] whitespace-pre-wrap",
  quote: "italic",
  table: "whitespace-pre-wrap",
};

function Block({
  side,
  mark,
  reading,
  parts,
  label,
  role,
}: {
  side: ComparedSide;
  mark: Mark | null;
  reading: Reading;
  parts?: readonly WordPart[];
  label?: string;
  role: "cell" | "listitem";
}) {
  return (
    <div
      role={role}
      data-compare-mark={mark ?? "same"}
      className={cn(
        "relative mt-1.5 min-w-0 rounded-[7px] py-1.5 pr-2.5 pl-3.5 text-[15px] leading-[1.65] text-doc-body",
        TYPE_CLASS[side.type],
        mark &&
          cn(
            ROW_TONE[mark],
            "before:absolute before:top-1.5 before:bottom-1.5 before:left-0 before:w-[3px] before:rounded-[2px] before:content-['']",
          ),
      )}
      style={side.depth ? { marginLeft: side.depth * 20 } : undefined}
    >
      {mark && label ? (
        <span className={cn(TAG, TAG_TONE[mark], "float-right mt-0.5 ml-2.5")}>
          {label}
        </span>
      ) : null}
      <SideBody
        side={side}
        reading={reading}
        parts={parts}
        struck={mark === "removed"}
      />
    </div>
  );
}

function Missing({ copy }: { copy: DocPageCopy }) {
  return (
    <div
      role="cell"
      className="mt-1.5 flex min-h-[30px] items-center rounded-[7px] border border-dashed border-line-strong px-3.5 py-1.5 text-metadata leading-[1.45] text-meta-foreground"
    >
      {copy.versions.compare.missing}
    </div>
  );
}

function Fold({
  count,
  copy,
  onOpen,
}: {
  count: number;
  copy: DocPageCopy;
  onOpen: () => void;
}) {
  return (
    <button
      type="button"
      aria-expanded="false"
      onClick={onOpen}
      className="col-span-full mt-1.5 flex h-8 w-full cursor-pointer items-center justify-center gap-1.5 rounded-[7px] border-0 bg-state-hover text-metadata font-medium text-muted-foreground outline-none hover:bg-state-hover-strong hover:text-foreground focus-visible:ring-2 focus-visible:ring-focus-ring"
    >
      <ChevronDown aria-hidden="true" className="size-3.5 stroke-[1.8]" />
      {fillDocCopy(copy.versions.compare.fold, { n: count })}
    </button>
  );
}

function Summary({
  comparison,
  copy,
}: {
  comparison: VersionComparison;
  copy: DocPageCopy;
}) {
  const c = copy.versions.compare;
  if (!comparison.added && !comparison.removed && !comparison.changed)
    return (
      <span className={cn(TAG, "bg-state-hover-strong text-muted-foreground")}>
        {c.noChanges}
      </span>
    );
  return (
    <>
      {comparison.added ? (
        <span className={cn(TAG, TAG_TONE.added)}>
          {fillDocCopy(c.added, { n: comparison.added })}
        </span>
      ) : null}
      {comparison.removed ? (
        <span className={cn(TAG, TAG_TONE.removed)}>
          {fillDocCopy(c.removed, { n: comparison.removed })}
        </span>
      ) : null}
      {comparison.changed ? (
        <span className={cn(TAG, TAG_TONE.changed)}>
          {fillDocCopy(c.changed, { n: comparison.changed })}
        </span>
      ) : null}
    </>
  );
}

function Switch({
  on,
  label,
  onChange,
}: {
  on: boolean;
  label: string;
  onChange: (value: boolean) => void;
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={on}
      onClick={() => onChange(!on)}
      className="relative inline-flex shrink-0 cursor-pointer items-center gap-2 rounded-[7px] border-0 bg-transparent p-0 text-compact max-md:before:absolute max-md:before:-inset-x-1 max-md:before:-inset-y-3.5 max-md:before:content-[''] whitespace-nowrap text-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
    >
      <span
        aria-hidden="true"
        className={cn(
          "relative h-[18px] w-[30px] shrink-0 rounded-full after:absolute after:top-0.5 after:size-3.5 after:rounded-full after:bg-white after:shadow-[0_1px_2px_rgba(0,0,0,0.2)] after:content-['']",
          on ? "bg-primary after:left-3.5" : "bg-line-strong after:left-0.5",
        )}
      />
      {label}
    </button>
  );
}

function Described({
  version,
  copy,
}: {
  version: DocVersionView;
  copy: DocPageCopy;
}): ReactNode {
  const c = copy.versions.compare;
  return (
    <>
      <b className="font-semibold text-foreground">
        {fillDocCopy(c.versionNo, { n: version.number })}
      </b>{" "}
      {version.name ? `“${version.name}” ` : ""}
      {version.current
        ? c.currentNote
        : fillDocCopy(c.detail, {
            author: version.author.name,
            stamp: version.stamp,
          })}
    </>
  );
}

function ColumnHead({
  version,
  copy,
}: {
  version: DocVersionView;
  copy: DocPageCopy;
}) {
  const c = copy.versions.compare;
  return (
    <div
      role="columnheader"
      className="sticky top-0 z-sticky flex min-w-0 items-center gap-2 border-b border-border bg-doc-page pt-4 pb-2.5 text-compact text-meta-foreground"
    >
      <b className="font-semibold whitespace-nowrap text-foreground">
        {fillDocCopy(c.column, { n: version.number })}
      </b>
      {version.current ? (
        <span className="inline-flex h-5 items-center rounded-[5px] bg-state-hover-strong px-[7px] text-mark-md font-semibold text-muted-foreground">
          {c.current}
        </span>
      ) : null}
      <span className="min-w-0 truncate">
        · {version.name ? `${version.name} · ` : ""}
        {version.author.name} · {version.stamp}
      </span>
    </div>
  );
}

function GridRow({ row, reading }: { row: CompareRow; reading: Reading }) {
  const c = reading.copy.versions.compare;
  return (
    <div role="row" className="contents">
      {row.kind === "same" ? (
        <>
          <Block role="cell" side={row.older} mark={null} reading={reading} />
          <Block role="cell" side={row.newer} mark={null} reading={reading} />
        </>
      ) : row.kind === "changed" ? (
        <>
          <Block
            role="cell"
            side={row.older}
            mark="changed"
            reading={reading}
            parts={row.olderParts}
            label={c.tagChanged}
          />
          <Block
            role="cell"
            side={row.newer}
            mark="changed"
            reading={reading}
            parts={row.newerParts}
            label={c.tagChanged}
          />
        </>
      ) : row.kind === "removed" ? (
        <>
          <Block
            role="cell"
            side={row.older}
            mark="removed"
            reading={reading}
            label={c.tagRemoved}
          />
          <Missing copy={reading.copy} />
        </>
      ) : (
        <>
          <Missing copy={reading.copy} />
          <Block
            role="cell"
            side={row.newer}
            mark="added"
            reading={reading}
            label={c.tagAdded}
          />
        </>
      )}
    </div>
  );
}

/** One list entry on a phone: a changed block shows its removed and added words in place. */
function PhoneRow({ row, reading }: { row: CompareRow; reading: Reading }) {
  const c = reading.copy.versions.compare;
  if (row.kind === "same")
    return (
      <Block role="listitem" side={row.newer} mark={null} reading={reading} />
    );
  if (row.kind === "changed")
    return (
      <Block
        role="listitem"
        side={row.newer}
        mark="changed"
        reading={reading}
        parts={row.inlineParts}
        label={c.tagChanged}
      />
    );
  if (row.kind === "removed")
    return (
      <Block
        role="listitem"
        side={row.older}
        mark="removed"
        reading={reading}
        label={c.tagRemoved}
      />
    );
  return (
    <Block
      role="listitem"
      side={row.newer}
      mark="added"
      reading={reading}
      label={c.tagAdded}
    />
  );
}

export function DocVersionCompareSurface({
  copy,
  older,
  newer,
  status,
  failedNumber,
  comparison,
  changesOnly,
  onChangesOnlyChange,
  onClose,
  onRetry,
  taskLabel,
}: DocVersionCompareSurfaceProps) {
  const c = copy.versions.compare;
  const reading = useMemo<Reading>(() => {
    const sides = comparison?.rows ?? [];
    const numbers = new Map([
      ...listNumbers(
        sides.flatMap((row) => (row.kind === "added" ? [] : [row.older])),
      ),
      ...listNumbers(
        sides.flatMap((row) => (row.kind === "removed" ? [] : [row.newer])),
      ),
    ]);
    return {
      copy,
      numbers,
      task: (text) =>
        taskLabel
          ? text.replace(TASK_TOKEN, (_, id: string) => taskLabel(id))
          : text,
    };
  }, [comparison, copy, taskLabel]);
  const [opened, setOpened] = useState<ReadonlySet<number>>(() => new Set());
  const open = (start: number) =>
    setOpened((current) => new Set(current).add(start));
  const ready = status === "ready" && comparison !== null;
  const same =
    ready &&
    comparison.added === 0 &&
    comparison.removed === 0 &&
    comparison.changed === 0;
  const shown = ready
    ? shownCompareRows(comparison.rows, changesOnly, opened)
    : [];
  const showSwitch = ready && !same;

  const state =
    status === "loading" || (status === "ready" && !comparison) ? (
      <p role="status" className="m-auto text-compact text-meta-foreground">
        {c.loading}
      </p>
    ) : status === "error" ? (
      <div
        role="alert"
        className="m-auto flex flex-col items-center gap-2.5 p-8 text-center text-meta-foreground"
      >
        <span className="grid size-14 place-items-center rounded-[16px] bg-danger-subtle text-danger-text">
          <CircleAlert aria-hidden="true" className="size-5 stroke-[1.8]" />
        </span>
        <b className="text-calendar-title leading-[1.45] font-semibold text-foreground">
          {c.errorTitle}
        </b>
        <p className="m-0 max-w-[44ch] text-body leading-[1.55] text-muted-foreground">
          {fillDocCopy(c.errorBody, { n: failedNumber ?? older.number })}
        </p>
        <div className="mt-1.5 flex flex-wrap justify-center gap-2">
          <button type="button" onClick={onRetry} className={BUTTON}>
            <RefreshCw aria-hidden="true" className="size-4 stroke-[1.8]" />
            {c.retry}
          </button>
          <button type="button" onClick={onClose} className={BUTTON}>
            {c.close}
          </button>
        </div>
      </div>
    ) : same ? (
      <div
        role="status"
        className="m-auto flex flex-col items-center gap-2.5 p-8 text-center text-meta-foreground"
      >
        <span className="grid size-14 place-items-center rounded-[16px] bg-success-subtle text-success-text">
          <Check aria-hidden="true" className="size-5 stroke-[1.8]" />
        </span>
        <b className="text-calendar-title leading-[1.45] font-semibold text-foreground">
          {c.sameTitle}
        </b>
        <p className="m-0 max-w-[44ch] text-body leading-[1.55] text-muted-foreground">
          {fillDocCopy(c.sameBody, { a: older.number, b: newer.number })}
        </p>
      </div>
    ) : null;

  return (
    <div
      data-version-compare=""
      className="flex min-h-0 min-w-0 flex-1 flex-col bg-doc-page"
    >
      <div
        role="status"
        className="box-border flex min-h-12 shrink-0 flex-wrap items-center gap-2.5 border-b border-border bg-doc-notice py-1.5 pr-4 pl-6 text-compact leading-[1.45] text-doc-body max-sm:hidden"
      >
        <History
          aria-hidden="true"
          className="size-4 shrink-0 stroke-[1.8] text-brand-solid"
        />
        <span className="min-w-0 flex-1">
          {c.comparing} <Described version={older} copy={copy} /> {c.with}{" "}
          <Described version={newer} copy={copy} />. {c.viewOnly}
          {ready ? (
            <span className="ml-1 inline-flex gap-1.5 align-middle">
              <Summary comparison={comparison} copy={copy} />
            </span>
          ) : null}
        </span>
        {showSwitch ? (
          <Switch
            on={changesOnly}
            label={c.changesOnly}
            onChange={onChangesOnlyChange}
          />
        ) : null}
        <button type="button" onClick={onClose} className={BUTTON}>
          {c.close}
        </button>
      </div>
      <div className="flex h-[52px] shrink-0 items-center gap-2 border-b border-border pr-2 pl-1 sm:hidden">
        <button
          type="button"
          aria-label={c.close}
          onClick={onClose}
          className="grid size-10 cursor-pointer place-items-center rounded-[8px] border-0 bg-transparent text-meta-foreground outline-none hover:bg-state-hover focus-visible:ring-2 focus-visible:ring-focus-ring"
        >
          <ChevronLeft aria-hidden="true" className="size-5 stroke-[1.8]" />
        </button>
        <span className="min-w-0 flex-1 truncate text-[15px] font-semibold">
          {c.title}
        </span>
      </div>
      <div className="flex shrink-0 flex-col gap-2 border-b border-border bg-doc-notice px-4 py-2.5 text-compact leading-[1.5] text-doc-body sm:hidden">
        <span>
          <Described version={older} copy={copy} /> {c.with}{" "}
          <Described version={newer} copy={copy} />. {c.viewOnly}
        </span>
        {showSwitch ? (
          <span className="flex flex-wrap items-center gap-1.5">
            <Summary comparison={comparison} copy={copy} />
            <span className="flex-1" />
            <Switch
              on={changesOnly}
              label={c.changesOnlyShort}
              onChange={onChangesOnlyChange}
            />
          </span>
        ) : null}
      </div>
      <div className="flex min-h-0 flex-1 overflow-auto px-6 pb-12 max-sm:px-4 max-sm:pb-8">
        {state ?? (
          <>
            <div
              role="table"
              aria-label={fillDocCopy(c.table, {
                a: older.number,
                b: newer.number,
              })}
              className="mx-auto grid w-full max-w-[1040px] grid-cols-2 content-start gap-x-6 max-sm:hidden"
            >
              <div role="row" className="contents">
                <ColumnHead version={older} copy={copy} />
                <ColumnHead version={newer} copy={copy} />
              </div>
              {shown.map((entry) =>
                entry.kind === "fold" ? (
                  <Fold
                    key={`fold-${entry.start}`}
                    count={entry.count}
                    copy={copy}
                    onOpen={() => open(entry.start)}
                  />
                ) : (
                  <GridRow
                    key={entry.index}
                    row={entry.row}
                    reading={reading}
                  />
                ),
              )}
            </div>
            <div
              role="list"
              aria-label={fillDocCopy(c.changesList, {
                a: older.number,
                b: newer.number,
              })}
              className="w-full sm:hidden"
            >
              <p className="m-0 mt-2.5 mb-1 text-[12px] text-meta-foreground">
                {fillDocCopy(newer.current ? c.fromTo : c.fromToPlain, {
                  a: older.number,
                  b: newer.number,
                })}
              </p>
              {shown.map((entry) =>
                entry.kind === "fold" ? (
                  <Fold
                    key={`fold-${entry.start}`}
                    count={entry.count}
                    copy={copy}
                    onOpen={() => open(entry.start)}
                  />
                ) : (
                  <PhoneRow
                    key={entry.index}
                    row={entry.row}
                    reading={reading}
                  />
                ),
              )}
            </div>
          </>
        )}
      </div>
    </div>
  );
}
