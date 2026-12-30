import { useAccountId } from "@notrelix/query";
import { useQueries } from "@tanstack/react-query";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../../../core/api/account.service";
import {
  canSeePlanLabel,
  type AccountPlanLabel,
  type MyAccount,
} from "../../../core/my-accounts";
import { accountQueryKeys } from "../../../query/keys";

interface UseAccountPlanLabelsDeps {
  api: AccountApiClient;
  endpoints: AccountEndpoints;
}

/**
 * The plan name of each listed Account the person owns or administers, by Account id. Other Accounts are not asked
 * (the server refuses them anyway), so they never appear; an answer that fails or is refused is left out too.
 */
export function createUseAccountPlanLabels({
  api,
  endpoints,
}: UseAccountPlanLabelsDeps) {
  const service = createAccountService(api, endpoints);

  return function useAccountPlanLabels(
    accounts: readonly MyAccount[],
  ): Readonly<Record<string, AccountPlanLabel>> {
    const activeAccountId = useAccountId();
    const asked = accounts.filter((account) => canSeePlanLabel(account.myRole));
    const answers = useQueries({
      queries: asked.map((account) => ({
        queryKey: accountQueryKeys.planLabel(activeAccountId, account.id),
        queryFn: () => service.getPlanLabel(account.id),
        retry: false,
        staleTime: 60_000,
      })),
    });
    const labels: Record<string, AccountPlanLabel> = {};
    asked.forEach((account, index) => {
      const label = answers[index]?.data;
      if (label) labels[account.id] = label;
    });
    return labels;
  };
}
