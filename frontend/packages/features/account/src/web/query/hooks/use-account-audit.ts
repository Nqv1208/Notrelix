import { useMemo } from "react";
import { useAccountId } from "@notrelix/query";
import { useInfiniteQuery } from "@tanstack/react-query";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../../../core/api/account.service";
import type {
  AccountAuditArea,
  AccountAuditCursor,
  AccountAuditWindow,
} from "../../../core/types/account";
import { accountQueryKeys } from "../../../query/keys";

interface UseAccountAuditDeps {
  api: AccountApiClient;
  endpoints: AccountEndpoints;
}

const WINDOW_DAYS: Record<AccountAuditWindow, number | null> = {
  "7d": 7,
  "30d": 30,
  "90d": 90,
  all: null,
};

export function auditWindowStart(
  window: AccountAuditWindow,
  now: number,
): string | null {
  const days = WINDOW_DAYS[window];
  return days === null ? null : new Date(now - days * 86_400_000).toISOString();
}

export function createUseAccountAudit({ api, endpoints }: UseAccountAuditDeps) {
  const service = createAccountService(api, endpoints);

  return function useAccountAudit(
    area: AccountAuditArea,
    window: AccountAuditWindow,
    enabled: boolean,
  ) {
    const accountId = useAccountId();
    // Fixed per filter, so "load more" pages stay inside the window the first page used.
    const from = useMemo(() => auditWindowStart(window, Date.now()), [window]);
    const query = useInfiniteQuery({
      queryKey: accountQueryKeys.audit(accountId, area, window),
      queryFn: ({ pageParam }) => service.getAuditPage(area, from, pageParam),
      initialPageParam: null as AccountAuditCursor | null,
      getNextPageParam: (last) => last.next,
      enabled,
      retry: false,
    });
    const entries = useMemo(
      () => query.data?.pages.flatMap((page) => page.entries) ?? null,
      [query.data],
    );
    return {
      entries,
      isError: query.isError && !query.data,
      isMoreError: query.isFetchNextPageError,
      hasMore: query.hasNextPage,
      isFetchingMore: query.isFetchingNextPage,
      fetchMore: query.fetchNextPage,
      refetch: query.refetch,
    };
  };
}
