/**
 * Writes desktop/notrelix-desktop/src/home_catalog.rs from the web `vi` Home, shell and command catalogs, or with --check
 * fails when it has drifted. Usage: pnpm --filter @notrelix/features-workspace generate:rust-copy [--check]
 */
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { RUST_COPY_PATH, buildRustCopy } from "../src/rust/build-rust-copy";

const repoRoot = resolve(
  dirname(fileURLToPath(import.meta.url)),
  "../../../../..",
);
const target = resolve(repoRoot, RUST_COPY_PATH);
const next = buildRustCopy();

if (process.argv.includes("--check")) {
  let current = "";
  try {
    current = readFileSync(target, "utf8");
  } catch {
    // a missing file counts as drift
  }
  if (current !== next) {
    console.error(
      `[workspace-copy] ${RUST_COPY_PATH} is out of date. Run: pnpm --filter @notrelix/features-workspace generate:rust-copy`,
    );
    process.exit(1);
  }
  console.log(`[workspace-copy] ${RUST_COPY_PATH} is up to date`);
} else {
  writeFileSync(target, next);
  console.log(`[workspace-copy] wrote ${target}`);
}
