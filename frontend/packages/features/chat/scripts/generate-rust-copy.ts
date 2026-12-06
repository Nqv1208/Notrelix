/**
 * Writes desktop/notrelix-desktop/src/chat_catalog.rs from the web `vi` Chat catalog, or with --check fails when it has
 * drifted. Usage: pnpm --filter @notrelix/features-chat generate:rust-copy [--check]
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
      `[chat-copy] ${RUST_COPY_PATH} is out of date. Run: pnpm --filter @notrelix/features-chat generate:rust-copy`,
    );
    process.exit(1);
  }
  console.log(`[chat-copy] ${RUST_COPY_PATH} is up to date`);
} else {
  writeFileSync(target, next);
  console.log(`[chat-copy] wrote ${target}`);
}
