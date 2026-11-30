import React, { type ReactNode } from "react";
import { ActivityIndicator, Pressable, StyleSheet, View } from "react-native";
import type { Theme } from "../theme/theme";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";
import { Text, type TextTone } from "./text";
import type { IconName } from "../icons/icon-set";

export type ButtonVariant = "primary" | "secondary" | "ghost" | "danger";

export interface ButtonProps {
  readonly title: string;
  readonly onPress?: () => void;
  readonly variant?: ButtonVariant;
  readonly loading?: boolean;
  readonly disabled?: boolean;
  readonly icon?: IconName;
  /** Custom leading mark (a brand glyph); wins over `icon`. */
  readonly leading?: ReactNode;
  /** `lg` is the 52pt primary action of a form. */
  readonly size?: "md" | "lg";
  /** Stretch to the container width (the default for forms and sheets). */
  readonly fullWidth?: boolean;
  readonly accessibilityLabel?: string;
  readonly accessibilityHint?: string;
  readonly testID?: string;
}

interface VariantStyle {
  readonly background: string;
  readonly pressed: string;
  readonly border: string;
  readonly tone: TextTone;
}

export function buttonVariantStyle(
  theme: Theme,
  variant: ButtonVariant,
): VariantStyle {
  const c = theme.colors;
  switch (variant) {
    case "primary":
      return {
        background: c.accent,
        pressed: c.accentInk,
        border: c.accent,
        tone: "onAccent",
      };
    case "danger":
      return {
        background: c.danger,
        pressed: c.dangerText,
        border: c.danger,
        tone: "onAccent",
      };
    case "secondary":
      return {
        background: c.panel,
        pressed: c.hover,
        border: c.lineStrong,
        tone: "default",
      };
    case "ghost":
      return {
        background: "transparent",
        pressed: c.hover,
        border: "transparent",
        tone: "accent",
      };
  }
}

export function Button({
  title,
  onPress,
  variant = "primary",
  loading = false,
  disabled = false,
  icon,
  leading,
  size = "md",
  fullWidth = true,
  accessibilityLabel,
  accessibilityHint,
  testID,
}: ButtonProps): React.ReactNode {
  const theme = useTheme();
  const v = buttonVariantStyle(theme, variant);
  const inactive = disabled || loading;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={accessibilityLabel ?? title}
      accessibilityHint={accessibilityHint}
      accessibilityState={{ disabled: inactive, busy: loading }}
      disabled={inactive}
      onPress={onPress}
      testID={testID}
      style={({ pressed }) => [
        styles.base,
        {
          minHeight: size === "lg" ? 52 : theme.sizes.touchTarget,
          borderRadius: theme.radius.md,
          paddingHorizontal: theme.spacing[4],
          borderWidth: theme.borderWidth.control,
          backgroundColor: pressed && !inactive ? v.pressed : v.background,
          borderColor: v.border,
          alignSelf: fullWidth ? "stretch" : "auto",
          opacity: disabled ? 0.5 : 1,
        },
      ]}
    >
      <View style={[styles.content, { gap: theme.spacing[2] }]}>
        {loading ? (
          <ActivityIndicator color={theme.colors.onAccent} />
        ) : leading ? (
          leading
        ) : icon ? (
          <Icon name={icon} size={18} tone={v.tone} />
        ) : null}
        <Text variant="label" tone={v.tone} numberOfLines={1}>
          {title}
        </Text>
      </View>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  base: { alignItems: "center", justifyContent: "center" },
  content: { flexDirection: "row", alignItems: "center" },
});
