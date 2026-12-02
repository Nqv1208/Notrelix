import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";

import type { GovernanceApiClient } from "../../../core/api/governance.service";
import {
  createWorkspaceRolesService,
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
      roles: roles.data ?? null,
      catalog: catalog.data ?? null,
      isError: roles.isError || catalog.isError,
    };
  };
}

export interface CustomRoleChangeInput {
  readonly userId: string;
  /** Null removes the member's custom role. */
  readonly roleId: string | null;
  readonly idempotencyKey: string;
}

export function createUseCustomRoleChange(deps: UseWorkspaceRolesDeps) {
  const service = createWorkspaceRolesService(deps.api, deps.endpoints);

  return function useCustomRoleChange(workspaceId: string) {
    const client = useQueryClient();
    return useMutation({
      mutationFn: ({
        userId,
        roleId,
        idempotencyKey,
      }: CustomRoleChangeInput) =>
        roleId
          ? service.assign(workspaceId, userId, roleId, idempotencyKey)
          : service.remove(workspaceId, userId, idempotencyKey),
      onSettled: () =>
        client.invalidateQueries({
          queryKey: workspaceRolesQueryKeys.customRoles(workspaceId),
        }),
    });
  };
}
