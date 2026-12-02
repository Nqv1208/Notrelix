/**
 * @notrelix/feature-governance — Governance core types.
 *
 * Framework-neutral: no React, no DOM.
 */

export type {
  GovernanceRole,
  GovernancePermission,
  AuditLogEntry,
} from "./types/governance";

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
  parseCatalogBaselines,
  parseWorkspaceCustomRoles,
  type AssignFailure,
  type BuiltInRole,
  type CatalogBaseline,
  type WorkspaceCustomRole,
} from "./workspace-roles";
export {
  createWorkspaceRolesService,
  type WorkspaceRolesEndpoints,
} from "./api/workspace-roles.service";
