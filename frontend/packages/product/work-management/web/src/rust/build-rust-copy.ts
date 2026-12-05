/**
 * @notrelix/work-management-web - Rust emitter for the native desktop app.
 *
 * Produces `desktop/notrelix-desktop/src/board_catalog.rs` from the web `vi` Kanban and card popup catalogs. The
 * desktop never hand-copies a string these catalogs have: it lists the keys it uses here, and the Rust constants are
 * generated from them. A key that is not in a catalog stops the generation. Regenerate with
 * `pnpm --filter @notrelix/work-management-web generate:rust-copy`; the desktop CI job fails when the committed
 * file drifts from this output.
 */
import { vi as lane } from "../components/views/kanban/kanban-lane.copy";
import { vi as shell } from "../components/card-popup/copy/shell.copy";
import { vi as sections } from "../components/card-popup/copy/sections.copy";
import { vi as pickers } from "../components/card-popup/copy/pickers.copy";
import { vi as related } from "../components/card-popup/copy/related.copy";

export const RUST_COPY_PATH = "desktop/notrelix-desktop/src/board_catalog.rs";

const CATALOGS = { lane, shell, sections, pickers, related } as const;

/** `<catalog>:<path>` keys, in the order they are listed; the Rust name is the catalog and the path in capitals. */
const KEYS = [
  "lane:addTo",
  "lane:count_other",
  "lane:emptyTitle",
  "lane:emptyHint",
  "lane:noStatus",
  "lane:moveFailed",
  "lane:conflictMoved",
  "lane:conflictChanged",
  "lane:someone",
  "lane:saveFailed",
  "shell:dialogLabel",
  "shell:close",
  "shell:complete",
  "shell:reopen",
  "shell:created",
  "shell:labels",
  "shell:noneYet",
  "shell:saving",
  "shell:saved",
  "shell:saveFailed",
  "shell:retry",
  "shell:loading",
  "shell:loadError.title",
  "shell:loadError.body",
  "shell:loadError.retry",
  "shell:gone.title",
  "shell:gone.body",
  "shell:gone.close",
  "shell:conflict.title",
  "shell:conflict.someone",
  "shell:conflict.body",
  "shell:conflict.reload",
  "shell:moveFailed.title",
  "shell:moveFailed.body",
  "shell:moveFailed.offline",
  "shell:moveFailed.forbidden",
  "shell:dueToday",
  "shell:readOnlyPermission",
  "sections:description.title",
  "sections:description.edit",
  "sections:description.emptyHint",
  "sections:description.placeholder",
  "sections:description.save",
  "sections:description.cancel",
  "sections:description.saveFailed",
  "sections:chips.noDates",
  "pickers:dates.placeholder",
  "pickers:dates.invalid",
  "pickers:dates.clear",
  "pickers:dates.save",
  "pickers:dates.failed",
  "pickers:people.title",
  "pickers:people.assignOne",
  "pickers:people.removeOne",
  "pickers:people.empty",
  "related:comments.composerPlaceholder",
  "related:comments.composerLabel",
  "related:comments.loading",
  "related:comments.emptyTitle",
  "related:comments.emptyBody",
  "related:comments.errorTitle",
  "related:comments.errorBody",
  "related:comments.retry",
  "related:comments.edited",
] as const;

function lookup(key: string): string {
  const [catalog, path] = key.split(":") as [keyof typeof CATALOGS, string];
  let node: unknown = CATALOGS[catalog];
  for (const part of path.split("."))
    node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== "string")
    throw new Error(`${key} is not a string in the vi catalog`);
  return node;
}

const scream = (v: string) =>
  v
    .replace(/([a-z0-9])([A-Z])/g, "$1_$2")
    .replace(/\./g, "_")
    .toUpperCase();

const str = (v: string) => JSON.stringify(v);

export function buildRustCopy(): string {
  const out: string[] = [];
  out.push(`// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/product/work-management/web/scripts/generate-rust-copy.ts
// Source: the \`vi\` Kanban lane and card popup catalogs (frontend/packages/product/work-management/web/src/components).
// Regenerate with: pnpm --filter @notrelix/work-management-web generate:rust-copy
//
// \`{{name}}\` placeholders are filled at run time (see \`fill\` in copy.rs).
`);
  const names = new Set<string>();
  for (const key of KEYS) {
    const [catalog, path] = key.split(":") as [string, string];
    const name = `${catalog.toUpperCase()}_${scream(path)}`;
    if (names.has(name)) throw new Error(`two keys are named ${name}`);
    names.add(name);
    out.push(`pub const ${name}: &str = ${str(lookup(key))};`);
  }
  out.push("");
  return out.join("\n");
}
