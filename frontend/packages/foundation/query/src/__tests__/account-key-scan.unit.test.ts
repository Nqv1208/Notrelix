import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/**
 * UC-ACC-G01: every account-scoped query key is built by the helper (`accountQueryKey` or a
 * `*QueryKeys` factory over it), never by a raw `["account", ...]` tuple. This scans the production
 * sources of every package and app; the helper itself and test files are the only exceptions.
 */
const FRONTEND_ROOT = fileURLToPath(
  new URL("../../../../../", import.meta.url),
);
const SCAN_ROOTS = ["packages", "apps"].map((dir) => join(FRONTEND_ROOT, dir));
const RAW_ACCOUNT_TUPLE = /\[\s*["'`]account["'`]\s*,/;
const HELPER = "query-key-scope.ts";

function productionSources(dir: string): string[] {
  const found: string[] = [];
  for (const file of readdirSync(dir, { withFileTypes: true })) {
    const entry = file.name;
    if (entry === "node_modules" || entry === "dist" || entry === "__tests__")
      continue;
    const path = join(dir, entry);
    if (file.isDirectory()) {
      found.push(...productionSources(path));
      continue;
    }
    if (!/\.(ts|tsx)$/.test(entry)) continue;
    if (/\.(test|stories|spec)\.(ts|tsx)$/.test(entry) || entry === HELPER)
      continue;
    found.push(path);
  }
  return found;
}

const relative = (file: string) => file.slice(FRONTEND_ROOT.length);

// Read once, while this file loads and outside the time limit of a test: how long it takes to read every source
// depends on how busy the disk is and says nothing about the rule.
const sources = SCAN_ROOTS.flatMap(productionSources);
const offenders = sources.filter((file) =>
  RAW_ACCOUNT_TUPLE.test(readFileSync(file, "utf8")),
);

describe("account-scoped query keys (UC-ACC-G01)", () => {
  it("no production source builds an account-scoped key outside the helper", () => {
    expect(offenders.map(relative)).toEqual([]);
  });

  it("the scan reaches the packages that own account-scoped keys", () => {
    const files = sources.map(relative);

    expect(files).toContain("packages/features/account/src/query/keys.ts");
    expect(files).toContain("packages/features/workspace/src/query/keys.ts");
    expect(files).toContain(
      "packages/features/notifications/src/query/keys.ts",
    );
    expect(files).toContain("apps/web/src/shell/workspace/work-feed-bridge.ts");
  });
});
