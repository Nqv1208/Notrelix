import { useAccountId } from "@notrelix/query";
import { useQuery } from "@tanstack/react-query";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../../../core/api/account.service";
import { accountQueryKeys } from "../../../query/keys";

interface UseCurrentAccountDeps {
  api: AccountApiClient;
  endpoints: AccountEndpoints;
}

export function createUseCurrentAccount({
  api,
  endpoints,
}: UseCurrentAccountDeps) {
  const service = createAccountService(api, endpoints);

  return function useCurrentAccount() {
    const accountId = useAccountId();
    const query = useQuery({
      queryKey: accountQueryKeys.current(accountId),
      queryFn: () => service.getCurrentAccount(),
      staleTime: 60_000,
    });
    return query.data ?? null;
  };
}
