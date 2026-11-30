import type { MenuAction, SwipeAction } from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { WorkRow } from "./my-work-model";

export interface RowActionHandlers {
  readonly onOpen: (row: WorkRow) => void;
  readonly onDone: (row: WorkRow) => void;
  readonly onSnooze: (row: WorkRow) => void;
  readonly onReschedule: (row: WorkRow) => void;
}

export interface RowActionSet {
  /** Swipe right. */
  readonly start: readonly SwipeAction[];
  /** Swipe left. */
  readonly end: readonly SwipeAction[];
  /** Long-press menu: the same actions again, with "open" first. */
  readonly menu: readonly MenuAction[];
}

/**
 * One mapping for the three ways to act on a row (swipe, long-press menu,
 * screen-reader actions): right = Xong, left = Hoãn + Đổi hạn. A row with a
 * write in flight offers none.
 */
export function rowActionSet(
  row: WorkRow,
  handlers: RowActionHandlers,
  locked = false,
): RowActionSet {
  if (locked) return { start: [], end: [], menu: [] };
  const done: SwipeAction = {
    key: "done",
    label: copy.actions.done,
    icon: "Check",
    tone: "success",
    confirms: true,
    onTrigger: () => handlers.onDone(row),
  };
  const snooze: SwipeAction = {
    key: "snooze",
    label: copy.actions.snooze,
    icon: "Clock",
    tone: "warning",
    onTrigger: () => handlers.onSnooze(row),
  };
  const reschedule: SwipeAction = {
    key: "reschedule",
    label: copy.actions.reschedule,
    icon: "Calendar",
    tone: "accent",
    onTrigger: () => handlers.onReschedule(row),
  };
  return {
    start: [done],
    end: [snooze, reschedule],
    menu: [
      {
        key: "open",
        label: copy.actions.open,
        icon: "ArrowRight",
        onPress: () => handlers.onOpen(row),
      },
      {
        key: "done",
        label: copy.actions.doneLong,
        icon: "Check",
        onPress: done.onTrigger,
      },
      {
        key: "snooze",
        label: copy.actions.snoozeLong,
        icon: "Clock",
        onPress: snooze.onTrigger,
      },
      {
        key: "reschedule",
        label: copy.actions.reschedule,
        icon: "Calendar",
        onPress: reschedule.onTrigger,
      },
    ],
  };
}
