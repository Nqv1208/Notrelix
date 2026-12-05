import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";

import type { GovernanceApiClient } from "../../../core/api/governance.service";
import {
  createWorkspaceRolesService,
  type AccessQuestion,
  type WorkspaceRolesEndpoints,
} from "../../../core/api/workspace-roles.service";

export interface UseWorkspaceRolesDeps {
  readonly api: GovernanceApiClient;
  readonly endpoints: WorkspaceRolesEndpoints;
}

export const workspaceRolesQueryKeys = {
  customRoles: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "governance", "custom-roles"),
  catalog: () => ["governance", "permission-catalog"] as const,
};

export function createUseWorkspaceCustomRoles(deps: UseWorkspaceRolesDeps) {
  const service = createWorkspaceRolesService(deps.api, deps.endpoints);

  return function useWorkspaceCustomRoles(
    workspaceId: string,
    enabled: boolean,
  ) {
    const roles = useQuery({
      queryKey: workspaceRolesQueryKeys.customRoles(workspaceId),
      queryFn: () => service.getCustomRoles(workspaceId),
      enabled: enabled && workspaceId.length > 0,
      retry: false,
    });
    const catalog = useQuery({
      queryKey: workspaceRolesQueryKeys.catalog(),
      queryFn: () => service.getCatalog(),
      enabled,
      retry: false,
      // Product-defined: it changes only with a release.
      staleTime: Infinity,
    });
    return {
      roles: roles.data?.roles ?? null,
      enabled: roles.data?.enabled ?? false,
      catalog: catalog.data ?? null,
      isError: roles.isError || catalog.isError,
    };
  };
}

export interface CustomRoleChangeInput {
  readonly userId: string;
  /** Null removes the member's custom role. */
  readonly roleId: string | null;
}

/**
 * Asks the server why a person can or cannot do one thing. A mutation, not a query: every ask is written
 * to the audit trail, so it runs only when the admin presses Check.
 */
export function createUseAccessExplanation(deps: UseWorkspaceRolesDeps) {
  const service = createWorkspaceRolesService(deps.api, deps.endpoints);

  return function useAccessExplanation(workspaceId: string) {
    return useMutation({
      mutationFn: (question: AccessQuestion) =>
        service.explain(workspaceId, question),
    });
  };
}

export function createUseCustomRoleChange(deps: UseWorkspaceRolesDeps) {
  const service = createWorkspaceRolesService(deps.api, deps.endpoints);

  return function useCustomRoleChange(workspaceId: string) {
    const client = useQueryClient();
    return useMutation({
      mutationFn: ({ userId, roleId }: CustomRoleChangeInput) =>
        roleId
          ? service.assign(workspaceId, userId, roleId)
          : service.remove(workspaceId, userId),
      onSettled: () =>
        client.invalidateQueries({
          queryKey: workspaceRolesQueryKeys.customRoles(workspaceId),
        }),
    });
  };
}
