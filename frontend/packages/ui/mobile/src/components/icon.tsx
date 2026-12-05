import React from "react";
import { View } from "react-native";
import { ICONS, type IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { textToneColor, type TextTone } from "./text";

export interface IconProps {
  readonly name: IconName;
  readonly size?: number;
  readonly tone?: TextTone;
  /** Explicit colour (a theme colour); wins over `tone`. */
  readonly color?: string;
  readonly strokeWidth?: number;
  /** Names the icon for screen readers; without it the icon is decorative. */
  readonly accessibilityLabel?: string;
}

export function Icon({
  name,
  size = 20,
  tone = "muted",
  color,
  strokeWidth = 2,
  accessibilityLabel,
}: IconProps): React.ReactNode {
  const theme = useTheme();
  const Glyph = ICONS[name];
  const glyph = (
    <Glyph
      size={size}
      color={color ?? textToneColor(theme, tone)}
      strokeWidth={strokeWidth}
    />
  );
  if (!accessibilityLabel) {
    return (
      <View
        accessibilityElementsHidden
        importantForAccessibility="no-hide-descendants"
      >
        {glyph}
      </View>
    );
  }
  return (
    <View
      accessible
      accessibilityRole="image"
      accessibilityLabel={accessibilityLabel}
    >
      {glyph}
    </View>
  );
}
