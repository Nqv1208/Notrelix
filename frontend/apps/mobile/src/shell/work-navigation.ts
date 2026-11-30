/** Where the work screens send the person: an Item opens full screen, a Board on its own screen. */
export const hrefForItem = (itemId: string) =>
  ({ pathname: "/item/[id]", params: { id: itemId } }) as const;

export const hrefForBoard = (boardId: string) =>
  ({ pathname: "/board/[id]", params: { id: boardId } }) as const;

/** Distance the floating action button keeps above the tab bar. */
export const TAB_BAR_HEIGHT = 56;
