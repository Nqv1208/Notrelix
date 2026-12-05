import { useQuery } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import { useShellPorts } from "./ports";
import {
  fetchAccountId,
  fetchInboxSummary,
  fetchMembers,
  fetchMyRole,
  fetchMyWork,
  fetchSpaces,
  fetchWorkspaces,
  searchWorkspace,
} from "./shell-api";

/** Badges refresh while the app is open; realtime replaces the polling with the inbox and chat work. */
const BADGE_REFRESH_MS = 60_000;

export const shellKeys = {
  accountId: (userId: string) => ["shell", "account-id", userId] as const,
  workspaces: ["shell", "workspaces"] as const,
  inboxSummary: ["shell", "inbox-summary"] as const,
  // Under the work feed's own key, so every row write that refreshes "Việc của tôi" refreshes the tab badge too.
  myWork: (workspaceId: string) =>
    workspaceQueryKey(
      workspaceId,
      "work-management",
      "my-work-extended",
      "badge",
    ),
  members: (workspaceId: string) => ["shell", workspaceId, "members"] as const,
  spaces: (workspaceId: string) => ["shell", workspaceId, "spaces"] as const,
  role: (workspaceId: string) => ["shell", workspaceId, "my-role"] as const,
  attention: (workspaceId: string) =>
    ["shell", workspaceId, "attention"] as const,
  search: (workspaceId: string, query: string) =>
    ["shell", workspaceId, "search", query] as const,
};

/** The signed-in person's own Account; it does not change within a session. */
export function useAccountIdQuery(userId: string) {
  const { api } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.accountId(userId),
    queryFn: () => fetchAccountId(api),
    staleTime: Infinity,
  });
}

export function useWorkspacesQuery() {
  const { api } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.workspaces,
    queryFn: () => fetchWorkspaces(api),
    staleTime: 5 * 60_000,
  });
}

export function useInboxSummaryQuery(enabled = true) {
  const { api } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.inboxSummary,
    queryFn: () => fetchInboxSummary(api),
    refetchInterval: BADGE_REFRESH_MS,
    enabled,
  });
}

export function useMyWorkQuery(workspaceId: string | null) {
  const { api } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.myWork(workspaceId ?? ""),
    queryFn: () => fetchMyWork(api, workspaceId!),
    enabled: workspaceId !== null,
    refetchInterval: BADGE_REFRESH_MS,
  });
}

/** The workspace roster: names for the chat screens and the mention list. */
export function useMembersQuery(workspaceId: string | null) {
  const { client } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.members(workspaceId ?? ""),
    queryFn: () => fetchMembers(client.api, workspaceId!),
    enabled: workspaceId !== null,
    staleTime: 5 * 60_000,
  });
}

export function useSpacesQuery(workspaceId: string | null) {
  const { api } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.spaces(workspaceId ?? ""),
    queryFn: () => fetchSpaces(api, workspaceId!),
    enabled: workspaceId !== null,
  });
}

export function useMyRoleQuery(workspaceId: string | null) {
  const { api } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.role(workspaceId ?? ""),
    queryFn: () => fetchMyRole(api, workspaceId!),
    enabled: workspaceId !== null,
    staleTime: 5 * 60_000,
  });
}

/** Search needs two characters; shorter text never reaches the server. */
export const MIN_SEARCH_LENGTH = 2;

export function useSearchQuery(workspaceId: string | null, text: string) {
  const { api } = useShellPorts();
  const query = text.trim();
  return useQuery({
    queryKey: shellKeys.search(workspaceId ?? "", query),
    queryFn: () => searchWorkspace(api, workspaceId!, query),
    enabled: workspaceId !== null && query.length >= MIN_SEARCH_LENGTH,
    staleTime: 30_000,
  });
}
