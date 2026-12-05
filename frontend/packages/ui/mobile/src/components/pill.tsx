import React from "react";
import { View } from "react-native";
import type { Theme } from "../theme/theme";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export type PillTone =
  "neutral" | "accent" | "success" | "warning" | "danger" | "info";

export function pillColors(
  theme: Theme,
  tone: PillTone,
): { background: string; foreground: string } {
  const c = theme.colors;
  return {
    neutral: { background: c.subtle, foreground: c.textMuted },
    accent: { background: c.accentSoft, foreground: c.onAccentSoft },
    success: { background: c.successSoft, foreground: c.onSuccessSoft },
    warning: { background: c.warningSoft, foreground: c.onWarningSoft },
    danger: { background: c.dangerSoft, foreground: c.onDangerSoft },
    info: { background: c.infoSoft, foreground: c.onInfoSoft },
  }[tone];
}

export interface PillProps {
  readonly label: string;
  readonly tone?: PillTone;
}

/** Static status label (not interactive); use `Chip` for a control. */
export function Pill({ label, tone = "neutral" }: PillProps): React.ReactNode {
  const theme = useTheme();
  const colors = pillColors(theme, tone);
  return (
    <View
      accessible
      accessibilityLabel={label}
      style={{
        alignSelf: "flex-start",
        paddingHorizontal: theme.spacing[2],
        paddingVertical: 2,
        borderRadius: theme.radius.full,
        backgroundColor: colors.background,
      }}
    >
      <Text variant="metadata" style={{ color: colors.foreground }}>
        {label}
      </Text>
    </View>
  );
}
