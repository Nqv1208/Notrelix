import {
  parseAccessExplanation,
  parseCatalogBaselines,
  type AccessExplanation,
  parseWorkspaceRoleList,
  type CatalogBaseline,
  type WorkspaceRoleList,
} from "../workspace-roles";
import type { GovernanceApiClient } from "./governance.service";

export interface WorkspaceRolesEndpoints {
  readonly workspaceRoles: (workspaceId: string) => string;
  readonly memberCustomRole: (workspaceId: string, userId: string) => string;
  readonly permissionCatalog: string;
  readonly accessExplanations?: (workspaceId: string) => string;
}

export interface AccessQuestion {
  readonly userId: string;
  readonly action: string;
  readonly resource?: { readonly kind: string; readonly id: string } | null;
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

    async explain(
      workspaceId: string,
      question: AccessQuestion,
    ): Promise<AccessExplanation> {
      if (!endpoints.accessExplanations)
        throw new Error("The access explanation endpoint is not wired.");
      const query = new URLSearchParams({
        userId: question.userId,
        action: question.action,
      });
      if (question.resource) {
        query.set("resourceKind", question.resource.kind);
        query.set("resourceId", question.resource.id);
      }
      return parseAccessExplanation(
        await api.get<unknown>(
          `${endpoints.accessExplanations(workspaceId)}?${query.toString()}`,
          QUIET,
        ),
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
