import { useAccountId } from "@notrelix/query";
import {
  useInfiniteQuery,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../../../core/api/account.service";
import type { CreateAccountInput } from "../../../core/my-accounts";
import { accountQueryKeys } from "../../../query/keys";

interface UseMyAccountsDeps {
  api: AccountApiClient;
  endpoints: AccountEndpoints;
}

/**
 * The Accounts the signed-in person belongs to, a page at a time. The producer owns the list (it reads only the
 * person's own memberships); `loadMore` follows the cursor of the last page.
 */
export function createUseMyAccounts({ api, endpoints }: UseMyAccountsDeps) {
  const service = createAccountService(api, endpoints);

  return function useMyAccounts() {
    const accountId = useAccountId();
    const query = useInfiniteQuery({
      queryKey: accountQueryKeys.myAccounts(accountId),
      queryFn: ({ pageParam }) => service.listMyAccounts(pageParam),
      initialPageParam: undefined as string | undefined,
      getNextPageParam: (last) => last.nextCursor ?? undefined,
      retry: false,
    });
    return {
      accounts: query.data
        ? query.data.pages.flatMap((page) => page.items)
        : null,
      isError: query.isError,
      hasMore: query.hasNextPage,
      loadingMore: query.isFetchingNextPage,
      loadMore: () => void query.fetchNextPage(),
      refetch: () => void query.refetch(),
    };
  };
}

/** Creates an Account; the list is read again afterwards because the producer owns it. */
export function createUseCreateAccount({ api, endpoints }: UseMyAccountsDeps) {
  const service = createAccountService(api, endpoints);

  return function useCreateAccount() {
    const accountId = useAccountId();
    const queryClient = useQueryClient();
    return useMutation({
      mutationFn: (variables: {
        input: CreateAccountInput;
        idempotencyKey: string;
      }) => service.createAccount(variables.input, variables.idempotencyKey),
      onSuccess: () =>
        queryClient.invalidateQueries({
          queryKey: accountQueryKeys.myAccounts(accountId),
        }),
    });
  };
}
