import { useMemo } from "react";
import type { ColorToken, HighlightToken } from "@notrelix/docs-core";
import { useTheme, type Theme } from "@notrelix/ui-mobile";

/** Reading colours of a document, taken from the active native theme. */
export interface DocColors {
  readonly text: string;
  readonly muted: string;
  readonly line: string;
  readonly codeBackground: string;
  readonly link: string;
  /** Page and sheet background. */
  readonly surface: string;
  readonly textColors: Readonly<Record<ColorToken, string>>;
  readonly highlights: Readonly<Record<HighlightToken, string>>;
  readonly callouts: Readonly<
    Record<"info" | "success" | "warning" | "danger" | "neutral", string>
  >;
}

export function docColors(theme: Theme): DocColors {
  const c = theme.colors;
  return {
    text: c.text,
    muted: c.textMuted,
    line: c.line,
    codeBackground: c.subtle,
    link: c.accentInk,
    surface: c.panel,
    textColors: {
      default: c.text,
      muted: c.textMuted,
      primary: c.accentInk,
      accent: c.infoText,
      success: c.successText,
      warning: c.warningText,
      danger: c.dangerText,
    },
    highlights: {
      none: "transparent",
      muted: c.subtle,
      accent: c.infoSoft,
      primary: c.accentSoft,
      success: c.successSoft,
      warning: c.warningSoft,
      danger: c.dangerSoft,
    },
    callouts: {
      info: c.infoSoft,
      success: c.successSoft,
      warning: c.warningSoft,
      danger: c.dangerSoft,
      neutral: c.subtle,
    },
  };
}

export function useDocColors(): DocColors {
  const theme = useTheme();
  return useMemo(() => docColors(theme), [theme]);
}
