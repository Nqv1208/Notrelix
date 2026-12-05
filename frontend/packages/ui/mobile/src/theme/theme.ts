/**
 * Native theme generated from `@notrelix/ui-tokens`. Every colour, size and
 * text style is derived from token values (OKLCH to sRGB through `toHex`);
 * nothing here is hand-typed. Five themes match the design canvas boards.
 *
 * Pure: no React, no react-native, so it runs under any test harness.
 */
import {
  IDENTITY_IDS,
  WORK_STATUS_IDS,
  fontSizeDense,
  fontSizeScale,
  radius as radiusTokens,
  resolveSemanticColors,
  sizes as sizeTokens,
  spacing as spacingTokens,
  textRoles,
  toSrgb,
  weights,
  type AccentId,
  type IdentityId,
  type Oklch,
  type TextRoleName,
  type ThemeAppearance,
  type WorkStatusId,
} from "@notrelix/ui-tokens";

export const THEME_IDS = [
  "lam",
  "san-ho",
  "xo-thom",
  "dem",
  "tuong-phan-cao",
] as const;
export type ThemeId = (typeof THEME_IDS)[number];

/** Board name (Acc-Appearance-M), token appearance and accent per theme. */
export const THEME_SPECS: Record<
  ThemeId,
  { name: string; appearance: ThemeAppearance; accent: AccentId }
> = {
  lam: { name: "Lam Notrelix", appearance: "light", accent: "blue" },
  "san-ho": { name: "San hô", appearance: "light", accent: "coral" },
  "xo-thom": { name: "Xô thơm", appearance: "light", accent: "sage" },
  dem: { name: "Đêm", appearance: "dark", accent: "blue" },
  "tuong-phan-cao": {
    name: "Tương phản cao",
    appearance: "high-contrast",
    accent: "blue",
  },
};

export const DEFAULT_THEME_ID: ThemeId = "lam";
/** Theme used when the system is dark and the user has not chosen one. */
export const SYSTEM_DARK_THEME_ID: ThemeId = "dem";

/** `#rrggbb`, or `rgba()` when the token carries alpha (scrims). */
export function toNativeColor(color: Oklch): string {
  const [r, g, b] = toSrgb(color).map((c) => Math.round(c * 255)) as [
    number,
    number,
    number,
  ];
  if (color.alpha === undefined || color.alpha === 1) {
    return `#${[r, g, b].map((c) => c.toString(16).padStart(2, "0")).join("")}`;
  }
  return `rgba(${r}, ${g}, ${b}, ${Math.round(color.alpha * 1000) / 1000})`;
}

/** Semantic token role behind each native colour role. */
const COLOR_ROLES = {
  canvas: "surface-canvas",
  sidebar: "surface-sidebar",
  panel: "surface-panel",
  raised: "surface-raised",
  subtle: "secondary",
  hover: "state-hover",
  hoverStrong: "state-hover-strong",
  border: "border",
  input: "input",
  line: "line",
  lineStrong: "line-strong",
  text: "foreground",
  textMuted: "text-muted",
  textMeta: "meta-foreground",
  textDisabled: "state-disabled-foreground",
  disabled: "state-disabled",
  accent: "primary",
  onAccent: "primary-foreground",
  accentInk: "brand-ink",
  accentSoft: "brand-subtle",
  onAccentSoft: "brand-subtle-foreground",
  ring: "focus-ring",
  danger: "danger",
  onDanger: "danger-foreground",
  dangerText: "danger-text",
  dangerSoft: "danger-subtle",
  onDangerSoft: "danger-subtle-foreground",
  success: "success",
  onSuccess: "success-foreground",
  successText: "success-text",
  successSoft: "success-subtle",
  onSuccessSoft: "success-subtle-foreground",
  warning: "warning",
  onWarning: "warning-foreground",
  warningText: "warning-text",
  warningSoft: "warning-subtle",
  onWarningSoft: "warning-subtle-foreground",
  info: "info",
  onInfo: "info-foreground",
  infoText: "info-text",
  infoSoft: "info-subtle",
  onInfoSoft: "info-subtle-foreground",
  inverse: "inverse-surface",
  onInverse: "inverse-foreground",
  scrim: "modal-scrim",
  priorityHigh: "priority-high",
  priorityHighText: "priority-high-text",
} as const;

export type ThemeColorRole = keyof typeof COLOR_ROLES;

export interface WorkStatusColors {
  readonly fill: string;
  readonly text: string;
  readonly lane: string;
}

export interface ThemeColors extends Record<ThemeColorRole, string> {
  readonly workStatus: Readonly<Record<WorkStatusId, WorkStatusColors>>;
  readonly identity: Readonly<
    Record<IdentityId, { readonly fill: string; readonly onFill: string }>
  >;
}

export interface ThemeTextStyle {
  readonly fontFamily: string;
  readonly fontSize: number;
  readonly lineHeight: number;
  /** Shipped weight; the family name already encodes it, so it is not applied as `fontWeight`. */
  readonly weight: "400" | "500" | "600" | "700";
  readonly letterSpacing: number;
  readonly fontVariant?: ["tabular-nums"];
}

/** Dynamic Type cap for dense text (chips, pills, metadata); body scales fully. */
export const DENSE_FONT_SCALE_CAP = 1.3;
/** Roles whose font size is at or below this many px are dense. */
const DENSE_MAX_PX = 13;

