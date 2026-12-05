import type { Block, BlockType, TableData } from "./block";
import { blockPlainText } from "./block-content";
import { orderedBlocks } from "../transfer/ordered-blocks";

/**
 * (lead decision LD21): a read-only comparison of two history
 * entries. Blocks are paired by id (a block keeps its id across versions),
 * the pairs kept in reading order; what is left over is removed from the
 * older entry or added in the newer one, and a pair whose text, type or
 * check changed is marked changed with the words that differ.
 */

/** What one side of a row shows: the page title or a block, as plain text. */
export interface ComparedSide {
  readonly id: string;
  readonly type: BlockType | "title";
  readonly text: string;
  readonly depth: number;
  readonly checked?: boolean;
}

export type WordChange = "same" | "removed" | "added";

export interface WordPart {
  readonly text: string;
  readonly change: WordChange;
}

export type CompareRow =
  | {
      readonly kind: "same";
      readonly older: ComparedSide;
      readonly newer: ComparedSide;
    }
  | {
      readonly kind: "changed";
      readonly older: ComparedSide;
      readonly newer: ComparedSide;
      /** The older text, word by word: `removed` parts are gone in the newer one. */
      readonly olderParts: readonly WordPart[];
      /** The newer text, word by word: `added` parts are new. */
      readonly newerParts: readonly WordPart[];
      /** Both in one run, each removed stretch just before what replaced it (the phone list). */
      readonly inlineParts: readonly WordPart[];
    }
  | { readonly kind: "removed"; readonly older: ComparedSide }
  | { readonly kind: "added"; readonly newer: ComparedSide };

export interface VersionComparison {
  readonly rows: readonly CompareRow[];
  readonly added: number;
  readonly removed: number;
  readonly changed: number;
}

export interface ComparedVersion {
  readonly title: string;
  readonly blocks: readonly Block[];
}

const TITLE_ID = "title";

/** Above this many words on either side a changed block is shown as one replaced run. */
const MAX_WORD_DIFF_TOKENS = 800;

function tableText(table: TableData | undefined): string {
  if (!table) return "";
  return table.rows
    .map((row) =>
      row.map((cell) => cell.runs.map((run) => run.text).join("")).join(" | "),
    )
    .join("\n");
}

/** The comparable text of a block: what it says, or what it points at when it holds no text. */
export function comparableText(block: Block): string {
  const text = blockPlainText(block);
  if (text) return text;
  const p = block.properties;
  switch (block.type) {
    case "table":
      return tableText(p.table);
    case "image":
    case "video":
      return p.caption || p.alt || p.url || "";
    case "file":
      return p.title || p.caption || "";
    case "page_reference":
      return p.linkedPageId ?? "";
    case "board_reference":
      return [p.linkedBoardId, p.viewId].filter(Boolean).join(" ");
    default:
      return "";
  }
}

function sidesOf(version: ComparedVersion): ComparedSide[] {
  const title: ComparedSide = {
    id: TITLE_ID,
    type: "title",
    text: version.title,
    depth: 0,
  };
  return [
    title,
    ...orderedBlocks(version.blocks).map(({ block, depth }) => ({
      id: block.id,
      type: block.type,
      text: comparableText(block),
      depth,
      ...(block.type === "todo"
        ? { checked: block.properties.checked === true }
        : {}),
    })),
  ];
}

/** Indexes of a longest strictly increasing subsequence of `values`. */
function longestIncreasing(values: readonly number[]): number[] {
  const tails: number[] = [];
  const previous = new Array<number>(values.length).fill(-1);
  for (let i = 0; i < values.length; i += 1) {
    let lo = 0;
    let hi = tails.length;
    while (lo < hi) {
      const mid = (lo + hi) >> 1;
      if (values[tails[mid]!]! < values[i]!) lo = mid + 1;
      else hi = mid;
    }
    if (lo > 0) previous[i] = tails[lo - 1]!;
    tails[lo] = i;
  }
  const out: number[] = [];
  for (let k = tails.length ? tails[tails.length - 1]! : -1; k >= 0;) {
    out.push(k);
    k = previous[k]!;
  }
  return out.reverse();
}

/** Words with the space after them: a space alone never pairs two different edits. */
function tokens(text: string): string[] {
  return text.match(/\s+|\S+\s*/g) ?? [];
}

const word = (token: string) => token.trimEnd();

/** A marked part ends at its last letter; the space after it reads as unchanged. */
function settle(parts: readonly WordPart[]): WordPart[] {
  const out: WordPart[] = [];
  for (const part of parts) {
    const body = part.change === "same" ? part.text : part.text.trimEnd();
    const tail = part.text.slice(body.length);
    if (body) pushPart(out, body, part.change);
    if (tail) pushPart(out, tail, "same");
  }
  return out;
}

