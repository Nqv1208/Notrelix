import React from "react";
import { Pressable, View } from "react-native";
import { Text, hapticSelection, useTheme } from "@notrelix/ui-mobile";

/** A labelled on/off row ("Gửi cả vào kênh"); the whole row is the target. */
export function SwitchRow({
  label,
  value,
  onChange,
}: {
  readonly label: string;
  readonly value: boolean;
  readonly onChange: (value: boolean) => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="switch"
      accessibilityLabel={label}
      accessibilityState={{ checked: value }}
      onPress={() => {
        hapticSelection();
        onChange(!value);
      }}
      style={{
        minHeight: theme.sizes.touchTarget,
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        paddingHorizontal: theme.spacing[4],
      }}
    >
      <Text variant="body" tone="muted">
        {label}
      </Text>
      <View
        style={{
          width: 51,
          height: 31,
          borderRadius: 16,
          padding: 2,
          justifyContent: "center",
          backgroundColor: value
            ? theme.colors.accent
            : theme.colors.lineStrong,
        }}
      >
        <View
          style={{
            width: 27,
            height: 27,
            borderRadius: 14,
            backgroundColor: theme.colors.raised,
            alignSelf: value ? "flex-end" : "flex-start",
          }}
        />
      </View>
    </Pressable>
  );
}
