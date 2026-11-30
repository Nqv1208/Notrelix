import React from "react";
import { View } from "react-native";
import { Icon, useTheme } from "@notrelix/ui-mobile";
import type {
  WorkBucketDto,
  WorkPriorityDto,
} from "@notrelix/work-management-state";
import { copy } from "../copy";

/** The status of an item as the boards draw it: empty ring, half ring, dashed pause ring, check. */
export function StatusGlyph({
  bucket,
  size = 22,
}: {
  readonly bucket: WorkBucketDto;
  readonly size?: number;
}): React.ReactNode {
  const theme = useTheme();
  const colors = theme.colors.workStatus[bucket];
  const ring = {
    width: size,
    height: size,
    borderRadius: size / 2,
    borderWidth: 2,
    borderColor: colors.fill,
    alignItems: "center" as const,
    justifyContent: "center" as const,
  };
  return (
    <View
      accessible
      accessibilityRole="image"
      accessibilityLabel={copy.status[bucket]}
    >
      {bucket === "done" ? (
        <View style={{ ...ring, backgroundColor: colors.fill }}>
          <Icon
            name="Check"
            size={size - 8}
            color={theme.colors.onSuccess}
            strokeWidth={3}
          />
        </View>
      ) : bucket === "doing" ? (
        <View style={ring}>
          <View
            style={{
              width: (size - 4) / 2,
              height: size - 4,
              marginLeft: (size - 4) / 2,
              borderTopRightRadius: size,
              borderBottomRightRadius: size,
              backgroundColor: colors.fill,
            }}
          />
        </View>
      ) : bucket === "review" ? (
        <View
          style={{
            ...ring,
            borderStyle: "dashed",
            gap: 2,
            flexDirection: "row",
          }}
        >
          <View
            style={{
              width: 2,
              height: size / 2.4,
              backgroundColor: colors.fill,
            }}
          />
          <View
            style={{
              width: 2,
              height: size / 2.4,
              backgroundColor: colors.fill,
            }}
          />
        </View>
      ) : (
        <View style={ring} />
      )}
    </View>
  );
}

const BARS: Record<WorkPriorityDto, number> = {
  urgent: 3,
  high: 3,
  medium: 2,
  low: 1,
};

/** Priority as three rising bars; the filled ones carry the priority colour. */
export function PriorityBars({
  priority,
}: {
  readonly priority: WorkPriorityDto;
}): React.ReactNode {
  const theme = useTheme();
  const on = {
    urgent: theme.colors.danger,
    high: theme.colors.priorityHigh,
    medium: theme.colors.warning,
    low: theme.colors.textMeta,
  }[priority];
  const filled = BARS[priority];
  return (
    <View
      accessible
      accessibilityRole="image"
      accessibilityLabel={`Ưu tiên ${copy.priority[priority].toLowerCase()}`}
      style={{
        flexDirection: "row",
        alignItems: "flex-end",
        gap: 2,
        height: 14,
      }}
    >
      {[1, 2, 3].map((n) => (
        <View
          key={n}
          style={{
            width: 4,
            height: 4 + n * 3,
            borderRadius: 1,
            backgroundColor: n <= filled ? on : theme.colors.lineStrong,
          }}
        />
      ))}
    </View>
  );
}
