import JSZip from "jszip";

/** What the export needs to know of a page the caller may read. */
export interface ZipPage {
  readonly id: string;
  readonly title: string;
  readonly parentId: string | null;
}

export interface PagesZipInput {
  /** The pages the caller may view; a page missing here is left out, with everything the tree hides below it. */
  readonly pages: readonly ZipPage[];
  /** The page whose subtree is exported (itself included); absent exports every page in `pages`. */
  readonly rootId?: string;
  /** The Markdown of one page, read with the caller's own access; `null` leaves the page out (it is no longer readable). */
  readonly markdown: (page: ZipPage) => Promise<string | null>;
  /** Called after each page is written (and once with 0 before the first). */
  readonly onProgress?: (done: number, total: number) => void;
  /** Stops the export between pages when it answers true. */
  readonly cancelled?: () => boolean;
}

const UNSAFE = /[\\/:*?"<>|]/g;
const MAX_NAME = 80;

/** Drops trailing dots with a scan, not a `\.+$` pattern, which backtracks quadratically on a title of many inner dots. */
function trimEndDots(text: string): string {
  let end = text.length;
  while (end > 0 && text[end - 1] === ".") end -= 1;
  return text.slice(0, end);
}

/** A file or folder name that every file system takes: no separators or reserved characters, no edge dots or spaces. */
export function safeName(title: string): string {
  // Control characters (below U+0020) and reserved characters become spaces.
  const cleaned = trimEndDots(
    Array.from(title, (char) => (char.charCodeAt(0) < 32 ? " " : char))
      .join("")
      .replace(UNSAFE, " ")
      .replace(/\s+/g, " ")
      .trim()
      .replace(/^\.+/, ""),
  )
    .trim()
    .slice(0, MAX_NAME)
    .trim();
  return cleaned === "" ? "Untitled" : cleaned;
}

/** `name`, or `name (2)`, `name (3)`… when a sibling already took it (compared without case). */
function uniqueName(name: string, taken: Set<string>): string {
  let candidate = name;
  for (let n = 2; taken.has(candidate.toLowerCase()); n += 1) {
    candidate = `${name} (${n})`;
  }
  taken.add(candidate.toLowerCase());
  return candidate;
}

interface Placed {
  readonly page: ZipPage;
  /** Folder path of the file, `""` at the top. */
  readonly folder: string;
  readonly name: string;
}

/** Places every page of the tree: `Page.md` beside a `Page/` folder holding its subpages. */
function place(
  pages: readonly ZipPage[],
  rootId: string | undefined,
): Placed[] {
  const byId = new Map(pages.map((page) => [page.id, page]));
  const children = new Map<string | null, ZipPage[]>();
  for (const page of pages) {
    // A readable page whose parent the caller cannot read stands at the top.
    const parent =
      page.parentId !== null && byId.has(page.parentId) ? page.parentId : null;
    children.set(parent, [...(children.get(parent) ?? []), page]);
  }
  const root = rootId === undefined ? undefined : byId.get(rootId);
  if (rootId !== undefined && !root) return [];
  const placed: Placed[] = [];
  const seen = new Set<string>();
  const walk = (level: readonly ZipPage[], folder: string) => {
    const taken = new Set<string>();
    for (const page of level) {
      if (seen.has(page.id)) continue;
      seen.add(page.id);
      const name = uniqueName(safeName(page.title), taken);
      placed.push({ page, folder, name });
      const below = children.get(page.id) ?? [];
      if (below.length > 0) walk(below, `${folder}${name}/`);
    }
  };
  walk(root ? [root] : (children.get(null) ?? []), "");
  return placed;
}

// shortcut: built in the browser, memory-bound for very large workspaces; move to the LD22 background job when a workspace passes ~2 000 pages
/**
 * One ZIP of Markdown files, one `.md` per page, in folders that mirror the page tree. Only the pages in
 * `input.pages` are written, so a page the caller cannot read never reaches the file. Resolves `null` when cancelled.
 */
export async function buildPagesZip(
  input: PagesZipInput,
): Promise<Uint8Array | null> {
  const placed = place(input.pages, input.rootId);
  const zip = new JSZip();
  input.onProgress?.(0, placed.length);
  for (const [index, entry] of placed.entries()) {
    if (input.cancelled?.()) return null;
    const body = await input.markdown(entry.page);
    if (body !== null) zip.file(`${entry.folder}${entry.name}.md`, body);
    input.onProgress?.(index + 1, placed.length);
  }
  return zip.generateAsync({ type: "uint8array", compression: "DEFLATE" });
}
