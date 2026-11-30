import type { MenuAction, SwipeAction } from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { BoardCapability, BoardCardView } from "./board-model";

export interface CardHandlers {
  readonly onOpen: (card: BoardCardView) => void;
  readonly onDone: (card: BoardCardView) => void;
  readonly onSnooze: (card: BoardCardView) => void;
  readonly onReschedule: (card: BoardCardView) => void;
  readonly onAssign: (card: BoardCardView) => void;
  readonly onStatus: (card: BoardCardView) => void;
  readonly onComment: (card: BoardCardView) => void;
  readonly onCopyLink: (card: BoardCardView) => void;
}

export interface CardActionSet {
  /** Swipe right (list rows). */
  readonly start: readonly SwipeAction[];
  /** Swipe left (list rows). */
  readonly end: readonly SwipeAction[];
  /** Long-press menu; a viewer sees only what reads. */
  readonly menu: readonly MenuAction[];
}

const canEdit = (cap: BoardCapability) => cap === "edit" || cap === "manage";
const canComment = (cap: BoardCapability) => cap !== "view";

/**
 * One mapping for the ways to act on a card of the board: swipe on a list
 * row (right Xong, left Hoãn / Đổi hạn), the long-press menu of Board-ContextMenu,
 * and the screen-reader actions. A card with a write in flight offers none.
 */
export function cardActionSet(
  card: BoardCardView,
  h: CardHandlers,
  cap: BoardCapability,
  canFinish: boolean,
  locked = false,
): CardActionSet {
  if (locked) return { start: [], end: [], menu: [] };
  const edit = canEdit(cap);
  const done: SwipeAction = {
    key: "done",
    label: copy.actions.done,
    icon: "Check",
    tone: "success",
    confirms: true,
    onTrigger: () => h.onDone(card),
  };
  const snooze: SwipeAction = {
    key: "snooze",
    label: copy.actions.snooze,
    icon: "Clock",
    tone: "warning",
    onTrigger: () => h.onSnooze(card),
  };
  const reschedule: SwipeAction = {
    key: "reschedule",
    label: copy.actions.reschedule,
    icon: "Calendar",
    tone: "accent",
    onTrigger: () => h.onReschedule(card),
  };
  const open: MenuAction = {
    key: "open",
    label: copy.board.menu.open,
    icon: "ArrowRight",
    onPress: () => h.onOpen(card),
  };
  const assign: MenuAction = {
    key: "assign",
    label: copy.board.menu.assign,
    icon: "User",
    onPress: () => h.onAssign(card),
  };
  const due: MenuAction = {
    key: "reschedule",
    label: copy.board.menu.due,
    icon: "Calendar",
    onPress: reschedule.onTrigger,
  };
  const status: MenuAction = {
    key: "status",
    label: copy.board.menu.status,
    icon: "Layers",
    onPress: () => h.onStatus(card),
  };
  const comment: MenuAction = {
    key: "comment",
    label: copy.board.menu.comment,
    icon: "MessageSquare",
    onPress: () => h.onComment(card),
  };
  const follow: MenuAction = {
    key: "follow",
    label: copy.board.menu.follow,
    icon: "Eye",
    // The menu swaps in the real toggle once it knows whether the member follows.
    onPress: () => {},
  };
  const link: MenuAction = {
    key: "copy-link",
    label: copy.board.menu.copyLink,
    icon: "Link",
    onPress: () => h.onCopyLink(card),
  };
  const finish: MenuAction[] =
    edit && canFinish && !card.done
      ? [
          {
            key: "done",
            label: copy.actions.doneLong,
            icon: "Check",
            onPress: done.onTrigger,
          },
        ]
      : [];
  const own = [
    ...(edit ? [assign, due, status] : []),
    ...(canComment(cap) ? [comment] : []),
  ];
  return {
    start: edit && canFinish && !card.done ? [done] : [],
    end: edit ? [snooze, reschedule] : [],
    menu: [open, ...finish, ...own, follow, link],
  };
}
