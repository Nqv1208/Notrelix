import { useQuery } from "@tanstack/react-query";
import { useShellPorts } from "./ports";
import {
  fetchChatUnreadConversations,
  fetchInboxSummary,
  fetchMyRole,
  fetchMyWork,
  fetchSpaces,
  fetchWorkspaces,
  searchWorkspace,
} from "./shell-api";

/** Badges refresh while the app is open; realtime replaces the polling with the inbox and chat work. */
const BADGE_REFRESH_MS = 60_000;

export const shellKeys = {
  workspaces: ["shell", "workspaces"] as const,
  inboxSummary: ["shell", "inbox-summary"] as const,
  myWork: (workspaceId: string) => ["shell", workspaceId, "my-work"] as const,
  chat: (workspaceId: string) => ["shell", workspaceId, "chat-unread"] as const,
  spaces: (workspaceId: string) => ["shell", workspaceId, "spaces"] as const,
  role: (workspaceId: string) => ["shell", workspaceId, "my-role"] as const,
  attention: (workspaceId: string) =>
    ["shell", workspaceId, "attention"] as const,
  search: (workspaceId: string, query: string) =>
    ["shell", workspaceId, "search", query] as const,
};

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

export function useChatUnreadQuery(workspaceId: string | null) {
  const { api } = useShellPorts();
  return useQuery({
    queryKey: shellKeys.chat(workspaceId ?? ""),
    queryFn: () => fetchChatUnreadConversations(api, workspaceId!),
    enabled: workspaceId !== null,
    refetchInterval: BADGE_REFRESH_MS,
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
