/** Pure shapes and helpers of the workspace rail, the drawer and the tab badges. */

export interface ShellWorkspace {
  readonly id: string;
  readonly name: string;
  readonly memberCount: number | null;
}

export interface InboxWorkspaceUnread {
  readonly workspaceId: string;
  readonly unread: number;
  readonly hasMention: boolean;
}

export interface InboxSummary {
  readonly perWorkspace: readonly InboxWorkspaceUnread[];
  readonly total: number;
}

export const NO_UNREAD: InboxWorkspaceUnread = {
  workspaceId: "",
  unread: 0,
  hasMention: false,
};

export function unreadOf(
  summary: InboxSummary | undefined,
  workspaceId: string | null,
): InboxWorkspaceUnread {
  return (
    summary?.perWorkspace.find((w) => w.workspaceId === workspaceId) ??
    NO_UNREAD
  );
}

/** Two letters for a workspace tile: first letters of the first two words, else the first two letters. */
export function workspaceInitials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  if (words.length === 0) return "?";
  // "Workspace 10" reads "W10", not "W1": a trailing number stays whole.
  const last = words[words.length - 1]!;
  if (words.length > 1 && /^\d{1,2}$/.test(last))
    return `${words[0]![0]}${last}`.toUpperCase();
  const letters =
    words.length > 1 ? `${words[0]![0]}${words[1]![0]}` : words[0]!.slice(0, 2);
  return letters.toUpperCase();
}

export const WORKSPACE_TONES = [
  "accent",
  "warning",
  "success",
  "info",
] as const;
export type WorkspaceTone = (typeof WORKSPACE_TONES)[number];

/** A stable tone per workspace so its tile looks the same on every launch. */
export function workspaceTone(workspaceId: string): WorkspaceTone {
  let hash = 0;
  for (const char of workspaceId) hash = (hash * 31 + char.charCodeAt(0)) >>> 0;
  return WORKSPACE_TONES[hash % WORKSPACE_TONES.length]!;
}

/** Unread items in workspaces other than the active one: the header tile shows a dot while this is above 0. */
export function otherWorkspacesUnread(
  summary: InboxSummary | undefined,
  activeId: string | null,
): number {
  return (summary?.perWorkspace ?? [])
    .filter((w) => w.workspaceId !== activeId)
    .reduce((sum, w) => sum + w.unread, 0);
}

export const ROLE_LABELS: Record<string, string> = {
  owner: "Chủ sở hữu",
  admin: "Quản trị viên",
  member: "Thành viên",
  guest: "Khách",
};

export function roleLabel(role: string | null | undefined): string | null {
  return role ? (ROLE_LABELS[role.toLowerCase()] ?? null) : null;
}

export interface WorkItemDue {
  readonly dueAt?: string | null;
}

/** Open tasks due before today and due today, by the device's calendar day. */
export function dueCounts(
  items: readonly WorkItemDue[],
  now: Date,
): { overdue: number; today: number } {
  const start = new Date(now);
  start.setHours(0, 0, 0, 0);
  const end = new Date(start);
  end.setDate(end.getDate() + 1);
  let overdue = 0;
  let today = 0;
  for (const item of items) {
    if (!item.dueAt) continue;
    const due = new Date(item.dueAt);
    if (due < start) overdue += 1;
    else if (due < end) today += 1;
  }
  return { overdue, today };
}

export interface WorkspaceAttention {
  readonly overdue: number;
  readonly today: number;
  readonly approvals: number;
  /** Who mentioned the person last, when a mention waits. */
  readonly mentionedBy: string | null;
}

/** The one line "Tất cả workspace" shows under a workspace: what needs the person there. */
export function attentionLine(
  attention: WorkspaceAttention | undefined,
): string {
  if (!attention) return "";
  const work = [
    attention.today > 0 ? `${attention.today} việc hôm nay` : null,
    attention.overdue > 0 ? `${attention.overdue} quá hạn` : null,
  ].filter(Boolean);
  if (work.length > 0) return work.join(" · ");
  if (attention.approvals > 0)
    return `${attention.approvals} việc chờ bạn duyệt`;
  if (attention.mentionedBy) return `${attention.mentionedBy} nhắc đến bạn`;
  return "Không có gì cần bạn";
}
