/**
 * @notrelix/feature-governance — Governance core types.
 *
 * Framework-neutral: no React, no DOM.
 */

export type { GovernanceRole, GovernancePermission } from "./types/governance";

export { governanceQueryKeys } from "./query/keys";

export {
  createGovernanceService,
  type GovernanceApiClient,
  type GovernanceEndpoints,
} from "./api/governance.service";

export {
  assignFailureOf,
  grantChange,
  grantsOfRole,
  heldCustomRole,
  parseAccessExplanation,
  parseCatalogBaselines,
  parseWorkspaceCustomRoles,
  parseWorkspaceRoleList,
  type AccessExplanation,
  type AccessStep,
  type AssignFailure,
  type BuiltInRole,
  type CatalogBaseline,
  type WorkspaceCustomRole,
  type WorkspaceRoleList,
} from "./workspace-roles";
export {
  createWorkspaceRolesService,
  type WorkspaceRolesEndpoints,
} from "./api/workspace-roles.service";
export {
  AUDIT_EXPORT_TOO_LARGE,
  auditLogQuery,
  parseAuditLogPage,
  type AuditLogFilters,
  type AuditLogPage,
  type AuditLogRow,
} from "./audit-log";
export {
  AUDIT_PAGE_SIZE,
  createAuditLogService,
  type AuditLogApiClient,
  type AuditLogEndpoints,
} from "./api/audit-log.service";
