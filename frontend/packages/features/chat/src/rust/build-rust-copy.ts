/**
 * @notrelix/features-chat - Rust emitter for the native desktop app.
 *
 * Produces `desktop/notrelix-desktop/src/chat_catalog.rs` from the web `vi` Chat catalog. The desktop never hand-copies
 * a string this catalog has: it lists the keys it uses here, and the Rust constants are generated from them. A key
 * that is not in the catalog stops the generation. Regenerate with
 * `pnpm --filter @notrelix/features-chat generate:rust-copy`; the desktop CI job fails when the committed file
 * drifts from this output.
 */
import { vi } from "../web/components/chat.copy";

export const RUST_COPY_PATH = "desktop/notrelix-desktop/src/chat_catalog.rs";

const KEYS = [
  "page.noChannelsTitle",
  "page.noChannelsBody",
  "sidebar.channelsHeading",
  "sidebar.loading",
  "sidebar.error",
  "sidebar.retry",
  "sidebar.unreadCount_other",
  "sidebar.mutedLabel",
  "sidebar.privateLabel",
  "sidebar.publicLabel",
  "dm.sidebar.directLabel",
  "list.label",
  "list.loading",
  "list.emptyBody",
  "list.error",
  "list.retry",
  "list.loadingOlder",
  "list.newDivider",
  "list.jumpLatest",
  "list.jumpLatestNew_other",
  "list.noAccess",
  "list.noAccessBody",
  "list.deleted",
  "list.edited",
  "list.sending",
  "list.notSent",
  "list.retrySend",
  "list.discardSend",
  "list.refusedSend",
  "list.systemLabel",
  "header.membersButton",
  "header.topicEmpty",
  "header.archivedNotice",
  "composer.label",
  "composer.send",
  "composer.tooLong",
  "composer.archived",
  "composer.readOnly",
  "composer.notMember",
  "composer.emptyHint",
  "typing.one",
  "typing.two",
  "typing.several",
  "thread.replies_other",
  "thread.latest",
  "thread.panelLabel",
  "thread.title",
  "thread.close",
  "thread.loading",
  "thread.error",
  "thread.empty",
  "thread.composerLabel",
  "thread.composerPlaceholder",
  "thread.alsoSend",
  "thread.send",
  "thread.sendFailed",
  "time.today",
  "time.yesterday",
  "dm.view.composer",
] as const;

function lookup(path: string): string {
  let node: unknown = vi;
  for (const part of path.split("."))
    node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== "string")
    throw new Error(`${path} is not a string in the vi chat catalog`);
  return node;
}

const scream = (v: string) =>
  v
    .replace(/([a-z0-9])([A-Z])/g, "$1_$2")
    .replace(/[._\-]+/g, "_")
    .toUpperCase();

export function buildRustCopy(): string {
  const out: string[] = [];
  out.push(`// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/features/chat/scripts/generate-rust-copy.ts
// Source: the \`vi\` Chat catalog (frontend/packages/features/chat/src/web/components/chat.copy.ts).
// Regenerate with: pnpm --filter @notrelix/features-chat generate:rust-copy
//
// \`{{name}}\` placeholders are filled at run time (see \`fill\` in copy.rs).
`);
  const names = new Set<string>();
  for (const key of KEYS) {
    const name = `CHAT_${scream(key)}`;
    if (names.has(name)) throw new Error(`two keys are named ${name}`);
    names.add(name);
    out.push(`pub const ${name}: &str = ${JSON.stringify(lookup(key))};`);
  }
  out.push("");
  return out.join("\n");
}
