import {
  accountQueryKey,
  globalQueryKey,
  workspaceQueryKey,
} from "@notrelix/query";

export const workspaceQueryKeys = {
  all: (accountId: string) => accountQueryKey(accountId, "workspaces"),
  detail: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "detail"),
  snapshot: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "snapshot"),
  members: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "members"),
  /** The caller's own membership row (guest-safe `members/me`); under `members` so a member write refreshes it. */
  myMembership: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "members", "me"),
  views: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "views"),
  activeView: (workspaceId: string, view: string) =>
    workspaceQueryKey(workspaceId, "workspace", "views", "active", view),
  figures: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "figures"),
  invitations: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "invitations"),
  invitationByToken: (token: string) =>
    globalQueryKey("workspace-invitation", "token", token),
  /** One address resolved in one Account (anonymous read; never cached past the page). */
  address: (accountId: string, slug: string) =>
    globalQueryKey("workspace-address", accountId, slug),
  pendingInvitations: (accountId: string) =>
    accountQueryKey(accountId, "workspace-invitations", "pending"),
  activity: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "activity"),
  settings: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "settings"),
  /** Per-member navigation state (WX-DEC-011); scoped by workspace. */
  navigation: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "navigation"),
  recents: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "navigation", "recents"),
  pins: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "navigation", "pins"),
  /** The caller's visible Space org tree (OT-5); scoped by workspace. */
  spaces: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "spaces"),
  spaceTree: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "spaces", "tree"),
  /** One Space read by id; every Space write invalidates the whole prefix. */
  spaceDetails: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "spaces", "detail"),
  spaceDetail: (workspaceId: string, spaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "spaces", "detail", spaceId),
  deletedSpaces: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "spaces", "deleted"),
  spaceMembers: (workspaceId: string, spaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "spaces", spaceId, "members"),
  teams: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "teams"),
  /** The deleted Teams (Owner or Admin); under `teams`, so any Team write refreshes it. */
  deletedTeams: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "teams", "deleted"),
  team: (workspaceId: string, teamId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "teams", teamId),
  teamMembers: (workspaceId: string, teamId: string) =>
    workspaceQueryKey(workspaceId, "workspace", "teams", teamId, "members"),
} as const;

export const inboxQueryKey = (workspaceId: string) =>
  workspaceQueryKey(workspaceId, "workspace-feed", "inbox");
/** Unread Inbox entries of the signed-in person per workspace and in total. */
export const inboxSummaryQueryKey = (accountId: string) =>
  accountQueryKey(accountId, "workspace-feed", "inbox-summary");

/**
 * The queries an "Inbox changed" frame says are stale: every workspace's badge
 * counts (one account-wide read) and, when the frame is about the open
 * workspace, its Inbox lists. Frames carry no payload, so nothing is patched;
 * the mounted reads refetch over REST, where the recipient check runs again. A
 * frame of another workspace leaves the open workspace's lists alone.
 */
export function inboxChangedInvalidation(input: {
  readonly accountId: string | null;
  readonly frameWorkspaceId: string;
  readonly openWorkspaceId: string;
}): unknown[][] {
  if (!input.accountId) return [];
  const keys: unknown[][] = [[...inboxSummaryQueryKey(input.accountId)]];
  if (input.frameWorkspaceId === input.openWorkspaceId)
    keys.push([...inboxQueryKey(input.openWorkspaceId)]);
  return keys;
}
