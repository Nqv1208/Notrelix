import React from "react";
import { View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import type { IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";
import { PressableScale } from "./pressable-scale";
import { Text } from "./text";

export interface FabProps {
  /** Spoken name; also drawn beside the icon when `extended`. */
  readonly label: string;
  readonly onPress: () => void;
  readonly icon?: IconName;
  readonly extended?: boolean;
  /** Distance above the screen's bottom edge, e.g. the tab bar height. */
  readonly bottomOffset?: number;
}

/** Floating primary action in the thumb zone ("Thêm công việc"). */
export function Fab({
  label,
  onPress,
  icon = "Plus",
  extended = false,
  bottomOffset = 0,
}: FabProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  return (
    <View
      pointerEvents="box-none"
      style={{
        position: "absolute",
        right: theme.spacing[4],
        bottom: insets.bottom + bottomOffset + theme.spacing[4],
      }}
    >
      <PressableScale
        scaleTo={0.92}
        accessibilityRole="button"
        accessibilityLabel={label}
        onPress={onPress}
        style={({ pressed }) => ({
          minWidth: 56,
          height: 56,
          flexDirection: "row",
          alignItems: "center",
          justifyContent: "center",
          gap: theme.spacing[2],
          paddingHorizontal: extended ? theme.spacing[5] : 0,
          borderRadius: theme.radius.full,
          backgroundColor: pressed
            ? theme.colors.accentInk
            : theme.colors.accent,
          borderWidth: theme.borderWidth.control,
          borderColor: theme.colors.accent,
        })}
      >
        <Icon name={icon} size={24} tone="onAccent" />
        {extended ? (
          <Text variant="label" tone="onAccent">
            {label}
          </Text>
        ) : null}
      </PressableScale>
    </View>
  );
}
