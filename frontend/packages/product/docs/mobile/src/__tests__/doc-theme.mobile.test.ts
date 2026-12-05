import { describe, expect, it } from "vitest";
import { THEME_IDS, themes } from "@notrelix/ui-mobile";
import { docColors } from "../render/doc-theme";

describe("docs mobile colours", () => {
  it("covers every colour, highlight and callout token in every theme", () => {
    for (const id of THEME_IDS) {
      const colors = docColors(themes[id]);
      expect(Object.keys(colors.textColors).sort()).toEqual([
        "accent",
        "danger",
        "default",
        "muted",
        "primary",
        "success",
        "warning",
      ]);
      expect(Object.keys(colors.highlights).sort()).toEqual([
        "accent",
        "danger",
        "muted",
        "none",
        "primary",
        "success",
        "warning",
      ]);
      expect(Object.keys(colors.callouts).sort()).toEqual([
        "danger",
        "info",
        "neutral",
        "success",
        "warning",
      ]);
    }
  });

  it("reads from the theme: dark text on light, light text on Đêm", () => {
    expect(docColors(themes.lam).text).toBe(themes.lam.colors.text);
    expect(docColors(themes.dem).text).toBe(themes.dem.colors.text);
    expect(docColors(themes.dem).surface).not.toBe(
      docColors(themes.lam).surface,
    );
    expect(docColors(themes.lam).highlights.none).toBe("transparent");
  });
});
