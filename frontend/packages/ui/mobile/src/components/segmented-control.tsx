import React from "react";
import { Pressable, View } from "react-native";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export interface SegmentOption<T extends string> {
  readonly value: T;
  readonly label: string;
}

export interface SegmentedControlProps<T extends string> {
  readonly options: readonly SegmentOption<T>[];
  readonly value: T;
  readonly onChange: (value: T) => void;
  /** Names the group for screen readers ("Chế độ xem"). */
  readonly accessibilityLabel: string;
}

export function SegmentedControl<T extends string>({
  options,
  value,
  onChange,
  accessibilityLabel,
}: SegmentedControlProps<T>): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityRole="tablist"
      accessibilityLabel={accessibilityLabel}
      style={{
        flexDirection: "row",
        padding: 2,
        borderRadius: theme.radius.md + 2,
        backgroundColor: theme.colors.subtle,
        borderWidth: theme.borderWidth.control,
        borderColor: theme.colors.line,
      }}
    >
      {options.map((option) => {
        const selected = option.value === value;
        return (
          <Pressable
            key={option.value}
            accessibilityRole="tab"
            accessibilityLabel={option.label}
            accessibilityState={{ selected }}
            onPress={() => {
              if (!selected) onChange(option.value);
            }}
            style={{
              flex: 1,
              minHeight: theme.sizes.touchTarget - 4,
              alignItems: "center",
              justifyContent: "center",
              borderRadius: theme.radius.md,
              backgroundColor: selected ? theme.colors.panel : "transparent",
              borderWidth: selected ? theme.borderWidth.control : 0,
              borderColor: theme.colors.lineStrong,
            }}
          >
            <Text variant="label" tone={selected ? "default" : "muted"}>
              {option.label}
            </Text>
          </Pressable>
        );
      })}
    </View>
  );
}
