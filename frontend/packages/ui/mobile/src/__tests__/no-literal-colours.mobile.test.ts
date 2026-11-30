import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

const src = join(__dirname, "..");

function files(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    // theme.ts is the generator: it formats token colours as hex/rgba strings.
    if (path === join(src, "theme", "theme.ts")) return [];
    if (statSync(path).isDirectory())
      return name === "__tests__" ? [] : files(path);
    return /\.(ts|tsx)$/.test(name) ? [path] : [];
  });
}

describe("ui-mobile colours", () => {
  it("has no colour literals: every colour comes from the generated theme", () => {
    const offenders = files(src).flatMap((file) => {
      const text = readFileSync(file, "utf8");
      const found = text.match(/#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(/g);
      return found ? [`${relative(src, file)}: ${found.join(", ")}`] : [];
    });
    expect(offenders).toEqual([]);
  });
});
