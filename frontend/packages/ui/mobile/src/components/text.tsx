import React from "react";
import {
  Text as NativeText,
  type StyleProp,
  type TextProps as NativeTextProps,
  type TextStyle,
} from "react-native";
import type { TextRoleName } from "@notrelix/ui-tokens";
import {
  DENSE_FONT_SCALE_CAP,
  isDenseTextRole,
  type Theme,
} from "../theme/theme";
import { useTheme } from "../theme/theme-provider";

export type TextTone =
  | "default"
  | "muted"
  | "meta"
  | "accent"
  | "danger"
  | "success"
  | "warning"
  | "onAccent"
  | "inverse"
  | "disabled";

export function textToneColor(theme: Theme, tone: TextTone): string {
  const c = theme.colors;
  return {
    default: c.text,
    muted: c.textMuted,
    meta: c.textMeta,
    accent: c.accentInk,
    danger: c.dangerText,
    success: c.successText,
    warning: c.warningText,
    onAccent: c.onAccent,
    inverse: c.onInverse,
    disabled: c.textDisabled,
  }[tone];
}

/** Roles that name a section of the screen; screen readers announce them as headers. */
const HEADER_ROLES: ReadonlySet<TextRoleName> = new Set([
  "display",
  "page-title",
  "section-heading",
  "greeting",
  "empty-title",
  "list-title",
  "account-title",
]);

export interface TextProps extends Omit<NativeTextProps, "style"> {
  /** Token text role; chooses family, size, line height and tracking. */
  readonly variant?: TextRoleName;
  readonly tone?: TextTone;
  readonly style?: StyleProp<TextStyle>;
}

export function Text({
  variant = "body",
  tone = "default",
  style,
  accessibilityRole,
  maxFontSizeMultiplier,
  ...rest
}: TextProps): React.ReactNode {
  const theme = useTheme();
  const role = theme.text[variant];
  return (
    <NativeText
      accessibilityRole={
        accessibilityRole ?? (HEADER_ROLES.has(variant) ? "header" : undefined)
      }
      maxFontSizeMultiplier={
        maxFontSizeMultiplier ??
        (isDenseTextRole(variant) ? DENSE_FONT_SCALE_CAP : undefined)
      }
      style={[
        {
          fontFamily: role.fontFamily,
          fontSize: role.fontSize,
          lineHeight: role.lineHeight,
          letterSpacing: role.letterSpacing,
          fontVariant: role.fontVariant,
          color: textToneColor(theme, tone),
        },
        style,
      ]}
      {...rest}
    />
  );
}
