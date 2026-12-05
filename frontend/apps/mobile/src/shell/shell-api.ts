import type {
  InboxSummary,
  ShellWorkspace,
  WorkItemDue,
  WorkspaceAttention,
} from "./workspace-model";
import { dueCounts } from "./workspace-model";
import { createMembersService } from "@notrelix/features-workspace/core";
import type { ShellApi, ShellClient } from "./ports";

/** The shell's reads. Each one maps a response into the small shape the shell draws from. */

interface WorkspaceRow {
  id?: string;
  name?: string;
  memberCount?: number;
  isArchived?: boolean;
}

/** `GET /workspaces`: the workspaces the person belongs to (archived ones stay out of the rail), in natural name order ("2" before "10"). */
export async function fetchWorkspaces(
  api: ShellApi,
): Promise<ShellWorkspace[]> {
  const rows = await api.get<readonly WorkspaceRow[] | null>("/workspaces", {
    skipGlobalErrorToast: true,
  });
  return (Array.isArray(rows) ? rows : [])
    .flatMap((row) =>
      row.id && !row.isArchived
        ? [
            {
              id: row.id,
              name: row.name ?? "",
              memberCount:
                typeof row.memberCount === "number" ? row.memberCount : null,
            },
          ]
        : [],
    )
    .sort((a, b) => a.name.localeCompare(b.name, "vi", { numeric: true }));
}

/** `GET /auth/bootstrap`: the person's own Account id (null when they belong to none); the account scope of the cache. */
export async function fetchAccountId(api: ShellApi): Promise<string | null> {
  const data = await api.get<{ accountId?: string | null } | null>(
    "/auth/bootstrap",
    { skipGlobalErrorToast: true },
  );
  return data?.accountId || null;
}

interface InboxSummaryRow {
  perWorkspace?:
    { workspaceId?: string; unread?: number; hasMention?: boolean }[] | null;
  total?: number;
}

/** `GET /inbox/summary`: unread per workspace for all of the person's workspaces, in one call. */
export async function fetchInboxSummary(api: ShellApi): Promise<InboxSummary> {
  const data = await api.get<InboxSummaryRow | null>("/inbox/summary", {
    skipGlobalErrorToast: true,
  });
  const perWorkspace = (data?.perWorkspace ?? []).flatMap((row) =>
    row.workspaceId
      ? [
          {
            workspaceId: row.workspaceId,
            unread: row.unread ?? 0,
            hasMention: row.hasMention === true,
          },
        ]
      : [],
  );
  return { perWorkspace, total: data?.total ?? 0 };
}

interface MyWorkPage {
  items?: (WorkItemDue & { id?: string })[] | null;
  hasNextPage?: boolean;
}

export interface MyWorkOpen {
  readonly count: number;
  readonly items: readonly WorkItemDue[];
}

/** `GET /workspaces/{id}/my-work/items`: the open tasks assigned to the person, soonest due first. */
export async function fetchMyWork(
  api: ShellApi,
  workspaceId: string,
): Promise<MyWorkOpen> {
  const page = await api.get<MyWorkPage | null>(
    `/workspaces/${workspaceId}/my-work/items?limit=100`,
    { skipGlobalErrorToast: true },
  );
  const items = page?.items ?? [];
  return { count: items.length + (page?.hasNextPage ? 1 : 0), items };
}

export interface ShellSpace {
  readonly id: string;
  readonly name: string;
}

interface SpacePage {
  items?: { id?: string; name?: string; isArchived?: boolean }[] | null;
}

/** `GET /workspaces/{id}/spaces`: the Space list of the drawer panel. */
export async function fetchSpaces(
  api: ShellApi,
  workspaceId: string,
): Promise<ShellSpace[]> {
  const page = await api.get<SpacePage | null>(
    `/workspaces/${workspaceId}/spaces?limit=50`,
    { skipGlobalErrorToast: true },
  );
  return (page?.items ?? []).flatMap((s) =>
    s.id && !s.isArchived ? [{ id: s.id, name: s.name ?? "" }] : [],
  );
}

