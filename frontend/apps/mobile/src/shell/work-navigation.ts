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

/** The screen a notification opens. */
export interface InboxDestination {
  readonly href:
    | ReturnType<typeof hrefForItem>
    | ReturnType<typeof hrefForBoard>
    | ReturnType<typeof hrefForDoc>
    | ReturnType<typeof hrefForChat>;
}

export function destinationForInboxTarget(
  target: InboxOpenTarget,
): InboxDestination | null {
  switch (target.kind) {
    case "item":
      return { href: hrefForItem(target.itemId) };
    case "board":
      return { href: hrefForBoard(target.boardId) };
    case "doc":
      return { href: hrefForDoc(target.docId) };
    case "chat":
      return { href: hrefForChat(target.channelId) };
    case "none":
      return null;
  }
}

/** A channel or conversation, pushed over the tabs; `kind` spares the screen a lookup when the list knows it. */
export const hrefForChat = (
  spaceId: string,
  kind?: "channel" | "conversation",
) =>
  ({
    pathname: "/chat/[spaceId]",
    params: kind ? { spaceId, kind } : { spaceId },
  }) as const;
