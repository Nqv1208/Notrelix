import React, {
  cloneElement,
  isValidElement,
  useRef,
  type ReactElement,
} from "react";
import { Pressable, View } from "react-native";
import ReanimatedSwipeable, {
  SwipeDirection,
  type SwipeableMethods,
} from "react-native-gesture-handler/ReanimatedSwipeable";
import Animated, {
  useAnimatedReaction,
  type SharedValue,
} from "react-native-reanimated";
import { scheduleOnRN } from "react-native-worklets";
import type { IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { accessibilityActionsFor } from "./action-sheet";
import { hapticSuccess, hapticThreshold } from "./haptics";
import { Icon } from "./icon";
import { Text } from "./text";

export type SwipeTone = "success" | "accent" | "warning" | "danger" | "neutral";

export interface SwipeAction {
  readonly key: string;
  readonly label: string;
  readonly icon?: IconName;
  readonly tone?: SwipeTone;
  /** Success haptic when the action runs ("Xong"). */
  readonly confirms?: boolean;
  readonly onTrigger: () => void;
}

export interface SwipeableRowProps {
  /** Revealed by swiping right ("Xong"). A single action runs on release. */
  readonly startActions?: readonly SwipeAction[];
  /** Revealed by swiping left ("Hoãn", "Đổi hạn"). */
  readonly endActions?: readonly SwipeAction[];
  readonly disabled?: boolean;
  /** The row. It receives `accessibilityActions` for every swipe action. */
  readonly children: ReactElement<Record<string, unknown>>;
}

/** Width of one revealed action. */
export const SWIPE_ACTION_WIDTH = 88;
/** Fraction of the revealed panel at which release commits (and ticks). */
const COMMIT_PROGRESS = 0.5;

/** Every action of both sides, as screen-reader actions for the row. */
export function swipeAccessibility(
  start: readonly SwipeAction[] = [],
  end: readonly SwipeAction[] = [],
) {
  return accessibilityActionsFor(
    [...start, ...end].map((action) => ({
      key: action.key,
      label: action.label,
      onPress: action.onTrigger,
    })),
  );
}

function ActionPanel({
  actions,
  progress,
  close,
}: {
  readonly actions: readonly SwipeAction[];
  readonly progress: SharedValue<number>;
  readonly close: () => void;
}): React.ReactNode {
  const theme = useTheme();
  useAnimatedReaction(
    () => progress.value >= COMMIT_PROGRESS,
    (past, was) => {
      if (past && !was) scheduleOnRN(hapticThreshold);
    },
    [],
  );
  const fill = (tone: SwipeTone) =>
    ({
      success: theme.colors.success,
      accent: theme.colors.accent,
      warning: theme.colors.warning,
      danger: theme.colors.danger,
      neutral: theme.colors.inverse,
    })[tone];
  const ink = (tone: SwipeTone) =>
    ({
      success: theme.colors.onSuccess,
      accent: theme.colors.onAccent,
      warning: theme.colors.onWarning,
      danger: theme.colors.onDanger,
      neutral: theme.colors.onInverse,
    })[tone];
  return (
    <Animated.View
      style={{
        flexDirection: "row",
        width: actions.length * SWIPE_ACTION_WIDTH,
      }}
    >
      {actions.map((action) => {
        const tone = action.tone ?? "neutral";
        return (
          <Pressable
            key={action.key}
            accessibilityRole="button"
            accessibilityLabel={action.label}
            onPress={() => {
              if (action.confirms) hapticSuccess();
              close();
              action.onTrigger();
            }}
            style={{
              width: SWIPE_ACTION_WIDTH,
              minHeight: theme.sizes.touchTarget,
              alignItems: "center",
              justifyContent: "center",
              gap: 2,
              backgroundColor: fill(tone),
            }}
          >
            {action.icon ? (
              <Icon name={action.icon} size={20} color={ink(tone)} />
            ) : null}
            <Text variant="metadata" style={{ color: ink(tone) }}>
              {action.label}
            </Text>
          </Pressable>
        );
      })}
    </Animated.View>
  );
}

/**
 * Row with swipe actions: right reveals `startActions`, left reveals
 * `endActions`. A side with one action runs it when the swipe is released past
 * the threshold. Every action is also exposed through `accessibilityActions`
 * (and belongs in the row's long-press menu).
 */
export function SwipeableRow({
  startActions = [],
  endActions = [],
  disabled = false,
  children,
}: SwipeableRowProps): React.ReactNode {
  const ref = useRef<SwipeableMethods>(null);
  const a11y = swipeAccessibility(startActions, endActions);
  const row = isValidElement(children) ? (
    cloneElement(children, a11y)
  ) : (
    <View>{children}</View>
  );
  if (disabled || (startActions.length === 0 && endActions.length === 0)) {
    return row;
  }
  const close = () => ref.current?.close();
  const runSingle = (actions: readonly SwipeAction[]) => {
    const only = actions.length === 1 ? actions[0] : undefined;
    if (!only) return;
    if (only.confirms) hapticSuccess();
    close();
    only.onTrigger();
  };
  return (
    <ReanimatedSwipeable
      ref={ref}
      friction={2}
      overshootLeft={false}
      overshootRight={false}
      renderLeftActions={
        startActions.length > 0
          ? (progress) => (
              <ActionPanel
                actions={startActions}
                progress={progress}
                close={close}
              />
            )
          : undefined
      }
      renderRightActions={
        endActions.length > 0
          ? (progress) => (
              <ActionPanel
                actions={endActions}
                progress={progress}
                close={close}
              />
            )
          : undefined
      }
      // The direction is where the row moved: RIGHT opens the left (start) panel.
      onSwipeableOpen={(direction) =>
        runSingle(
          direction === SwipeDirection.RIGHT ? startActions : endActions,
        )
      }
    >
      {row}
    </ReanimatedSwipeable>
  );
}
