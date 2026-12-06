import type { BoardShareCopy } from "./board-share.copy";

/** The producer's rule codes for a refused grant (Governance and Workspaces). */
const NOT_IN_WORKSPACE_RULE = "PermissionSubjectMustBelongToWorkspace";
const VIEWER_CAP_RULE = "Governance_ResourcePermission_ViewerRoleCapsGrant";

/** The parts of a failure this needs; `describeWorkspaceFailure` returns a superset. */
export interface GrantFailure {
  readonly kind: string;
  readonly ruleCode: string | null;
}

/**
 * The plain sentence for each way a grant is refused (UC-GOV-D06): a level above the granter's own or a lost
 * manage right, a board that is gone, a person or team outside the workspace, a viewer's cap, a malformed
 * request, and no connection. `null` for anything else, so the caller keeps the producer's own message.
 */
export function grantRefusalMessage(
  failure: GrantFailure,
  copy: BoardShareCopy,
): string | null {
  const r = copy.refusal;
  if (failure.kind === "forbidden") return r.forbidden;
  if (failure.kind === "not-found") return r.gone;
  if (failure.kind === "network") return r.network;
  if (failure.kind === "validation") return r.invalid;
  if (failure.kind === "rule") {
    if (failure.ruleCode === NOT_IN_WORKSPACE_RULE) return r.notInWorkspace;
    if (failure.ruleCode === VIEWER_CAP_RULE) return r.viewerCap;
  }
  return null;
}
