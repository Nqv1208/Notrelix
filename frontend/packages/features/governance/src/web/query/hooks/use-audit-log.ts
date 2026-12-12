import { useInfiniteQuery, useMutation } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import type { AuditLogFilters } from "../../../core/audit-log";
import {
  createAuditLogService,
  type AuditLogApiClient,
  type AuditLogEndpoints,
} from "../../../core/api/audit-log.service";

export interface UseAuditLogDeps {
  readonly api: AuditLogApiClient;
  readonly endpoints: AuditLogEndpoints;
}

export const auditLogQueryKeys = {
  list: (workspaceId: string, filters: AuditLogFilters) =>
    workspaceQueryKey(workspaceId, "governance", "audit-log", filters),
};

/** The audit rows of a workspace, newest first, paged by the server's cursor. */
export function createUseAuditLog(deps: UseAuditLogDeps) {
  const service = createAuditLogService(deps.api, deps.endpoints);

  return function useAuditLog(
    workspaceId: string,
    filters: AuditLogFilters,
    enabled: boolean,
  ) {
    const query = useInfiniteQuery({
      queryKey: auditLogQueryKeys.list(workspaceId, filters),
      queryFn: ({ pageParam }) => service.list(workspaceId, filters, pageParam),
      initialPageParam: null as string | null,
      getNextPageParam: (last) => last.nextCursor,
      enabled: enabled && workspaceId.length > 0,
      retry: false,
    });
    return {
      rows: query.data ? query.data.pages.flatMap((page) => page.items) : null,
      hasMore: query.hasNextPage,
      isFetchingMore: query.isFetchingNextPage,
      isError: query.isError && !query.data,
      isMoreError: query.isError && !!query.data,
      error: query.error,
      fetchMore: () => void query.fetchNextPage(),
      refetch: () => void query.refetch(),
    };
  };
}

/** A mutation, not a query: each export is audited, so it runs only when the Owner presses Export. */
export function createUseAuditLogExport(deps: UseAuditLogDeps) {
  const service = createAuditLogService(deps.api, deps.endpoints);

  return function useAuditLogExport(workspaceId: string) {
    return useMutation({
      mutationFn: (filters: AuditLogFilters) =>
        service.exportCsv(workspaceId, filters),
    });
  };
}
