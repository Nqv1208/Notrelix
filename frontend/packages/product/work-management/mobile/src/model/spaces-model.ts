import type { SpaceNode } from "@notrelix/features-workspace/core";
import { copy } from "../copy";

export interface SpaceBoardRow {
  readonly id: string;
  readonly title: string;
}

export interface SpaceRow {
  readonly id: string;
  readonly name: string;
  readonly isPrivate: boolean;
  readonly boards: readonly SpaceBoardRow[];
  readonly children: readonly SpaceRow[];
  /** "Riêng tư · 4 board". */
  readonly subtitle: string;
}

interface BoardLike {
  readonly id: string;
  readonly title: string;
  readonly spaceId: string | null;
  readonly archived?: boolean;
}

function fold(value: string): string {
  return value
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/đ/g, "d")
    .toLowerCase();
}

function subtitleOf(isPrivate: boolean, boards: number): string {
  return [
    isPrivate ? copy.spaces.private : copy.spaces.openWorkspace,
    copy.spaces.boards(boards),
  ].join(" · ");
}

/**
 * The Spaces the member sees as a tree with their Boards. A search keeps the
 * Spaces whose name matches (with every Board) or that hold a matching Board or
 * Space below them (with only the matching ones).
 */
export function buildSpaceRows(
  nodes: readonly SpaceNode[],
  boards: readonly BoardLike[],
  query = "",
): SpaceRow[] {
  const needle = fold(query.trim());
  const live = nodes.filter((node) => !node.isArchived);
  const ids = new Set(live.map((node) => node.id));
  const byParent = new Map<string | null, SpaceNode[]>();
  for (const node of live) {
    // A Space whose parent is not visible is a root for this member.
    const parent =
      node.parentId && ids.has(node.parentId) ? node.parentId : null;
    byParent.set(parent, [...(byParent.get(parent) ?? []), node]);
  }
  const sorted = (list: readonly SpaceNode[] | undefined) =>
    [...(list ?? [])].sort((a, b) =>
      a.position < b.position ? -1 : a.position > b.position ? 1 : 0,
    );

  const build = (node: SpaceNode): SpaceRow | null => {
    const own = boards.filter((b) => b.spaceId === node.id && !b.archived);
    const nameMatches = !needle || fold(node.name).includes(needle);
    const children = sorted(byParent.get(node.id)).flatMap((child) => {
      const row = build(child);
      return row ? [row] : [];
    });
    const shownBoards = nameMatches
      ? own
      : own.filter((b) => fold(b.title).includes(needle));
    if (!nameMatches && shownBoards.length === 0 && children.length === 0)
      return null;
    const isPrivate = node.visibility === "Private";
    return {
      id: node.id,
      name: node.name,
      isPrivate,
      boards: shownBoards.map((b) => ({ id: b.id, title: b.title })),
      children,
      subtitle: subtitleOf(isPrivate, own.length),
    };
  };

  return sorted(byParent.get(null)).flatMap((root) => {
    const row = build(root);
    return row ? [row] : [];
  });
}

export function countSpaces(rows: readonly SpaceRow[]): number {
  return rows.reduce((n, row) => n + 1 + countSpaces(row.children), 0);
}

/** The name of the Space whose Board this is, looked up in the tree rows; null when the tree does not hold it. */
export function spaceNameOfBoard(
  rows: readonly SpaceRow[],
  boardId: string,
): string | null {
  for (const row of rows) {
    if (row.boards.some((board) => board.id === boardId)) return row.name;
    const deeper = spaceNameOfBoard(row.children, boardId);
    if (deeper) return deeper;
  }
  return null;
}
