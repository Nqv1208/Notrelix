import { useMemo } from "react";
import {
  AccountAccountsSurface,
  createUseAccountPlanLabels,
  createUseMyAccounts,
  useAccountAccountsCopy,
  useOpenAccount,
  type AccountSection,
} from "@notrelix/features-account";
import { useAppRuntime } from "@notrelix/runtime-web";

/** Your accounts (Acc-List): the Accounts the person belongs to, with their role in each. */
export function AccountAccountsPage() {
  const copy = useAccountAccountsCopy();
  const { api: runtimeClient } = useAppRuntime();
  const useMyAccounts = useMemo(
    () =>
      createUseMyAccounts({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const useAccountPlanLabels = useMemo(
    () =>
      createUseAccountPlanLabels({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const list = useMyAccounts();
  const planLabels = useAccountPlanLabels(list.accounts ?? []);
  const opener = useOpenAccount();
  const accounts = useMemo<AccountSection<NonNullable<typeof list.accounts>>>(
    () =>
      list.accounts
        ? { status: "ready", data: list.accounts }
        : list.isError
          ? { status: "error" }
          : { status: "loading" },
    [list.accounts, list.isError],
  );
  return (
    <AccountAccountsSurface
      copy={copy}
      accounts={accounts}
      hasMore={list.hasMore}
      loadingMore={list.loadingMore}
      onLoadMore={list.loadMore}
      onRetry={list.refetch}
      planLabels={planLabels}
      onOpen={opener.open}
      activeAccountId={opener.activeAccountId}
      openingId={opener.opening}
      refusal={opener.refusal}
    />
  );
}
