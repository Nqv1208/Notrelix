import React from "react";
import { Pressable, View } from "react-native";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export interface SectionHeaderProps {
  readonly title: string;
  /** Count shown after the title ("Quá hạn 3"). */
  readonly count?: number;
  readonly action?: { readonly label: string; readonly onPress: () => void };
}

export function SectionHeader({
  title,
  count,
  action,
}: SectionHeaderProps): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      style={{
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        paddingHorizontal: theme.spacing[4],
        paddingTop: theme.spacing[4],
        paddingBottom: theme.spacing[2],
      }}
    >
      <View
        accessible
        accessibilityRole="header"
        accessibilityLabel={count === undefined ? title : `${title}, ${count}`}
        style={{
          flexDirection: "row",
          alignItems: "baseline",
          gap: theme.spacing[2],
        }}
      >
        <Text variant="label" tone="muted" accessibilityRole="none">
          {title}
        </Text>
        {count === undefined ? null : (
          <Text variant="metadata" tone="meta" accessibilityRole="none">
            {count}
          </Text>
        )}
      </View>
      {action ? (
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={action.label}
          onPress={action.onPress}
          hitSlop={{ top: 12, bottom: 12, left: 12, right: 12 }}
          style={{
            minHeight: theme.sizes.touchTarget,
            justifyContent: "center",
          }}
        >
          <Text variant="label" tone="accent">
            {action.label}
          </Text>
        </Pressable>
      ) : null}
    </View>
  );
}
