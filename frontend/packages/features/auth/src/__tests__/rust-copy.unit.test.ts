import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { RUST_COPY_PATH, buildRustCopy } from "../rust/build-rust-copy";
import { PROVIDER_ERROR_KIND } from "../core/utils/flow-error";

const repoRoot = resolve(
  dirname(fileURLToPath(import.meta.url)),
  "../../../../../..",
);

describe("generated Rust copy (desktop/notrelix-desktop)", () => {
  it("matches the generator output (run `pnpm --filter @notrelix/features-auth generate:rust-copy`)", () => {
    expect(readFileSync(resolve(repoRoot, RUST_COPY_PATH), "utf8")).toBe(
      buildRustCopy(),
    );
  });

  it("maps every error code the web sign-in page tells apart", () => {
    const rust = buildRustCopy();
    for (const code of Object.keys(PROVIDER_ERROR_KIND))
      expect(rust).toContain(`"${code}" =>`);
  });
});
