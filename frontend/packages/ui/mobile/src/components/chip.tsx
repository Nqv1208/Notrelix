import React from "react";
import { Pressable } from "react-native";
import type { IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";
import { Text } from "./text";

export interface ChipProps {
  readonly label: string;
  readonly selected?: boolean;
  readonly disabled?: boolean;
  readonly icon?: IconName;
  readonly onPress?: () => void;
  readonly testID?: string;
}

/** Filter / choice control. 32pt drawn, 44pt hit area through `hitSlop`. */
export function Chip({
  label,
  selected = false,
  disabled = false,
  icon,
  onPress,
  testID,
}: ChipProps): React.ReactNode {
  const theme = useTheme();
  const height = 32;
  const slop = (theme.sizes.touchTarget - height) / 2;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      accessibilityState={{ selected, disabled }}
      disabled={disabled}
      onPress={onPress}
      hitSlop={{ top: slop, bottom: slop, left: 4, right: 4 }}
      testID={testID}
      style={({ pressed }) => ({
        height,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[1],
        paddingHorizontal: theme.spacing[3],
        borderRadius: theme.radius.full,
        borderWidth: theme.borderWidth.control,
        borderColor: selected ? theme.colors.accent : theme.colors.lineStrong,
        backgroundColor: selected
          ? theme.colors.accentSoft
          : pressed
            ? theme.colors.hover
            : theme.colors.panel,
        opacity: disabled ? 0.5 : 1,
      })}
    >
      {icon ? (
        <Icon name={icon} size={14} tone={selected ? "accent" : "muted"} />
      ) : null}
      <Text variant="compact" tone={selected ? "accent" : "default"}>
        {label}
      </Text>
    </Pressable>
  );
}
