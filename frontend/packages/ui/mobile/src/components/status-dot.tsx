import React from "react";
import { View } from "react-native";
import type { WorkStatusId } from "@notrelix/ui-tokens";
import { useTheme } from "../theme/theme-provider";

export interface StatusDotProps {
  readonly status: WorkStatusId;
  readonly size?: number;
  /** Spoken status ("Đang làm"); without it the dot is decorative. */
  readonly accessibilityLabel?: string;
}

export function StatusDot({
  status,
  size = 10,
  accessibilityLabel,
}: StatusDotProps): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessible={Boolean(accessibilityLabel)}
      accessibilityLabel={accessibilityLabel}
      importantForAccessibility={accessibilityLabel ? "yes" : "no"}
      style={{
        width: size,
        height: size,
        borderRadius: size / 2,
        backgroundColor: theme.colors.workStatus[status].fill,
      }}
    />
  );
}
