import React from "react";
import { Pressable, ScrollView, View } from "react-native";
import type { WorkStatusId } from "@notrelix/ui-tokens";
import { useTheme } from "../theme/theme-provider";
import { StatusDot } from "./status-dot";
import { Text } from "./text";

export interface LaneTab {
  readonly key: string;
  readonly label: string;
  readonly count?: number;
  readonly status?: WorkStatusId;
}

export interface LaneTabsProps {
  readonly lanes: readonly LaneTab[];
  readonly activeKey: string;
  readonly onChange: (key: string) => void;
  /** Names the tab list ("Cột trạng thái"). */
  readonly accessibilityLabel: string;
}

/** Status lanes of a Kanban board, one lane per screen. */
export function LaneTabs({
  lanes,
  activeKey,
  onChange,
  accessibilityLabel,
}: LaneTabsProps): React.ReactNode {
  const theme = useTheme();
  return (
    <ScrollView
      horizontal
      showsHorizontalScrollIndicator={false}
      accessibilityRole="tablist"
      accessibilityLabel={accessibilityLabel}
      contentContainerStyle={{
        paddingHorizontal: theme.spacing[4],
        gap: theme.spacing[2],
      }}
    >
      {lanes.map((lane) => {
        const selected = lane.key === activeKey;
        return (
          <Pressable
            key={lane.key}
            accessibilityRole="tab"
            accessibilityLabel={
              lane.count === undefined
                ? lane.label
                : `${lane.label}, ${lane.count}`
            }
            accessibilityState={{ selected }}
            onPress={() => {
              if (!selected) onChange(lane.key);
            }}
            style={{
              minHeight: theme.sizes.touchTarget,
              flexDirection: "row",
              alignItems: "center",
              gap: theme.spacing[2],
              paddingHorizontal: theme.spacing[3],
              borderBottomWidth: 2,
              borderBottomColor: selected ? theme.colors.accent : "transparent",
            }}
          >
            {lane.status ? <StatusDot status={lane.status} /> : null}
            <Text variant="nav" tone={selected ? "default" : "muted"}>
              {lane.label}
            </Text>
            {lane.count === undefined ? null : (
              <View
                style={{
                  paddingHorizontal: 6,
                  borderRadius: theme.radius.full,
                  backgroundColor: theme.colors.subtle,
                }}
              >
                <Text variant="metadata" tone="meta">
                  {lane.count}
                </Text>
              </View>
            )}
          </Pressable>
        );
      })}
    </ScrollView>
  );
}
