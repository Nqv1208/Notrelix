import React from "react";
import { Pressable, type PressableProps } from "react-native";
import Animated, {
  useAnimatedStyle,
  useReducedMotion,
  useSharedValue,
  withSpring,
} from "react-native-reanimated";

/** Soft spring, settles in about 150 ms. */
const SPRING = { damping: 18, stiffness: 420, mass: 0.6 } as const;

export interface PressableScaleProps extends PressableProps {
  /** Scale while pressed: 0.88 for an icon, 0.97 for a button, 0.96 for a text link. */
  readonly scaleTo?: number;
  /** Layout of the wrapper that scales (a stretched button keeps `alignSelf: "stretch"`). */
  readonly alignSelf?:
    "auto" | "stretch" | "flex-start" | "flex-end" | "center";
}

/**
 * A `Pressable` that shrinks under the finger and springs back (the "living icons" rule). Built once here so no
 * screen animates its own presses. Reduce Motion turns the animation off and leaves the press working.
 */
export function PressableScale({
  scaleTo = 0.97,
  alignSelf,
  onPressIn,
  onPressOut,
  ...pressable
}: PressableScaleProps): React.ReactNode {
  const scale = useSharedValue(1);
  const reduced = useReducedMotion();
  const animated = useAnimatedStyle(() => ({
    transform: [{ scale: scale.value }],
  }));
  return (
    <Animated.View style={[alignSelf ? { alignSelf } : null, animated]}>
      <Pressable
        {...pressable}
        onPressIn={(event) => {
          if (!reduced) scale.value = withSpring(scaleTo, SPRING);
          onPressIn?.(event);
        }}
        onPressOut={(event) => {
          if (!reduced) scale.value = withSpring(1, SPRING);
          onPressOut?.(event);
        }}
      />
    </Animated.View>
  );
}
