import React from "react";
import { View } from "react-native";
import type { LucideIcon } from "lucide-react-native";
import ArrowLeftRight from "lucide-react-native/icons/arrow-left-right";
import ArrowUpRight from "lucide-react-native/icons/arrow-up-right";
import Globe from "lucide-react-native/icons/globe";
import History from "lucide-react-native/icons/history";
import CircleQuestionMark from "lucide-react-native/icons/circle-question-mark";
import Palette from "lucide-react-native/icons/palette";
import Smartphone from "lucide-react-native/icons/smartphone";
import { useTheme } from "@notrelix/ui-mobile";

/** Glyphs only the shell uses; the shared set in ui-mobile stays as it is. */
const SHELL_ICONS = {
  ArrowLeftRight,
  ArrowUpRight,
  Globe,
  History,
  CircleQuestionMark,
  Palette,
  Smartphone,
} as const satisfies Record<string, LucideIcon>;

export type ShellIconName = keyof typeof SHELL_ICONS;

/** A plain grey glyph, hidden from screen readers: the row's text names it. */
export function ShellIcon({
  name,
  size = 20,
}: {
  readonly name: ShellIconName;
  readonly size?: number;
}): React.ReactNode {
  const theme = useTheme();
  const Glyph = SHELL_ICONS[name];
  return (
    <View
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
    >
      <Glyph size={size} color={theme.colors.textMuted} strokeWidth={2} />
    </View>
  );
}