interface MyMembershipRow {
  role?: string | null;
}

/** `GET /workspaces/{id}/members/me`: the person's role in the workspace. */
export async function fetchMyRole(
  api: ShellApi,
  workspaceId: string,
): Promise<string | null> {
  const data = await api.get<MyMembershipRow | null>(
    `/workspaces/${workspaceId}/members/me`,
    { skipGlobalErrorToast: true },
  );
  return data?.role ?? null;
}

interface HomeFeedRow {
  replies?: { kind?: string; actor?: { name?: string } }[] | null;
  summary?: { approvalsPending?: number; mentionsUnread?: number } | null;
}

/** What waits for the person in one workspace, from Home's feed and My Work (both workspace-scoped reads). */
export async function fetchAttention(
  api: ShellApi,
  workspaceId: string,
  now: Date,
): Promise<WorkspaceAttention> {
  const [feed, work] = await Promise.all([
    api.get<HomeFeedRow | null>(`/workspaces/${workspaceId}/home/feed`, {
      skipGlobalErrorToast: true,
    }),
    fetchMyWork(api, workspaceId),
  ]);
  const { overdue, today } = dueCounts(work.items, now);
  return {
    overdue,
    today,
    approvals: feed?.summary?.approvalsPending ?? 0,
    mentionedBy:
      feed?.replies?.find((r) => r.kind === "mention")?.actor?.name ?? null,
  };
}

interface CommandSearchRow {
  work?:
    | {
        id?: string;
        key?: string | null;
        title?: string | null;
        boardId?: string;
        boardName?: string | null;
        statusCategory?: string | null;
      }[]
    | null;
  docs?:
    { id?: string; title?: string | null; location?: string | null }[] | null;
  boards?:
    { id?: string; name?: string | null; matchedItems?: number }[] | null;
}

export interface SearchHit {
  readonly id: string;
  readonly kind: "work" | "doc" | "board";
  readonly title: string;
  readonly subtitle: string;
  readonly boardId?: string;
}

export interface SearchResults {
  readonly work: readonly SearchHit[];
  readonly docs: readonly SearchHit[];
  readonly boards: readonly SearchHit[];
}

/** `GET /workspaces/{id}/command-search`: Items, Docs and Boards the person may open (text under 2 characters answers empty). */
export async function searchWorkspace(
  api: ShellApi,
  workspaceId: string,
  query: string,
): Promise<SearchResults> {
  const data = await api.get<CommandSearchRow | null>(
    `/workspaces/${workspaceId}/command-search?q=${encodeURIComponent(query)}`,
    { skipGlobalErrorToast: true },
  );
  return {
    work: (data?.work ?? []).flatMap((w) =>
      w.id
        ? [
            {
              id: w.id,
              kind: "work" as const,
              title: w.title ?? "",
              subtitle: [w.key, w.boardName].filter(Boolean).join(" · "),
              ...(w.boardId ? { boardId: w.boardId } : {}),
            },
          ]
        : [],
    ),
    docs: (data?.docs ?? []).flatMap((d) =>
      d.id
        ? [
            {
              id: d.id,
              kind: "doc" as const,
              title: d.title ?? "",
              subtitle: d.location ?? "",
            },
          ]
        : [],
    ),
    boards: (data?.boards ?? []).flatMap((b) =>
      b.id
        ? [
            {
              id: b.id,
              kind: "board" as const,
              title: b.name ?? "",
              subtitle: b.matchedItems
                ? `${b.matchedItems} công việc khớp`
                : "Board",
              boardId: b.id,
            },
          ]
        : [],
    ),
  };
}

/** The workspace roster (every page), for the chat screens to name people. A Guest may not read it; the query then errors and the screens fall back to "unknown person". */
export async function fetchMembers(
  api: ShellClient["api"],
  workspaceId: string,
): Promise<readonly { userId: string; name: string; jobTitle?: string }[]> {
  const members = await createMembersService(api).getList(workspaceId);
  return members.map(({ userId, name, jobTitle }) => ({
    userId,
    name,
    ...(jobTitle ? { jobTitle } : {}),
  }));
}
