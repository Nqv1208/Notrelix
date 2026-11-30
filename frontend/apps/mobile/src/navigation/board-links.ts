export type BoardWebTarget = "board" | "settings" | "automation" | "sharing";

const trim = (url: string) => url.replace(/\/+$/, "");
const enc = encodeURIComponent;

/** The web app's address of a board, its setup, its automations, or one of its items. */
export function boardWebUrl(
  appUrl: string,
  workspaceId: string,
  boardId: string,
  target: BoardWebTarget = "board",
): string {
  const base = `${trim(appUrl)}/workspaces/${enc(workspaceId)}/boards/${enc(boardId)}`;
  switch (target) {
    case "board":
      return base;
    case "settings":
      return `${base}/settings`;
    case "automation":
      return `${base}/settings?section=automations`;
    case "sharing":
      return `${base}/settings?section=sharing`;
  }
}

export function itemWebUrl(
  appUrl: string,
  workspaceId: string,
  boardId: string,
  itemId: string,
): string {
  return `${boardWebUrl(appUrl, workspaceId, boardId)}/items/${enc(itemId)}`;
}
