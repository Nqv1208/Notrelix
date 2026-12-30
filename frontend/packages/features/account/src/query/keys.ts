import { accountQueryKey } from "@notrelix/query";

export const accountQueryKeys = {
  all: (accountId: string) => accountQueryKey(accountId, "account"),
  profile: (accountId: string) =>
    accountQueryKey(accountId, "account", "profile"),
  preferences: (accountId: string) =>
    accountQueryKey(accountId, "account", "preferences"),
  security: (accountId: string) =>
    accountQueryKey(accountId, "account", "security"),
  sessions: (accountId: string) =>
    accountQueryKey(accountId, "account", "sessions"),
  activity: (accountId: string) =>
    accountQueryKey(accountId, "account", "security-activity"),
  /** The Account's single sign-on setup (Owner only). */
  sso: (accountId: string) => accountQueryKey(accountId, "account", "sso"),
  scim: (accountId: string) => accountQueryKey(accountId, "account", "scim"),
  /** The API tokens of one workspace (metadata only). */
  apiTokens: (accountId: string, workspaceId: string) =>
    accountQueryKey(accountId, "account", "api-tokens", workspaceId),
  /** The workspaces the person belongs to (account-scoped: it is their own list). */
  workspaces: (accountId: string) =>
    accountQueryKey(accountId, "account", "workspaces"),
  /** The Owner's Recently deleted workspaces (restorable for 30 days). */
  deletedWorkspaces: (accountId: string) =>
    accountQueryKey(accountId, "account", "deleted-workspaces"),
  /** The member's job title is a workspace fact of the person's own row. */
  memberProfile: (accountId: string, workspaceId: string) =>
    accountQueryKey(accountId, "account", "member-profile", workspaceId),
  /** The Accounts the person belongs to (their own list, so it is read under the Account they act in). */
  myAccounts: (accountId: string) =>
    accountQueryKey(accountId, "account", "my-accounts"),
  /** The plan name of one of the person's Accounts (Owner and Admin only), read under the Account they act in. */
  planLabel: (accountId: string, ofAccountId: string) =>
    accountQueryKey(accountId, "account", "plan-label", ofAccountId),
  /** The current Account and the caller's Account role. */
  current: (accountId: string) =>
    accountQueryKey(accountId, "account", "current"),
  /** The Account administration overview, read from the open workspace. */
  adminOverview: (accountId: string, workspaceId: string) =>
    accountQueryKey(accountId, "account", "admin-overview", workspaceId),
  /** The Account administration audit trail, one key per filter. */
  audit: (accountId: string, area: string, window: string) =>
    accountQueryKey(accountId, "account", "audit", area, window),
  /** The Account's custom roles, active and archived. */
  roles: (accountId: string) => accountQueryKey(accountId, "account", "roles"),
  /** Who holds one custom role in each workspace; under roles so a role change refreshes it. */
  roleUsage: (accountId: string, roleId: string) =>
    accountQueryKey(accountId, "account", "roles", "usage", roleId),
  /** The product-defined permission catalog; the same for every Account. */
  permissionCatalog: (accountId: string) =>
    accountQueryKey(accountId, "account", "permission-catalog"),
  /** The Account with its status and version (what a rename quotes). */
  info: (accountId: string) => accountQueryKey(accountId, "account", "info"),
  members: (accountId: string) =>
    accountQueryKey(accountId, "account", "members"),
  invitations: (accountId: string) =>
    accountQueryKey(accountId, "account", "invitations"),
  lifecycle: (accountId: string) =>
    accountQueryKey(accountId, "account", "lifecycle"),
  region: (accountId: string) =>
    accountQueryKey(accountId, "account", "region"),
  routes: (accountId: string) =>
    accountQueryKey(accountId, "account", "routes"),
} as const;
