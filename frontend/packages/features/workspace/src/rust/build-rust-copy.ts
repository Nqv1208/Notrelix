/**
 * @notrelix/features-workspace - Rust emitter for the native desktop app.
 *
 * Produces `desktop/notrelix-desktop/src/home_catalog.rs` from the web `vi` Home, shell and command catalogs. The desktop
 * never hand-copies a string these catalogs have: it lists the keys it uses here, and the Rust constants are
 * generated from them. A key that is not in a catalog stops the generation. Regenerate with
 * `pnpm --filter @notrelix/features-workspace generate:rust-copy`; the desktop CI job fails when the committed file
 * drifts from this output.
 */
import { vi as home } from "../web/home/workspace-home.copy";
import { vi as shell } from "../web/shell/workspace-shell.copy";
import { vi as command } from "../web/command/workspace-command.copy";

export const RUST_COPY_PATH = "desktop/notrelix-desktop/src/home_catalog.rs";

const CATALOGS = { home, shell, command } as const;

/** `<catalog>:<path>` keys, in the order of the catalogs' own structure. */
const KEYS = [
  "home:home.greeting.morning",
  "home:home.greeting.noon",
  "home:home.greeting.afternoon",
  "home:home.greeting.evening",
  "home:home.greeting.plain",
  "home:home.sections.overdue",
  "home:home.sections.today",
  "home:home.todayEmpty",
  "home:home.replies.title",
  "home:home.replies.approveAction",
  "home:home.replies.changesAction",
  "home:home.replies.replyAction",
  "home:home.replies.approveLabel",
  "home:home.replies.changesLabel",
  "home:home.replies.mentionedIn",
  "home:home.toasts.approved",
  "home:home.toasts.changesRequested",
  "home:home.toasts.failed",
  "home:home.toasts.failedHint",
  "home:home.retry",
  "home:home.sectionError",
  "home:home.loadingSection",
  "home:work.status.todo",
  "home:work.status.doing",
  "home:work.status.review",
  "home:work.status.done",
  "home:work.due.today",
  "home:work.due.overdue_other",
  "home:work.weekdays.sun",
  "home:work.weekdays.mon",
  "home:work.weekdays.tue",
  "home:work.weekdays.wed",
  "home:work.weekdays.thu",
  "home:work.weekdays.fri",
  "home:work.weekdays.sat",
  "home:myWork.complete",
  "home:list.empty.title",
  "home:list.empty.text",
  "home:list.errorTitle",
  "home:list.errorBody",
  "home:list.loading",
  "shell:nav.home",
  "shell:nav.myWork",
  "shell:nav.inbox",
  "shell:sidebar.collapse",
  "shell:sidebar.expand",
  "shell:user.menu",
  "shell:user.signOut",
  "shell:user.signingOut",
  "shell:user.signOutFailed",
  "shell:user.signOutFailedHint",
  "shell:scope.errorTitle",
  "shell:scope.errorDescription",
  "shell:scope.retry",
  "shell:landing.emptyTitle",
  "shell:landing.emptyDescription",
  "home:list.addCancel",
  "home:list.addSubmit",
  "command:filters.all",
  "command:filters.work",
  "command:filters.board",
  "command:filters.doc",
  "command:filters.person",
  "command:loading",
  "command:filtersLabel",
  "command:notes.child",
  "command:searchError.title",
  "command:searchError.text",
  "command:searchError.retry",
  "command:empty.title",
  "command:empty.text",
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
// Producer: frontend/packages/features/workspace/scripts/generate-rust-copy.ts
// Source: the \`vi\` workspace Home and shell catalogs (frontend/packages/features/workspace/src/web/home and /shell).
// Regenerate with: pnpm --filter @notrelix/features-workspace generate:rust-copy
//
// \`{{name}}\` placeholders are filled at run time (see \`fill\` in copy.rs).
`);
  const names = new Set<string>();
  for (const key of KEYS) {
    const name = scream(key.split(":")[1]!);
    if (names.has(name)) throw new Error(`two keys are named ${name}`);
    names.add(name);
    out.push(`pub const ${name}: &str = ${str(lookup(key))};`);
  }
  out.push("");
  return out.join("\n");
}
