import { useCallback, useMemo, useRef, useState } from "react";
import {
  AccountAccountsSurface,
  createAccountFailureOf,
  createUseAccountPlanLabels,
  createUseCreateAccount,
  createUseMyAccounts,
  useAccountAccountsCopy,
  useOpenAccount,
  type AccountSection,
  type CreateAccountFailure,
  type CreateAccountInput,
} from "@notrelix/features-account";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useToast } from "./use-account-pages";

/** Your accounts (Acc-List, Acc-Create): the Accounts the person belongs to, and the way to create another. */
export function AccountAccountsPage() {
  const copy = useAccountAccountsCopy();
  const { api: runtimeClient } = useAppRuntime();
  const deps = useMemo(
    () => ({ api: runtimeClient.api, endpoints: runtimeClient.endpoints }),
    [runtimeClient],
  );
  const useMyAccounts = useMemo(() => createUseMyAccounts(deps), [deps]);
  const useCreateAccount = useMemo(() => createUseCreateAccount(deps), [deps]);
  const useAccountPlanLabels = useMemo(
    () => createUseAccountPlanLabels(deps),
    [deps],
  );
  const list = useMyAccounts();
  const planLabels = useAccountPlanLabels(list.accounts ?? []);
  const opener = useOpenAccount();
  const createAccount = useCreateAccount();
  const [open, setOpen] = useState(false);
  const [failure, setFailure] = useState<CreateAccountFailure | null>(null);
  const [notice, showNotice] = useToast();
  // One key per Account asked for: a retry of the same name and address replays the first answer, while a changed body
  // (a new address after "taken") gets a new key because the producer refuses a different body under one key.
  const attempt = useRef({ body: "", key: crypto.randomUUID() });

  const accounts = useMemo<AccountSection<NonNullable<typeof list.accounts>>>(
    () =>
      list.accounts
        ? { status: "ready", data: list.accounts }
        : list.isError
          ? { status: "error" }
          : { status: "loading" },
    [list.accounts, list.isError],
  );

  const onOpenChange = useCallback((next: boolean) => {
    if (next) attempt.current = { body: "", key: crypto.randomUUID() };
    setFailure(null);
    setOpen(next);
  }, []);

  const onSubmit = useCallback(
    async (input: CreateAccountInput) => {
      setFailure(null);
      const body = JSON.stringify(input);
      if (attempt.current.body !== body)
        attempt.current = { body, key: crypto.randomUUID() };
      try {
        const created = await createAccount.mutateAsync({
          input,
          idempotencyKey: attempt.current.key,
        });
        setOpen(false);
        showNotice(copy.create.created.replace("{{name}}", created.name));
      } catch (error) {
        setFailure(createAccountFailureOf(error));
      }
    },
    [createAccount, copy, showNotice],
  );

  return (
    <AccountAccountsSurface
      copy={copy}
      accounts={accounts}
      hasMore={list.hasMore}
      loadingMore={list.loadingMore}
      onLoadMore={list.loadMore}
      onRetry={list.refetch}
      notice={notice}
      create={{
        open,
        pending: createAccount.isPending,
        failure,
        onOpenChange,
        onSubmit: (input) => void onSubmit(input),
      }}
      planLabels={planLabels}
      onOpen={opener.open}
      activeAccountId={opener.activeAccountId}
      openingId={opener.opening}
      refusal={opener.refusal}
    />
  );
}