export interface Theme {
  readonly id: ThemeId;
  readonly name: string;
  readonly appearance: ThemeAppearance;
  readonly dark: boolean;
  readonly colors: ThemeColors;
  /** Spacing scale in px, keyed by the token step (1 = 4px). */
  readonly spacing: Readonly<Record<keyof typeof spacingTokens, number>>;
  readonly radius: Readonly<Record<keyof typeof radiusTokens, number>>;
  readonly sizes: {
    readonly touchTarget: number;
    readonly controlSm: number;
    readonly controlMd: number;
    readonly controlLg: number;
    readonly row: number;
  };
  /** 1px hairline; the high-contrast theme draws control borders at 2px. */
  readonly borderWidth: { readonly hairline: number; readonly control: number };
  readonly text: Readonly<Record<TextRoleName, ThemeTextStyle>>;
}

const REM = 16;

function remToPx(value: string | number): number {
  return typeof value === "number" ? value * REM : parseFloat(value) * REM;
}

function mapRecord<K extends string, V, R>(
  record: Record<K, V>,
  map: (value: V, key: K) => R,
): Record<K, R> {
  return Object.fromEntries(
    Object.entries(record).map(([key, value]) => [
      key,
      map(value as V, key as K),
    ]),
  ) as Record<K, R>;
}

/**
 * Be Vietnam Pro ships 400/500/600/700. Token weights between steps (650)
 * round down to the nearest shipped weight.
 */
function nativeWeight(weight: number): ThemeTextStyle["weight"] {
  if (weight >= weights.bold) return "700";
  if (weight >= weights.semibold) return "600";
  if (weight >= weights.medium) return "500";
  return "400";
}

/** Font family name per family and weight, as registered by the fonts loader. */
export function fontFamilyFor(
  family: "sans" | "mono",
  weight: ThemeTextStyle["weight"],
): string {
  if (family === "mono")
    return weight === "400"
      ? "IBMPlexMono_400Regular"
      : "IBMPlexMono_500Medium";
  return {
    "400": "BeVietnamPro_400Regular",
    "500": "BeVietnamPro_500Medium",
    "600": "BeVietnamPro_600SemiBold",
    "700": "BeVietnamPro_700Bold",
  }[weight];
}

function textStyles(): Record<TextRoleName, ThemeTextStyle> {
  const scale: Record<string, number> = { ...fontSizeScale, ...fontSizeDense };
  return mapRecord(textRoles, (role) => {
    const fontSize = Math.round(scale[role.size]! * REM * 100) / 100;
    const weight = nativeWeight(role.weight);
    const style: ThemeTextStyle = {
      fontFamily: fontFamilyFor(role.family, weight),
      fontSize,
      lineHeight: Math.round(role.lineHeight * REM * 100) / 100,
      weight,
      letterSpacing:
        Math.round(parseFloat(role.letterSpacing) * fontSize * 100) / 100,
      ...("tabular" in role && role.tabular
        ? { fontVariant: ["tabular-nums"] as ["tabular-nums"] }
        : {}),
    };
    return style;
  });
}

/** True when a role is chrome-dense and its Dynamic Type growth is capped. */
export function isDenseTextRole(role: TextRoleName): boolean {
  const scale: Record<string, number> = { ...fontSizeScale, ...fontSizeDense };
  return scale[textRoles[role].size]! * REM <= DENSE_MAX_PX;
}

const themeCache = new Map<ThemeId, Theme>();

export function buildTheme(id: ThemeId): Theme {
  const cached = themeCache.get(id);
  if (cached) return cached;
  const { name, appearance, accent } = THEME_SPECS[id];
  const resolved = resolveSemanticColors(appearance, accent);
  const pick = (role: string): string => {
    const color = resolved[role];
    if (!color) throw new Error(`Missing token role "${role}" for theme ${id}`);
    return toNativeColor(color);
  };

  const flat = mapRecord(COLOR_ROLES, (role) => pick(role)) as Record<
    ThemeColorRole,
    string
  >;
  const colors: ThemeColors = {
    ...flat,
    workStatus: Object.fromEntries(
      WORK_STATUS_IDS.map((status) => [
        status,
        {
          fill: pick(`work-status-${status}`),
          text: pick(`work-status-${status}-text`),
          lane: pick(`work-status-${status}-lane`),
        },
      ]),
    ) as Record<WorkStatusId, WorkStatusColors>,
    identity: Object.fromEntries(
      IDENTITY_IDS.map((tone) => [
        tone,
        {
          fill: pick(`identity-${tone}`),
          onFill: pick(`identity-${tone}-foreground`),
        },
      ]),
    ) as ThemeColors["identity"],
  };

  const theme: Theme = {
    id,
    name,
    appearance,
    dark: appearance === "dark",
    colors,
    spacing: mapRecord(spacingTokens, remToPx) as Theme["spacing"],
    radius: mapRecord(radiusTokens, (value) =>
      value === "9999px" ? 9999 : remToPx(value),
    ) as Theme["radius"],
    sizes: {
      touchTarget: remToPx(sizeTokens["touch-target"]),
      controlSm: remToPx(sizeTokens["control-sm"]),
      controlMd: remToPx(sizeTokens["control-md"]),
      controlLg: remToPx(sizeTokens["control-lg"]),
      row: remToPx(sizeTokens.row),
    },
    borderWidth: {
      hairline: 1,
      control: appearance === "high-contrast" ? 2 : 1,
    },
    text: textStyles(),
  };
  themeCache.set(id, theme);
  return theme;
}

export const themes: Readonly<Record<ThemeId, Theme>> = Object.fromEntries(
  THEME_IDS.map((id) => [id, buildTheme(id)]),
) as Record<ThemeId, Theme>;
