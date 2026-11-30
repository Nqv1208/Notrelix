import React, { useEffect } from "react";
import { View } from "react-native";
import Animated, {
  interpolate,
  useAnimatedStyle,
  useReducedMotion,
  useSharedValue,
  withTiming,
} from "react-native-reanimated";
import { NotrelixLogo, Text, useTheme } from "@notrelix/ui-mobile";
import { SIGN_IN_COPY } from "./sign-in-copy";

/** Logo width (pt) at rest and with the keyboard up. */
export const LOGO_WIDTH = 72;
export const LOGO_WIDTH_COMPACT = 40;
const LOGO_ASPECT = 318 / 408;

export interface AuthHeroProps {
  /** True while the keyboard is up: the logo shrinks and the tagline fades. */
  readonly compact: boolean;
}

/**
 * Logo, wordmark and tagline. Fades and scales in on mount; compresses when
 * the keyboard opens so the focused field and the primary button stay in
 * view. With Reduce Motion the logo does not scale: it appears and resizes
 * at once and only the tagline crossfades.
 */
export function AuthHero({ compact }: AuthHeroProps): React.ReactNode {
  const theme = useTheme();
  const reduced = useReducedMotion();
  const mounted = useSharedValue(0);
  const progress = useSharedValue(compact ? 1 : 0);

  useEffect(() => {
    mounted.value = withTiming(1, { duration: reduced ? 200 : 600 });
  }, [mounted, reduced]);
  useEffect(() => {
    progress.value = withTiming(compact ? 1 : 0, {
      duration: reduced ? 0 : 220,
    });
  }, [compact, reduced, progress]);

  const logo = useAnimatedStyle(() => {
    const width = interpolate(
      progress.value,
      [0, 1],
      [LOGO_WIDTH, LOGO_WIDTH_COMPACT],
    );
    return {
      width,
      height: width * LOGO_ASPECT,
      opacity: mounted.value,
      transform: reduced
        ? []
        : [{ scale: interpolate(mounted.value, [0, 1], [0.9, 1]) }],
    };
  });
  const tagline = useAnimatedStyle(() => ({
    opacity: 1 - progress.value,
    maxHeight: interpolate(progress.value, [0, 1], [64, 0]),
  }));

  return (
    <View
      style={{
        alignItems: "center",
        justifyContent: "center",
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[6],
        paddingVertical: theme.spacing[4],
      }}
    >
      <Animated.View style={logo}>
        <NotrelixLogo width="100%" />
      </Animated.View>
      <Text
        variant="page-title"
        accessibilityRole="header"
        style={{ fontSize: 28, lineHeight: 34 }}
      >
        {SIGN_IN_COPY.wordmark}
      </Text>
      <Animated.View style={[{ overflow: "hidden" }, tagline]}>
        <Text variant="body" tone="muted" style={{ textAlign: "center" }}>
          {SIGN_IN_COPY.tagline}
        </Text>
      </Animated.View>
    </View>
  );
}
