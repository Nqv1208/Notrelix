import React from "react";
import { View } from "react-native";
import { Skeleton, Text, useTheme } from "@notrelix/ui-mobile";

/** Gray rows while the first read is on its way. */
export function RowsSkeleton({
  rows = 5,
}: {
  readonly rows?: number;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityLabel="Đang tải"
      accessibilityRole="progressbar"
      style={{ padding: theme.spacing[4], gap: theme.spacing[5] }}
    >
      {Array.from({ length: rows }, (_, i) => (
        <View key={i} style={{ flexDirection: "row", gap: theme.spacing[3] }}>
          <Skeleton width={22} height={22} radius={11} />
          <View style={{ flex: 1, gap: theme.spacing[2] }}>
            <Skeleton width="80%" height={16} />
            <Skeleton width="45%" height={12} />
          </View>
        </View>
      ))}
    </View>
  );
}

export function SectionLabel({
  title,
  count,
  tone = "muted",
}: {
  readonly title: string;
  readonly count?: number;
  readonly tone?: "muted" | "danger";
}): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessible
      accessibilityRole="header"
      accessibilityLabel={count === undefined ? title : `${title}, ${count}`}
      style={{
        flexDirection: "row",
        alignItems: "baseline",
        gap: theme.spacing[2],
        paddingHorizontal: theme.spacing[4],
        paddingTop: theme.spacing[4],
        paddingBottom: theme.spacing[2],
      }}
    >
      <Text variant="label" tone={tone} accessibilityRole="none">
        {title}
      </Text>
      {count !== undefined ? (
        <Text variant="label" tone={tone} accessibilityRole="none">
          {count}
        </Text>
      ) : null}
    </View>
  );
}

/** HH:mm of an epoch time, for "cập nhật lúc". */
export function clockText(time: number): string {
  const date = new Date(time);
  const two = (n: number) => String(n).padStart(2, "0");
  return `${two(date.getHours())}:${two(date.getMinutes())}`;
}
