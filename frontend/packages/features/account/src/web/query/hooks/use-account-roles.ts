import { useAccountId } from "@notrelix/query";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../../../core/api/account.service";
import type {
  ArchiveDestination,
  CustomRole,
  RoleDraft,
} from "../../../core/roles";
import { accountQueryKeys } from "../../../query/keys";

interface UseAccountRolesDeps {
  api: AccountApiClient;
  endpoints: AccountEndpoints;
}

export function createUseAccountRoles({ api, endpoints }: UseAccountRolesDeps) {
  const service = createAccountService(api, endpoints);

  return function useAccountRoles(enabled: boolean) {
    const accountId = useAccountId();
    const roles = useQuery({
      queryKey: accountQueryKeys.roles(accountId),
      queryFn: () => service.getCustomRoles(),
      enabled,
      retry: false,
    });
    const catalog = useQuery({
      queryKey: accountQueryKeys.permissionCatalog(accountId),
      queryFn: () => service.getPermissionCatalog(),
      enabled,
      retry: false,
      // Product-defined: it changes only with a release.
      staleTime: Infinity,
    });
    return {
      roles: roles.data ?? null,
      catalog: catalog.data ?? null,
      isError: roles.isError || catalog.isError,
      refetch: () => {
        if (roles.isError) void roles.refetch();
        if (catalog.isError) void catalog.refetch();
      },
      /** Reads the roles again even when the copy held looks fresh. */
      reload: () => void roles.refetch(),
    };
  };
}

export interface RoleSaveInput {
  readonly draft: RoleDraft;
  /** Absent for a new role. */
  readonly role: CustomRole | null;
  readonly idempotencyKey: string;
}

export function createUseRoleSave({ api, endpoints }: UseAccountRolesDeps) {
  const service = createAccountService(api, endpoints);

  return function useRoleSave() {
    const accountId = useAccountId();
    const client = useQueryClient();
    return useMutation({
      mutationFn: ({ draft, role, idempotencyKey }: RoleSaveInput) =>
        role
          ? service.updateCustomRole(
              role.id,
              role.version,
              draft,
              idempotencyKey,
            )
          : service.createCustomRole(draft, idempotencyKey),
      onSuccess: async () => {
        await Promise.all([
          client.invalidateQueries({
            queryKey: accountQueryKeys.roles(accountId),
          }),
          // The overview counts roles too; any workspace's copy is stale.
          client.invalidateQueries({
            queryKey: accountQueryKeys
              .adminOverview(accountId, "")
              .slice(0, -1),
          }),
        ]);
      },
    });
  };
}

export interface RoleArchiveInput {
  readonly role: CustomRole;
  readonly destination: ArchiveDestination | null;
  readonly idempotencyKey: string;
}

export function createUseRoleArchive({ api, endpoints }: UseAccountRolesDeps) {
  const service = createAccountService(api, endpoints);

  return function useRoleArchive() {
    const accountId = useAccountId();
    const client = useQueryClient();
    return useMutation({
      mutationFn: ({ role, destination, idempotencyKey }: RoleArchiveInput) =>
        service.archiveCustomRole(role, destination, idempotencyKey),
      // Settled, not success: a refusal because the holders changed must show the new list too.
      onSettled: async () => {
        await Promise.all([
          client.invalidateQueries({
            queryKey: accountQueryKeys.roles(accountId),
          }),
          client.invalidateQueries({
            queryKey: accountQueryKeys
              .adminOverview(accountId, "")
              .slice(0, -1),
          }),
        ]);
      },
    });
  };
}

export function createUseRoleUsage({ api, endpoints }: UseAccountRolesDeps) {
  const service = createAccountService(api, endpoints);

  return function useRoleUsage(roleId: string | null) {
    const accountId = useAccountId();
    const usage = useQuery({
      queryKey: accountQueryKeys.roleUsage(accountId, roleId ?? ""),
      queryFn: () => service.getRoleUsage(roleId ?? ""),
      enabled: roleId !== null,
      retry: false,
    });
    return {
      usage: usage.data ?? null,
      isError: usage.isError,
      refetch: () => void usage.refetch(),
    };
  };
}
