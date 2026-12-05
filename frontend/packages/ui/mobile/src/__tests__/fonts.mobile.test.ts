import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { themes } from "../theme/theme";

describe("fonts", () => {
  it("registers every family the theme asks for", () => {
    // fonts/index.ts requires font binaries (Metro only), so read its source.
    const source = readFileSync(join(__dirname, "../fonts/index.ts"), "utf8");
    const used = new Set(
      Object.values(themes.lam.text).map((style) => style.fontFamily),
    );
    expect(used.size).toBeGreaterThanOrEqual(4);
    for (const family of used) {
      expect(source, family).toContain(`${family},`);
    }
  });
});
