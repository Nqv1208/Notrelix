import React from "react";
import { View } from "react-native";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export interface BadgeProps {
  readonly count: number;
  /** Spoken name, e.g. "Hộp thư chưa đọc"; the count is appended. */
  readonly label?: string;
  readonly tone?: "accent" | "danger" | "neutral";
  /** Counts above this show as "99+". */
  readonly max?: number;
}

export function badgeText(count: number, max: number): string {
  return count > max ? `${max}+` : String(count);
}

export function Badge({
  count,
  label,
  tone = "accent",
  max = 99,
}: BadgeProps): React.ReactNode {
  const theme = useTheme();
  if (count <= 0) return null;
  const text = badgeText(count, max);
  const fill = {
    accent: theme.colors.accent,
    danger: theme.colors.danger,
    neutral: theme.colors.inverse,
  }[tone];
  return (
    <View
      accessible
      accessibilityLabel={label ? `${label}: ${count}` : String(count)}
      style={{
        minWidth: 20,
        height: 20,
        paddingHorizontal: 6,
        borderRadius: theme.radius.full,
        alignItems: "center",
        justifyContent: "center",
        backgroundColor: fill,
      }}
    >
      <Text
        variant="metadata"
        tone="onAccent"
        style={{
          color:
            tone === "neutral" ? theme.colors.onInverse : theme.colors.onAccent,
        }}
      >
        {text}
      </Text>
    </View>
  );
}