function pushPart(parts: WordPart[], text: string, change: WordChange) {
  const last = parts[parts.length - 1];
  if (last && last.change === change)
    parts[parts.length - 1] = { text: last.text + text, change };
  else parts.push({ text, change });
}

/** The two texts word by word: what the older one lost and what the newer one gained. */
export function diffWords(
  older: string,
  newer: string,
): { olderParts: WordPart[]; newerParts: WordPart[]; inlineParts: WordPart[] } {
  const a = tokens(older);
  const b = tokens(newer);
  const olderParts: WordPart[] = [];
  const newerParts: WordPart[] = [];
  const inline: WordPart[] = [];
  if (a.length > MAX_WORD_DIFF_TOKENS || b.length > MAX_WORD_DIFF_TOKENS) {
    if (older) olderParts.push({ text: older, change: "removed" });
    if (newer) newerParts.push({ text: newer, change: "added" });
    return {
      olderParts,
      newerParts,
      inlineParts: [...olderParts, ...newerParts],
    };
  }
  const width = b.length + 1;
  const lcs = new Uint16Array((a.length + 1) * width);
  for (let i = a.length - 1; i >= 0; i -= 1)
    for (let j = b.length - 1; j >= 0; j -= 1)
      lcs[i * width + j] =
        word(a[i]!) === word(b[j]!)
          ? lcs[(i + 1) * width + j + 1]! + 1
          : Math.max(lcs[(i + 1) * width + j]!, lcs[i * width + j + 1]!);
  let i = 0;
  let j = 0;
  while (i < a.length && j < b.length) {
    if (word(a[i]!) === word(b[j]!)) {
      pushPart(olderParts, a[i]!, "same");
      pushPart(newerParts, b[j]!, "same");
      pushPart(inline, b[j]!, "same");
      i += 1;
      j += 1;
    } else if (lcs[(i + 1) * width + j]! >= lcs[i * width + j + 1]!) {
      pushPart(olderParts, a[i]!, "removed");
      pushPart(inline, a[i]!, "removed");
      i += 1;
    } else {
      pushPart(newerParts, b[j]!, "added");
      pushPart(inline, b[j]!, "added");
      j += 1;
    }
  }
  for (; i < a.length; i += 1) {
    pushPart(olderParts, a[i]!, "removed");
    pushPart(inline, a[i]!, "removed");
  }
  for (; j < b.length; j += 1) {
    pushPart(newerParts, b[j]!, "added");
    pushPart(inline, b[j]!, "added");
  }
  return {
    olderParts: settle(olderParts),
    newerParts: settle(newerParts),
    inlineParts: settle(inline),
  };
}

function sameSide(a: ComparedSide, b: ComparedSide): boolean {
  return a.type === b.type && a.text === b.text && a.checked === b.checked;
}

/** Compares an older history entry with a newer one, in the newer one's reading order. */
export function compareVersions(
  older: ComparedVersion,
  newer: ComparedVersion,
): VersionComparison {
  const a = sidesOf(older);
  const b = sidesOf(newer);
  const olderIndex = new Map(a.map((side, index) => [side.id, index]));
  // Newer blocks that exist in the older entry, with where they were.
  const shared = b.flatMap((side, index) => {
    const at = olderIndex.get(side.id);
    return at === undefined ? [] : [{ newer: index, older: at }];
  });
  // Pairs kept in order on both sides; a block that moved reads as removed and added.
  const anchors = longestIncreasing(shared.map((pair) => pair.older)).map(
    (k) => shared[k]!,
  );

  const rows: CompareRow[] = [];
  let added = 0;
  let removed = 0;
  let changed = 0;
  let i = 0;
  let j = 0;
  const flushTo = (olderEnd: number, newerEnd: number) => {
    for (; i < olderEnd; i += 1) {
      rows.push({ kind: "removed", older: a[i]! });
      removed += 1;
    }
    for (; j < newerEnd; j += 1) {
      rows.push({ kind: "added", newer: b[j]! });
      added += 1;
    }
  };
  for (const anchor of anchors) {
    flushTo(anchor.older, anchor.newer);
    const o = a[i]!;
    const n = b[j]!;
    if (sameSide(o, n)) rows.push({ kind: "same", older: o, newer: n });
    else {
      rows.push({
        kind: "changed",
        older: o,
        newer: n,
        ...diffWords(o.text, n.text),
      });
      changed += 1;
    }
    i += 1;
    j += 1;
  }
  flushTo(a.length, b.length);
  return { rows, added, removed, changed };
}
