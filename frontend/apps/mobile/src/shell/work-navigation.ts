import type { InboxOpenTarget } from "../inbox";

/** Where the work screens send the person: an Item opens full screen, a Board on its own screen. */
export const hrefForItem = (itemId: string) =>
  ({ pathname: "/item/[id]", params: { id: itemId } }) as const;

export const hrefForDoc = (docId: string) =>
  ({ pathname: "/doc/[id]", params: { id: docId } }) as const;

export const hrefForBoard = (boardId: string) =>
  ({ pathname: "/board/[id]", params: { id: boardId } }) as const;

/** Distance the floating action button keeps above the tab bar. */
export const TAB_BAR_HEIGHT = 56;

/** What a notification opens: a screen of the app, or the web app where the app has no screen yet. */
export type InboxDestination =
  | {
      readonly kind: "route";
      readonly href:
        | ReturnType<typeof hrefForItem>
        | ReturnType<typeof hrefForBoard>
        | ReturnType<typeof hrefForDoc>;
    }
  | { readonly kind: "web"; readonly url: string };

const webBase = (appUrl: string, workspaceId: string) =>
  `${appUrl.replace(/\/+$/, "")}/workspaces/${encodeURIComponent(workspaceId)}`;

export function destinationForInboxTarget(
  target: InboxOpenTarget,
  appUrl: string,
  workspaceId: string,
): InboxDestination | null {
  switch (target.kind) {
    case "item":
      return { kind: "route", href: hrefForItem(target.itemId) };
    case "board":
      return { kind: "route", href: hrefForBoard(target.boardId) };
    case "doc":
      return { kind: "route", href: hrefForDoc(target.docId) };
    case "chat":
      return {
        kind: "web",
        url: `${webBase(appUrl, workspaceId)}/chat/${encodeURIComponent(target.channelId)}`,
      };
    case "none":
      return null;
  }
}
