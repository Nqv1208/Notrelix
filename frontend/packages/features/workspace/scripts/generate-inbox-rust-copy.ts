/**
 * Writes desktop/notrelix-desktop/src/inbox_catalog.rs from the web `vi` Inbox catalog, or with --check fails when it
 * has drifted. Usage: pnpm --filter @notrelix/features-workspace generate:rust-copy:inbox [--check]
 */
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import {
  RUST_INBOX_COPY_PATH,
  buildInboxRustCopy,
} from "../src/rust/build-inbox-rust-copy";

const repoRoot = resolve(
  dirname(fileURLToPath(import.meta.url)),
  "../../../../..",
);
const target = resolve(repoRoot, RUST_INBOX_COPY_PATH);
const next = buildInboxRustCopy();

if (process.argv.includes("--check")) {
  let current = "";
  try {
    current = readFileSync(target, "utf8");
  } catch {
    // a missing file counts as drift
  }
  if (current !== next) {
    console.error(
      `[inbox-copy] ${RUST_INBOX_COPY_PATH} is out of date. Run: pnpm --filter @notrelix/features-workspace generate:rust-copy:inbox`,
    );
    process.exit(1);
  }
  console.log(`[inbox-copy] ${RUST_INBOX_COPY_PATH} is up to date`);
} else {
  writeFileSync(target, next);
  console.log(`[inbox-copy] wrote ${target}`);
}
