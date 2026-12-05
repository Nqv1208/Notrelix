import React, { type ReactNode } from "react";
import { Pressable, View } from "react-native";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";
import { Text } from "./text";

export interface ListRowProps {
  readonly title: string;
  readonly subtitle?: string;
  readonly leading?: ReactNode;
  readonly trailing?: ReactNode;
  /** Show a disclosure chevron after `trailing` (navigates on press). */
  readonly chevron?: boolean;
  readonly selected?: boolean;
  readonly disabled?: boolean;
  readonly onPress?: () => void;
  readonly onLongPress?: () => void;
  readonly accessibilityLabel?: string;
  readonly accessibilityHint?: string;
  /** Screen-reader actions (e.g. from `SwipeableRow`); see `accessibilityActionsFor`. */
  readonly accessibilityActions?: readonly { name: string; label: string }[];
  readonly onAccessibilityAction?: (event: {
    nativeEvent: { actionName: string };
  }) => void;
  readonly testID?: string;
}

export function ListRow({
  title,
  subtitle,
  leading,
  trailing,
  chevron = false,
  selected = false,
  disabled = false,
  onPress,
  onLongPress,
  accessibilityLabel,
  accessibilityHint,
  accessibilityActions,
  onAccessibilityAction,
  testID,
}: ListRowProps): React.ReactNode {
  const theme = useTheme();
  const interactive = Boolean(onPress || onLongPress);
  return (
    <Pressable
      accessibilityRole={interactive ? "button" : undefined}
      accessibilityLabel={
        accessibilityLabel ?? (subtitle ? `${title}, ${subtitle}` : title)
      }
      accessibilityHint={accessibilityHint}
      accessibilityActions={accessibilityActions as never}
      onAccessibilityAction={onAccessibilityAction}
      accessibilityState={{ disabled, selected }}
      disabled={disabled || !interactive}
      onPress={onPress}
      onLongPress={onLongPress}
      testID={testID}
      style={({ pressed }) => ({
        minHeight: subtitle ? 56 : theme.sizes.touchTarget + 4,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
        backgroundColor: selected
          ? theme.colors.accentSoft
          : pressed
            ? theme.colors.hover
            : theme.colors.panel,
        opacity: disabled ? 0.5 : 1,
      })}
    >
      {leading}
      <View style={{ flex: 1, gap: 2 }}>
        <Text variant="subheading" numberOfLines={2}>
          {title}
        </Text>
        {subtitle ? (
          <Text variant="metadata" tone="meta" numberOfLines={2}>
            {subtitle}
          </Text>
        ) : null}
      </View>
      {trailing}
      {chevron ? <Icon name="ChevronRight" size={18} tone="meta" /> : null}
    </Pressable>
  );
}
