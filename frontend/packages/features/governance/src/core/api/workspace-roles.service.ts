import {
  parseCatalogBaselines,
  parseWorkspaceRoleList,
  type CatalogBaseline,
  type WorkspaceRoleList,
} from "../workspace-roles";
import type { GovernanceApiClient } from "./governance.service";

export interface WorkspaceRolesEndpoints {
  readonly workspaceRoles: (workspaceId: string) => string;
  readonly memberCustomRole: (workspaceId: string, userId: string) => string;
  readonly permissionCatalog: string;
}

// The Members page shows its own failure states; the global toast would repeat them.
const QUIET = { skipGlobalErrorToast: true } as const;

export function createWorkspaceRolesService(
  api: GovernanceApiClient,
  endpoints: WorkspaceRolesEndpoints,
) {
  return {
    async getCustomRoles(workspaceId: string): Promise<WorkspaceRoleList> {
      return parseWorkspaceRoleList(
        await api.get<unknown>(endpoints.workspaceRoles(workspaceId), QUIET),
      );
    },

    async getCatalog(): Promise<CatalogBaseline[]> {
      return parseCatalogBaselines(
        await api.get<unknown>(endpoints.permissionCatalog, QUIET),
      );
    },

    async assign(
      workspaceId: string,
      userId: string,
      roleId: string,
    ): Promise<void> {
      await api.put<unknown>(
        endpoints.memberCustomRole(workspaceId, userId),
        { roleId },
        QUIET,
      );
    },

    async remove(workspaceId: string, userId: string): Promise<void> {
      await api.delete<unknown>(
        endpoints.memberCustomRole(workspaceId, userId),
        QUIET,
      );
    },
  };
}
