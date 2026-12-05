import React, { type ReactNode } from "react";
import { StyleSheet, View } from "react-native";
import { fontFamilyFor, type Theme } from "../theme/theme";
import { useTheme } from "../theme/theme-provider";
import { Icon } from "./icon";
import { NotrelixLoader } from "./notrelix-loader";
import { PressableScale } from "./pressable-scale";
import { Text, type TextTone } from "./text";
import type { IconName } from "../icons/icon-set";

export type ButtonVariant =
  | "primary"
  | "secondary"
  | "ghost"
  | "danger"
  /** The system sign-in button: dark on light themes, light on dark ones. */
  | "inverse";

export interface ButtonProps {
  readonly title: string;
  readonly onPress?: () => void;
  readonly variant?: ButtonVariant;
  readonly loading?: boolean;
  readonly disabled?: boolean;
  readonly icon?: IconName;
  /** Custom leading mark (a brand glyph); wins over `icon`. */
  readonly leading?: ReactNode;
  /** `lg` is the 52pt primary action of a form; `social` the 48pt outlined provider button. */
  readonly size?: "md" | "lg" | "social";
  /** Shown instead of `title` while `loading` ("Đang đăng nhập"). */
  readonly loadingTitle?: string;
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
    case "inverse":
      return {
        background: c.inverse,
        pressed: c.inverse,
        border: c.inverse,
        tone: "inverse",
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
  loadingTitle,
  fullWidth = true,
  accessibilityLabel,
  accessibilityHint,
  testID,
}: ButtonProps): React.ReactNode {
  const theme = useTheme();
  const v = buttonVariantStyle(theme, variant);
  const inactive = disabled || loading;
  const large = size === "lg";
  const social = size === "social";
  // A busy primary button darkens, like a pressed one, and shows the brand loader.
  const background = loading && variant === "primary" ? v.pressed : undefined;
  return (
    <PressableScale
      alignSelf={fullWidth ? "stretch" : "auto"}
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
          minHeight: large ? 52 : social ? 48 : theme.sizes.touchTarget,
          borderRadius: large
            ? theme.radius.xl
            : social
              ? theme.radius.xl - 2
              : theme.radius.md,
          paddingHorizontal: theme.spacing[4],
          borderWidth: theme.borderWidth.control,
          backgroundColor:
            background ?? (pressed && !inactive ? v.pressed : v.background),
          borderColor: v.border,
          opacity: disabled ? 0.5 : 1,
        },
      ]}
    >
      <View style={[styles.content, { gap: theme.spacing[2] }]}>
        {loading ? (
          <NotrelixLoader
            width={29}
            tone={
              variant === "primary" || variant === "danger"
                ? "onAccent"
                : "brand"
            }
          />
        ) : leading ? (
          leading
        ) : icon ? (
          <Icon name={icon} size={18} tone={v.tone} />
        ) : null}
        <Text
          variant="label"
          tone={v.tone}
          numberOfLines={1}
          style={
            large
              ? {
                  fontSize: 17,
                  lineHeight: 24,
                  fontFamily: fontFamilyFor("sans", "600"),
                }
              : social
                ? { fontSize: 15, lineHeight: 22 }
                : undefined
          }
        >
          {loading && loadingTitle ? loadingTitle : title}
        </Text>
      </View>
    </PressableScale>
  );
}

const styles = StyleSheet.create({
  base: { alignItems: "center", justifyContent: "center" },
  content: { flexDirection: "row", alignItems: "center" },
});
