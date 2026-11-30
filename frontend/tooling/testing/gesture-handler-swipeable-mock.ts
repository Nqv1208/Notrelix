import React from "react";

/**
 * Test stand-in for ReanimatedSwipeable: renders the action panels and keeps
 * the latest props on `__lastSwipeable` so tests can fire `onSwipeableOpen`.
 */
export const SwipeDirection = { LEFT: "left", RIGHT: "right" } as const;

export const __lastSwipeable: { props: Record<string, unknown> | null } = {
  props: null,
};

type Props = Record<string, unknown> & { children?: React.ReactNode };

export default function ReanimatedSwipeable(props: Props) {
  __lastSwipeable.props = props;
  const progress = { value: 0 };
  const translation = { value: 0 };
  const render = (key: string) =>
    typeof props[key] === "function"
      ? (props[key] as (...a: unknown[]) => React.ReactNode)(
          progress,
          translation,
          {},
        )
      : null;
  return React.createElement(
    "swipeable",
    null,
    render("renderLeftActions"),
    props.children,
    render("renderRightActions"),
  );
}

export type SwipeableMethods = { close: () => void };
