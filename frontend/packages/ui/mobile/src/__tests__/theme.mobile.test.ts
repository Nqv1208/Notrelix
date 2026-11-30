import { describe, expect, it } from "vitest";
import {
  contrastRatio,
  fromHex,
  resolveSemanticColors,
  textRoles,
  toHex,
  type Oklch,
} from "@notrelix/ui-tokens";
import { resolveThemeId } from "../theme/theme-provider";
import {
  THEME_IDS,
  THEME_SPECS,
  buildTheme,
  isDenseTextRole,
  themes,
  toNativeColor,
  type Theme,
} from "../theme/theme";

const solid = (hex: string): Oklch => fromHex(hex);
const ratio = (a: string, b: string) => contrastRatio(solid(a), solid(b));

/** Every theme colour as a flat list of [path, value]. */
function flatColors(theme: Theme): [string, string][] {
  const out: [string, string][] = [];
  for (const [key, value] of Object.entries(theme.colors)) {
    if (typeof value === "string") out.push([key, value]);
    else
      for (const [k, v] of Object.entries(value))
        for (const [leaf, color] of Object.entries(v as object))
          out.push([`${key}.${k}.${leaf}`, color as string]);
  }
  return out;
}

describe("generated native themes", () => {
  it("has the five board themes", () => {
    expect(THEME_IDS).toEqual([
      "lam",
      "san-ho",
      "xo-thom",
      "dem",
      "tuong-phan-cao",
    ]);
    expect(THEME_IDS.map((id) => themes[id].name)).toEqual([
      "Lam Notrelix",
      "San hô",
      "Xô thơm",
      "Đêm",
      "Tương phản cao",
    ]);
  });

  it("maps each theme to a token appearance and accent", () => {
    expect(THEME_SPECS.dem.appearance).toBe("dark");
    expect(THEME_SPECS["tuong-phan-cao"].appearance).toBe("high-contrast");
    expect(THEME_SPECS["san-ho"].accent).toBe("coral");
    expect(THEME_SPECS["xo-thom"].accent).toBe("sage");
  });

  it("produces every role, as a colour, in every theme", () => {
    const reference = flatColors(themes.lam).map(([k]) => k);
    for (const id of THEME_IDS) {
      const colors = flatColors(themes[id]);
      expect(colors.map(([k]) => k)).toEqual(reference);
      for (const [path, value] of colors) {
        expect(value, `${id}.${path}`).toMatch(
          /^(#[0-9a-f]{6}|rgba\(\d+, \d+, \d+, [\d.]+\))$/,
        );
      }
    }
  });

  it("derives colours from tokens, not from typed values", () => {
    const blue = resolveSemanticColors("light", "blue");
    expect(themes.lam.colors.accent).toBe(toHex(blue.primary!));
    expect(themes.lam.colors.canvas).toBe(toHex(blue["surface-canvas"]!));
    const dark = resolveSemanticColors("dark", "blue");
    expect(themes.dem.colors.text).toBe(toHex(dark.foreground!));
    expect(themes["san-ho"].colors.accent).toBe(
      toHex(resolveSemanticColors("light", "coral").primary!),
    );
  });

  it("matches the board values it is meant to match", () => {
    expect(themes.lam.colors.canvas).toBe("#f7f8fa");
    expect(themes.lam.colors.sidebar).toBe("#eff1f4");
    expect(themes.lam.colors.text).toBe("#161a21");
    expect(themes.lam.colors.textMeta).toBe("#5f6875");
    expect(themes.lam.colors.accent).toBe("#1666cc");
    expect(themes.dem.colors.canvas).toBe("#0e1116");
  });

  it("keeps body text at 4.5:1 or better on every surface it sits on", () => {
    for (const id of THEME_IDS) {
      const { colors } = themes[id];
      for (const surface of [colors.canvas, colors.panel, colors.raised]) {
        for (const text of [colors.text, colors.textMuted, colors.textMeta]) {
          expect(
            ratio(text, surface),
            `${id} text on surface`,
          ).toBeGreaterThanOrEqual(4.5);
        }
        expect(
          ratio(colors.accentInk, surface),
          `${id} link`,
        ).toBeGreaterThanOrEqual(4.5);
        expect(
          ratio(colors.dangerText, surface),
          `${id} danger`,
        ).toBeGreaterThanOrEqual(4.5);
      }
      expect(
        ratio(colors.onAccent, colors.accent),
        `${id} button`,
      ).toBeGreaterThanOrEqual(4.5);
      expect(
        ratio(colors.onDanger, colors.danger),
        `${id} danger button`,
      ).toBeGreaterThanOrEqual(4.5);
      expect(
        ratio(colors.onAccentSoft, colors.accentSoft),
        `${id} soft`,
      ).toBeGreaterThanOrEqual(4.5);
    }
  });

  it("holds high contrast to 7:1 for text", () => {
    const { colors } = themes["tuong-phan-cao"];
    expect(ratio(colors.text, colors.canvas)).toBeGreaterThanOrEqual(7);
    expect(ratio(colors.textMuted, colors.canvas)).toBeGreaterThanOrEqual(7);
    expect(themes["tuong-phan-cao"].borderWidth.control).toBe(2);
    expect(themes.lam.borderWidth.control).toBe(1);
  });

  it("scales space, radius and size tokens to px", () => {
    const t = themes.lam;
    expect(t.spacing[4]).toBe(16);
    expect(t.spacing[1]).toBe(4);
    expect(t.radius.md).toBe(8);
    expect(t.radius.full).toBe(9999);
    expect(t.sizes.touchTarget).toBe(44);
  });

  it("builds a text style for every token text role", () => {
    const t = themes.lam;
    expect(Object.keys(t.text).sort()).toEqual(Object.keys(textRoles).sort());
    expect(t.text.body.fontSize).toBe(14);
    expect(t.text.body.fontFamily).toBe("BeVietnamPro_400Regular");
    expect(t.text["page-title"].fontFamily).toBe("BeVietnamPro_600SemiBold");
    // 650 is not a shipped weight; it rounds down to SemiBold.
    expect(t.text.greeting.weight).toBe("600");
    expect(t.text.code.fontFamily).toBe("IBMPlexMono_400Regular");
    expect(t.text.metadata.fontVariant).toEqual(["tabular-nums"]);
  });

  it("caps Dynamic Type growth only for dense roles", () => {
    expect(isDenseTextRole("metadata")).toBe(true);
    expect(isDenseTextRole("compact")).toBe(true);
    expect(isDenseTextRole("body")).toBe(false);
    expect(isDenseTextRole("page-title")).toBe(false);
  });

  it("memoizes a theme per id", () => {
    expect(buildTheme("dem")).toBe(buildTheme("dem"));
  });

  it("keeps alpha for scrims", () => {
    expect(themes.lam.colors.scrim).toMatch(/^rgba\(/);
    expect(toNativeColor({ l: 0, c: 0, h: 0, alpha: 0.5 })).toBe(
      "rgba(0, 0, 0, 0.5)",
    );
  });

  it("resolves the system preference to Lam or Đêm", () => {
    expect(resolveThemeId("system", "light")).toBe("lam");
    expect(resolveThemeId("system", "dark")).toBe("dem");
    expect(resolveThemeId("system", null)).toBe("lam");
    expect(resolveThemeId("san-ho", "dark")).toBe("san-ho");
  });
});
