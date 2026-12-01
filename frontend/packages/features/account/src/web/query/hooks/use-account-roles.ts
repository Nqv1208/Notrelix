import { useAccountId } from "@notrelix/query";
import { useQuery } from "@tanstack/react-query";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../../../core/api/account.service";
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
    };
  };
}
