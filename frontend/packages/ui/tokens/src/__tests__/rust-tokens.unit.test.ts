import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { RUST_TOKENS_PATH, buildRustTokens } from "../rust/build-rust";

const repoRoot = resolve(
  dirname(fileURLToPath(import.meta.url)),
  "../../../../../..",
);

describe("generated Rust tokens (desktop/nx-ui)", () => {
  it("matches the generator output (run `pnpm --filter @notrelix/ui-tokens generate:rust`)", () => {
    expect(readFileSync(resolve(repoRoot, RUST_TOKENS_PATH), "utf8")).toBe(
      buildRustTokens(),
    );
  });

  it("keeps the default-accent primary the desktop boards were drawn with", () => {
    const rust = buildRustTokens();
    expect(rust).toContain("primary: 0x1666CCFF");
  });
});
