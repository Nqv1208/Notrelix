/**
 * Deterministic fixtures for the workspace audit log page (UC-GOV-H02, H03). No clocks, no randomness, no network.
 */
import type { SetupFrameProps } from "../web/teams/workspace-setup-frame";
import type { WorkspaceAuditSurfaceProps } from "../web/audit/workspace-audit-surface";
import type {
  AuditData,
  AuditViewRow,
} from "../web/audit/workspace-audit-models";
import { NO_AUDIT_FILTER } from "../web/audit/workspace-audit-models";
import { workspaceAuditCopy } from "../web/audit/workspace-audit.copy";
import { workspaceTeamsCopy } from "../web/teams/workspace-teams.copy";
import { FRAME } from "./workspace-teams-fixtures";

export type AuditScenario = Omit<
  WorkspaceAuditSurfaceProps,
  "onFilter" | "onMore" | "onRetry" | "onExport"
>;

export const AUDIT_FRAME: SetupFrameProps = {
  ...FRAME,
  active: "audit",
  links: {
    ...FRAME.links,
    audit: { href: "/w/minhan/audit", onNavigate: () => undefined },
  },
};

const row = (
  id: string,
  time: string,
  actor: string,
  action: string,
  target: string | null,
  outcome: AuditViewRow["outcome"] = "succeeded",
): AuditViewRow => ({
  id,
  time,
  actor,
  action,
  target,
  outcome,
  outcomeText: outcome === "other" ? "Pending" : "",
});

export const AUDIT_ROWS: readonly AuditViewRow[] = [
  row("a1", "12/12 · 09:41", "Lê Thu Hà", "MemberRoleChanged", "Member"),
  row(
    "a2",
    "12/12 · 09:12",
    "Nguyễn Minh",
    "AccessDenied",
    "Workspace",
    "denied",
  ),
  row("a3", "11/12 · 17:30", "Notrelix (tự động)", "RetentionSweep", null),
  row("a4", "11/12 · 14:05", "Phạm Quân", "ApiTokenIssued", "Api token"),
  row("a5", "10/12 · 10:20", "Lê Thu Hà", "SharingPolicyChanged", "Workspace"),
];

const data = (overrides: Partial<AuditData> = {}): AuditData => ({
  rows: AUDIT_ROWS,
  hasMore: true,
  isFetchingMore: false,
  isMoreError: false,
  ...overrides,
});

export function auditDefaultScenario(): AuditScenario {
  return {
    copy: workspaceAuditCopy("vi"),
    teamsCopy: workspaceTeamsCopy("vi"),
    frame: AUDIT_FRAME,
    state: { status: "ready", data: data() },
    filter: NO_AUDIT_FILTER,
    actors: [
      { userId: "u-ha", name: "Lê Thu Hà" },
      { userId: "u-minh", name: "Nguyễn Minh" },
    ],
    canExport: true,
    exportState: "idle",
  };
}

export const auditLoadingScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  state: { status: "loading" },
});
export const auditErrorScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  state: { status: "error" },
});
export const auditForbiddenScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  state: { status: "error", reason: "forbidden" },
  canExport: false,
});
export const auditEmptyScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  state: { status: "ready", data: data({ rows: [], hasMore: false }) },
});
export const auditNoMatchScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  state: { status: "ready", data: data({ rows: [], hasMore: false }) },
  filter: { actor: "u-ha", outcome: "Denied", period: "7d" },
});
export const auditAdminScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  canExport: false,
});
export const auditExportTooLargeScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  exportState: "too-large",
});
export const auditMoreErrorScenario = (): AuditScenario => ({
  ...auditDefaultScenario(),
  state: { status: "ready", data: data({ isMoreError: true }) },
});
