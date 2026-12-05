/**
 * Writes desktop/nx-ui/src/tokens.rs from the token source, or with --check fails when it has drifted.
 * Usage: pnpm --filter @notrelix/ui-tokens generate:rust [--check]
 */
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { RUST_TOKENS_PATH, buildRustTokens } from "../src/rust/build-rust";

const repoRoot = resolve(
  dirname(fileURLToPath(import.meta.url)),
  "../../../../..",
);
const target = resolve(repoRoot, RUST_TOKENS_PATH);
const next = buildRustTokens();

if (process.argv.includes("--check")) {
  let current = "";
  try {
    current = readFileSync(target, "utf8");
  } catch {
    // a missing file counts as drift
  }
  if (current !== next) {
    console.error(
      `[ui-tokens] ${RUST_TOKENS_PATH} is out of date. Run: pnpm --filter @notrelix/ui-tokens generate:rust`,
    );
    process.exit(1);
  }
  console.log(`[ui-tokens] ${RUST_TOKENS_PATH} is up to date`);
} else {
  writeFileSync(target, next);
  console.log(`[ui-tokens] wrote ${target}`);
}
