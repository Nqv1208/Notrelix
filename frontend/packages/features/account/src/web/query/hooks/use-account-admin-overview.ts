import { useAccountId } from "@notrelix/query";
import { useQuery } from "@tanstack/react-query";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../../../core/api/account.service";
import { accountQueryKeys } from "../../../query/keys";

interface UseAccountAdminOverviewDeps {
  api: AccountApiClient;
  endpoints: AccountEndpoints;
}

/** The Account administration overview (UC-ACC-H01) for the open workspace. */
export function createUseAccountAdminOverview({
  api,
  endpoints,
}: UseAccountAdminOverviewDeps) {
  const service = createAccountService(api, endpoints);

  return function useAccountAdminOverview(workspaceId: string) {
    const accountId = useAccountId();
    const query = useQuery({
      queryKey: accountQueryKeys.adminOverview(accountId, workspaceId),
      queryFn: () => service.getAdminOverview(workspaceId),
    });
    return {
      overview: query.data ?? null,
      isError: query.isError,
      isFetching: query.isFetching,
      refetch: query.refetch,
    };
  };
}
