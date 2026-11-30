import React, { useEffect, useId } from "react";
import { View } from "react-native";
import Animated, {
  Easing,
  interpolate,
  useAnimatedStyle,
  useReducedMotion,
  useSharedValue,
  withDelay,
  withRepeat,
  withTiming,
} from "react-native-reanimated";
import Svg, { Path } from "react-native-svg";
import { useTheme } from "../theme/theme-provider";
import { LOGO_STROKE_PATHS, LogoGradients } from "./notrelix-logo";

/** Left stroke, main stroke, right stroke: the order they pulse in. */
const STROKES = [
  { key: "left", gradient: "c", delay: 0 },
  { key: "main", gradient: "a", delay: 160 },
  { key: "right", gradient: "b", delay: 320 },
] as const;

const CYCLE_MS = 1200;
/** The mark's box plus room above for the lift. */
const BOX = { x: -24, y: -32, width: 456, height: 382 } as const;

export interface NotrelixLoaderProps {
  /** Width in points. 98 is the full-screen loader, 29 sits inside a button. */
  readonly width?: number;
  /** `brand` paints the mark's gradients; `onAccent` draws it in the on-primary colour (inside a primary button). */
  readonly tone?: "brand" | "onAccent";
  readonly accessibilityLabel?: string;
}

function Stroke({
  d,
  fill,
  delay,
  width,
  height,
  uid,
  animate,
}: {
  d: string;
  fill: string;
  delay: number;
  width: number;
  height: number;
  uid: string;
  animate: boolean;
}) {
  const progress = useSharedValue(0);
  useEffect(() => {
    if (!animate) return;
    progress.value = withDelay(
      delay,
      withRepeat(
        withTiming(1, {
          duration: CYCLE_MS,
          easing: Easing.bezier(0.4, 0, 0.2, 1),
        }),
        -1,
        false,
      ),
    );
  }, [animate, delay, progress]);
  const style = useAnimatedStyle(() => ({
    opacity: animate
      ? interpolate(progress.value, [0, 0.35, 0.7, 1], [0.22, 1, 0.22, 0.22])
      : 1,
    transform: [
      {
        translateY: animate
          ? interpolate(
              progress.value,
              [0, 0.35, 0.7, 1],
              [0, -height * 0.06, 0, 0],
            )
          : 0,
      },
    ],
  }));
  return (
    <Animated.View style={[{ position: "absolute", width, height }, style]}>
      <Svg
        width={width}
        height={height}
        viewBox={`${BOX.x} ${BOX.y} ${BOX.width} ${BOX.height}`}
        fill="none"
      >
        <Path d={d} fill={fill} />
        <LogoGradients uid={uid} />
      </Svg>
    </Animated.View>
  );
}

/**
 * The mark as a loader: its three strokes pulse in turn. Reduce Motion leaves it still and fully drawn.
 * The same three strokes the logo is made of, so it can never drift from the brand asset.
 */
export function NotrelixLoader({
  width = 98,
  tone = "brand",
  accessibilityLabel = "Đang tải",
}: NotrelixLoaderProps): React.ReactNode {
  const theme = useTheme();
  const reduced = useReducedMotion();
  const uid = useId().replace(/[^a-zA-Z0-9]/g, "");
  const height = Math.round((width * BOX.height) / BOX.width);
  return (
    <View
      accessible
      accessibilityRole="progressbar"
      accessibilityLabel={accessibilityLabel}
      style={{ width, height }}
    >
      {STROKES.map((stroke) => (
        <Stroke
          key={stroke.key}
          d={LOGO_STROKE_PATHS[stroke.key]}
          fill={
            tone === "brand"
              ? `url(#${uid}${stroke.gradient})`
              : theme.colors.onAccent
          }
          delay={stroke.delay}
          width={width}
          height={height}
          uid={uid}
          animate={!reduced}
        />
      ))}
    </View>
  );
}

/** Thin indeterminate bar under the full-screen loader: a lozenge sweeping the track. */
export function IndeterminateBar({
  width = 120,
}: {
  readonly width?: number;
}): React.ReactNode {
  const theme = useTheme();
  const reduced = useReducedMotion();
  const progress = useSharedValue(0);
  const lozenge = width * 0.4;
  useEffect(() => {
    if (reduced) return;
    progress.value = withRepeat(
      withTiming(1, {
        duration: CYCLE_MS,
        easing: Easing.bezier(0.4, 0, 0.2, 1),
      }),
      -1,
      false,
    );
  }, [reduced, progress]);
  const style = useAnimatedStyle(() => ({
    transform: [
      {
        translateX: reduced
          ? 0
          : interpolate(progress.value, [0, 1], [-lozenge, width]),
      },
    ],
  }));
  return (
    <View
      importantForAccessibility="no-hide-descendants"
      style={{
        width,
        height: 3,
        borderRadius: 2,
        overflow: "hidden",
        backgroundColor: theme.colors.accentSoft,
      }}
    >
      <Animated.View
        style={[
          {
            width: lozenge,
            height: 3,
            borderRadius: 2,
            backgroundColor: theme.colors.accent,
          },
          style,
        ]}
      />
    </View>
  );
}
