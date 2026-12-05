import React from "react";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";

export type Priority = "urgent" | "high" | "medium" | "low";

export const DEFAULT_PRIORITY_LABELS: Readonly<Record<Priority, string>> = {
  urgent: "Khẩn cấp",
  high: "Cao",
  medium: "Trung bình",
  low: "Thấp",
};

export interface PriorityIconProps {
  readonly priority: Priority;
  readonly size?: number;
  readonly labels?: Readonly<Record<Priority, string>>;
}

export function PriorityIcon({
  priority,
  size = 16,
  labels = DEFAULT_PRIORITY_LABELS,
}: PriorityIconProps): React.ReactNode {
  const theme = useTheme();
  const color = {
    urgent: theme.colors.danger,
    high: theme.colors.priorityHigh,
    medium: theme.colors.warning,
    low: theme.colors.textMeta,
  }[priority];
  return (
    <Icon
      name="Flag"
      size={size}
      color={color}
      accessibilityLabel={`Ưu tiên ${labels[priority].toLowerCase()}`}
    />
  );
}
