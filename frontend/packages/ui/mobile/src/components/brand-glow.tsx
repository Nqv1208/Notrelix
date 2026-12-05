import React, { useId } from "react";
import { StyleSheet, View } from "react-native";
import Svg, { Circle, Defs, RadialGradient, Stop } from "react-native-svg";
import { logoHex, type ThemeAppearance } from "@notrelix/ui-tokens";
import { useTheme } from "../theme/theme-provider";

/** Peak opacity of the glow per appearance; high contrast draws none. */
export const GLOW_OPACITY: Readonly<Record<ThemeAppearance, number>> = {
  light: 0.28,
  dark: 0.16,
  "high-contrast": 0,
};

export interface BrandGlowProps {
  /** Height of the glow area, from the top edge. Defaults to 60% of the parent. */
  readonly height?: number | `${number}%`;
}

/**
 * Soft glow from the brand gradient (the logo's red, coral and blue) behind a
 * hero. Three radial blooms on the canvas; never a full-bleed gradient. It
 * dims on the dark theme and is absent in high contrast.
 */
export function BrandGlow({ height = "60%" }: BrandGlowProps): React.ReactNode {
  const theme = useTheme();
  const uid = useId().replace(/[^a-zA-Z0-9]/g, "");
  const peak = GLOW_OPACITY[theme.appearance];
  if (peak === 0) return null;
  const bloom = (id: string, color: string) => (
    <RadialGradient id={`${uid}${id}`} cx="50%" cy="50%" r="50%">
      <Stop offset="0" stopColor={color} stopOpacity={peak} />
      <Stop offset="1" stopColor={color} stopOpacity={0} />
    </RadialGradient>
  );
  return (
    <View
      pointerEvents="none"
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
      style={[styles.fill, { height }]}
    >
      <Svg
        width="100%"
        height="100%"
        viewBox="0 0 390 520"
        preserveAspectRatio="xMidYMin slice"
      >
        <Defs>
          {bloom("r", logoHex.red)}
          {bloom("c", logoHex.coral)}
          {bloom("b", logoHex.blue)}
        </Defs>
        <Circle cx="70" cy="110" r="230" fill={`url(#${uid}r)`} />
        <Circle cx="215" cy="190" r="200" fill={`url(#${uid}c)`} />
        <Circle cx="340" cy="120" r="240" fill={`url(#${uid}b)`} />
      </Svg>
    </View>
  );
}

const styles = StyleSheet.create({
  fill: { position: "absolute", top: 0, left: 0, right: 0 },
});
