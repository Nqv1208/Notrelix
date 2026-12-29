/** Deterministic fixtures for the workspace API token policy page (UC-GOV-H08). */
import type { WorkspaceTokenPolicySurfaceProps } from "../web/token-policy/workspace-token-policy-surface";
import { workspaceTokenPolicyCopy } from "../web/token-policy/workspace-token-policy.copy";
import { workspaceTeamsCopy } from "../web/teams/workspace-teams.copy";
import { FRAME } from "./workspace-teams-fixtures";

export type TokenPolicyScenario = Omit<
  WorkspaceTokenPolicySurfaceProps,
  "onChange" | "onRetry"
>;

export function tokenPolicyDefaultScenario(): TokenPolicyScenario {
  return {
    copy: workspaceTokenPolicyCopy("vi"),
    teamsCopy: workspaceTeamsCopy("vi"),
    frame: {
      ...FRAME,
      active: "tokens",
      links: {
        ...FRAME.links,
        tokens: { href: "/w/minhan/token-policy", onNavigate: () => undefined },
      },
    },
    state: { status: "ready", data: { capDays: 90 } },
    canManage: true,
    saving: false,
    saved: false,
    failure: null,
    tokensLink: {
      href: "/w/minhan/account/tokens",
      onNavigate: () => undefined,
    },
  };
}

export const tokenPolicyLoadingScenario = (): TokenPolicyScenario => ({
  ...tokenPolicyDefaultScenario(),
  state: { status: "loading" },
});
export const tokenPolicyErrorScenario = (): TokenPolicyScenario => ({
  ...tokenPolicyDefaultScenario(),
  state: { status: "error" },
});
export const tokenPolicyAdminScenario = (): TokenPolicyScenario => ({
  ...tokenPolicyDefaultScenario(),
  canManage: false,
});
export const tokenPolicyConflictScenario = (): TokenPolicyScenario => ({
  ...tokenPolicyDefaultScenario(),
  failure: "conflict",
});
export const tokenPolicySavingScenario = (): TokenPolicyScenario => ({
  ...tokenPolicyDefaultScenario(),
  saving: true,
});
