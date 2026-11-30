import {
  plainTextOfRuns,
  type Block,
  type BreadcrumbItem,
  type Page,
  type PageComment,
} from "@notrelix/docs-core";
import { buildDocTree } from "../render/doc-tree";

export interface TocEntry {
  readonly id: string;
  readonly level: 1 | 2 | 3;
  readonly text: string;
}

const HEADING_LEVEL = { heading_1: 1, heading_2: 2, heading_3: 3 } as const;

/** The page's headings in reading order; empty headings are left out. */
export function buildToc(blocks: readonly Block[]): TocEntry[] {
  const toc: TocEntry[] = [];
  for (const node of buildDocTree(blocks)) {
    const level = (HEADING_LEVEL as Record<string, 1 | 2 | 3 | undefined>)[
      node.block.type
    ];
    const text = plainTextOfRuns([...node.runs]).trim();
    if (level && text) toc.push({ id: node.block.id, level, text });
  }
  return toc;
}

export interface TreeRow {
  readonly id: string;
  readonly title: string;
  readonly depth: number;
  readonly current: boolean;
}

/**
 * The pages around one page as indented rows: the whole tree of its topmost
 * ancestor, children under their parent, siblings in the list's order.
 */
export function buildPageTree(
  pages: readonly Page[],
  currentId: string,
  untitled: string,
): TreeRow[] {
  const byId = new Map(pages.map((page) => [page.id, page]));
  const childrenOf = new Map<string, Page[]>();
  for (const page of pages) {
    if (!page.parentId || !byId.has(page.parentId)) continue;
    const list = childrenOf.get(page.parentId);
    if (list) list.push(page);
    else childrenOf.set(page.parentId, [page]);
  }
  let root = byId.get(currentId);
  const seen = new Set<string>();
  while (root?.parentId && byId.has(root.parentId) && !seen.has(root.id)) {
    seen.add(root.id);
    root = byId.get(root.parentId);
  }
  if (!root) return [];
  const rows: TreeRow[] = [];
  const visit = (page: Page, depth: number, path: Set<string>) => {
    if (path.has(page.id)) return;
    rows.push({
      id: page.id,
      title: page.navTitle || page.title || untitled,
      depth,
      current: page.id === currentId,
    });
    const next = new Set(path).add(page.id);
    for (const child of childrenOf.get(page.id) ?? [])
      visit(child, depth + 1, next);
  };
  visit(root, 0, new Set());
  return rows;
}

export interface CommentThread {
  readonly comment: PageComment;
  readonly author: string;
  readonly replies: readonly { comment: PageComment; author: string }[];
}

/** Top-level comments oldest first, each with the replies that answer it. */
export function buildCommentThreads(
  comments: readonly PageComment[],
  people: readonly { id: string; name: string }[],
  unknownAuthor: string,
): CommentThread[] {
  const names = new Map(people.map((person) => [person.id, person.name]));
  const author = (comment: PageComment) =>
    names.get(comment.authorId) || unknownAuthor;
  const byTime = (a: PageComment, b: PageComment) =>
    a.createdAt.localeCompare(b.createdAt);
  const replies = new Map<string, PageComment[]>();
  for (const comment of comments) {
    if (!comment.parentId) continue;
    const list = replies.get(comment.parentId);
    if (list) list.push(comment);
    else replies.set(comment.parentId, [comment]);
  }
  return comments
    .filter((comment) => !comment.parentId)
    .sort(byTime)
    .map((comment) => ({
      comment,
      author: author(comment),
      replies: (replies.get(comment.id) ?? [])
        .sort(byTime)
        .map((reply) => ({ comment: reply, author: author(reply) })),
    }));
}

const pad = (n: number) => String(n).padStart(2, "0");

/** "vừa xong", "hôm nay 09:05", "hôm qua 16:20", else "30/11/2026" (device time zone). */
export function timeAgoVi(iso: string, now: number): string {
  const at = new Date(iso);
  if (Number.isNaN(at.getTime())) return "";
  const minutes = Math.floor((now - at.getTime()) / 60_000);
  if (minutes < 1) return "vừa xong";
  const clock = `${pad(at.getHours())}:${pad(at.getMinutes())}`;
  const today = new Date(now);
  const startOfDay = (d: Date) =>
    new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
  const days = Math.round((startOfDay(today) - startOfDay(at)) / 86_400_000);
  if (days === 0) return `hôm nay ${clock}`;
  if (days === 1) return `hôm qua ${clock}`;
  return `${pad(at.getDate())}/${pad(at.getMonth() + 1)}/${at.getFullYear()}`;
}

/** The crumbs above the title: the space, then the ancestors the viewer may see (hidden ones as one "…"). */
export function breadcrumbLabels(
  spaceName: string | undefined,
  ancestors: readonly BreadcrumbItem[],
): { id: string | null; label: string }[] {
  const crumbs: { id: string | null; label: string }[] = [];
  if (spaceName) crumbs.push({ id: null, label: spaceName });
  for (const item of ancestors) {
    crumbs.push(
      item.unavailable
        ? { id: null, label: "…" }
        : { id: item.id, label: item.title },
    );
  }
  return crumbs;
}

/** Links the reader hands to the system; anything else (javascript:, file:, app schemes) is dropped. */
export const isOpenableUrl = (url: string): boolean =>
  /^(https?:|mailto:|tel:)/i.test(url.trim());
