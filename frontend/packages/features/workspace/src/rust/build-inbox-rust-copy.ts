/**
 * @notrelix/features-workspace - Rust emitter for the native desktop app's Inbox.
 *
 * Produces `desktop/notrelix-desktop/src/inbox_catalog.rs` from the web `vi` Inbox catalog. The desktop never hand-copies a
 * string this catalog has: it lists the keys it uses here, and the Rust constants are generated from them. A key that
 * is not in the catalog stops the generation. Regenerate with
 * `pnpm --filter @notrelix/features-workspace generate:rust-copy:inbox`; the desktop CI job fails when the committed
 * file drifts from this output.
 *
 * Each notification's first line is the actor (or the work item) in bold followed by a verb ("Trần Minh Quân gửi bạn
 * duyệt"). The verb is the catalog's own sentence between `{{actor}}` and `{{title}}` (or after `{{title}}`), so the
 * wording stays the web's.
 */
import { vi } from "../web/inbox/workspace-inbox.copy";

export const RUST_INBOX_COPY_PATH =
  "desktop/notrelix-desktop/src/inbox_catalog.rs";

const KEYS = [
  "title",
  "listLabel",
  "markAllRead",
  "tabs.all",
  "tabs.mention",
  "days.today",
  "days.yesterday",
  "time.now",
  "time.minutes",
  "time.hours",
  "unread",
  "need.approve",
  "need.reply",
  "need.overdue",
  "read.label",
  "read.openItem",
  "read.openUnavailable",
  "read.approve",
  "read.requestChanges",
  "read.handled",
  "read.handledDone",
  "read.markUnread",
  "read.done",
  "read.reopen",
  "read.snooze",
  "read.snoozeMenu",
  "read.snoozeOptions.hour",
  "read.snoozeOptions.tomorrow",
  "read.snoozeOptions.next-week",
  "read.approvedNote",
  "snoozedBack",
  "snoozedWhen.today",
  "snoozedWhen.tomorrow",
  "snoozedWhen.date",
  "doneFilter",
  "snoozedFilter",
  "empty.title",
  "empty.text",
  "empty.readTitle",
  "empty.readText",
  "allEmpty.title",
  "allEmpty.text",
  "filteredEmpty.title",
  "filteredEmpty.text",
  "filteredEmpty.showAll",
  "doneEmpty.title",
  "doneEmpty.text",
  "snoozedEmpty.title",
  "snoozedEmpty.text",
  "loading",
  "error",
  "retry",
  "loadMore",
  "toasts.allRead",
  "toasts.markFailed",
  "toasts2.approved",
  "toasts2.changesRequested",
  "toasts2.done",
  "toasts2.reopened",
  "toasts2.snoozed",
  "toasts2.markedUnread",
  "toasts2.failed",
  "toasts2.failedHint",
  "feed.system",
  "feed.systemPlain",
  "feed.chatConversation",
] as const;

/** The producer's kind and the catalog sentence its first line is made from. */
const VERBS = {
  approval: "feed.approval",
  approvalApproved: "feed.approvalApproved",
  approvalRejected: "feed.approvalRejected",
  mention: "feed.mention",
  assigned: "feed.assigned",
  followedStatus: "feed.followedStatusPlain",
  followedComment: "feed.followedComment",
  followedAssignee: "feed.followedAssignee",
  commentReply: "feed.commentReply",
  nudge: "feed.nudge",
  chatMention: "feed.chatMention",
  chatDirect: "feed.chatDirect",
  chatThread: "feed.chatThread",
  chatBroadcast: "feed.chatBroadcast",
  invited: "feed.invited",
  overdue: "feed.overduePlain",
  dueTomorrow: "feed.dueTomorrow",
  dueReminder: "feed.dueSoon",
} as const;

function lookup(path: string): string {
  let node: unknown = vi;
  for (const part of path.split("."))
    node = (node as Record<string, unknown> | undefined)?.[part];
  if (typeof node !== "string")
    throw new Error(`${path} is not a string in the vi inbox catalog`);
  return node;
}

/** What stands between the bold actor and the title: "{{actor}} gửi bạn duyệt {{title}}" gives "gửi bạn duyệt". */
export function verbOf(template: string): string {
  // A sentence about the work item itself ("{{title}} đã quá hạn") has no actor: its verb follows the title.
  const afterActor = template
    .replace(/^\{\{actor\}\}\s*/, "")
    .replace(/^\{\{title\}\}\s*/, "");
  const upToTitle = afterActor.split(/\s*\{\{title\}\}/)[0] ?? afterActor;
  // "nhắc tên bạn trong {{title}}": the linking word belongs to the second line.
  return upToTitle
    .replace(/\s+(trong|ở|của|vào board)$/, "")
    .replace(/:.*$/, "")
    .trim();
}

const scream = (v: string) =>
  v
    .replace(/([a-z0-9])([A-Z])/g, "$1_$2")
    .replace(/[.\-]/g, "_")
    .toUpperCase();

const str = (v: string) => JSON.stringify(v);

export function buildInboxRustCopy(): string {
  const out: string[] = [];
  out.push(`// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/features/workspace/scripts/generate-inbox-rust-copy.ts
// Source: the \`vi\` workspace Inbox catalog (frontend/packages/features/workspace/src/web/inbox/workspace-inbox.copy.ts).
// Regenerate with: pnpm --filter @notrelix/features-workspace generate:rust-copy:inbox
//
// \`{{name}}\` placeholders are filled at run time (see \`fill\` in copy.rs).
`);
  const names = new Set<string>();
  const add = (name: string, value: string) => {
    if (names.has(name)) throw new Error(`two keys are named ${name}`);
    names.add(name);
    out.push(`pub const ${name}: &str = ${str(value)};`);
  };
  for (const key of KEYS) add(`INBOX_${scream(key)}`, lookup(key));
  for (const [kind, path] of Object.entries(VERBS))
    add(`INBOX_VERB_${scream(kind)}`, verbOf(lookup(path)));
  out.push("");
  return out.join("\n");
}
