import { useCallback, useEffect, useRef } from "react";
import { useSearch } from "@tanstack/react-router";
import {
  useInfiniteQuery,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import {
  BillingInvoicesSurface,
  useBillingCopy,
  type BillingInvoicesProps,
} from "@notrelix/features-workspace/web";
import { useFormatters } from "@notrelix/i18n";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import type { BillingSearch } from "../../../../router/schemas/billing-search-schema";
import { billingKeys, useBillingApi, useBillingLinks } from "./use-billing";
import { useInvoiceDocument, useInvoicePayment } from "./use-invoice-actions";

const ROUTE = "/workspaces/$workspaceId/billing";
const PENDING_POLL_MS = 3000;
/** After two minutes without an answer the page asks less often; the bank may take an hour. */
const PENDING_SLOW_POLL_MS = 20_000;
const PENDING_FAST_READS = 40;

const kindOf = (error: unknown): unknown =>
  (error as { kind?: unknown } | null)?.kind;

/** The invoices of the account (`?view=invoices`), on the producer's contract in every backend. */
export function BillingInvoicesPage({ accountName }: { accountName?: string }) {
  const { workspaceId } = useWorkspaceContext();
  const copy = useBillingCopy();
  const formatters = useFormatters();
  const api = useBillingApi();
  const links = useBillingLinks();
  const queryClient = useQueryClient();
  const search: BillingSearch = useSearch({ from: ROUTE });

  const list = useInfiniteQuery({
    queryKey: billingKeys.invoices(workspaceId),
    queryFn: ({ pageParam }) => api.invoices(workspaceId, pageParam),
    initialPageParam: null as string | null,
    getNextPageParam: (page) => page.nextCursor,
    retry: false,
  });
  const invoices = list.data?.pages.flatMap((page) => page.invoices);
  const selectedId = search.invoice ?? invoices?.[0]?.id ?? null;
  const detail = useQuery({
    queryKey: billingKeys.invoice(workspaceId, selectedId ?? ""),
    queryFn: () => api.invoice(workspaceId, selectedId ?? ""),
    enabled: selectedId !== null,
    retry: false,
    refetchInterval: (query) =>
      query.state.data?.paymentPending
        ? query.state.dataUpdateCount < PENDING_FAST_READS
          ? PENDING_POLL_MS
          : PENDING_SLOW_POLL_MS
        : false,
  });

  const refresh = useCallback(
    () =>
      void queryClient.invalidateQueries({
        queryKey: billingKeys.all(workspaceId),
      }),
    [queryClient, workspaceId],
  );
  const payment = useInvoicePayment(api, workspaceId, refresh);
  const file = useInvoiceDocument(api, workspaceId);
  // Notes belong to the invoice they were made on.
  const { reset: resetPayment } = payment;
  const { reset: resetFile } = file;
  useEffect(() => {
    resetPayment();
    resetFile();
  }, [selectedId, resetPayment, resetFile]);

  // Once the invoice leaves the wait, the list, the plan and the subscription may have moved with it.
  const waiting = detail.data?.paymentPending === true;
  const wasWaiting = useRef(false);
  useEffect(() => {
    if (wasWaiting.current && !waiting) refresh();
    wasWaiting.current = waiting;
  }, [waiting, refresh]);

  const state: BillingInvoicesProps["state"] = invoices
    ? {
        status: "ready",
        data: { invoices, hasMore: list.hasNextPage },
      }
    : list.isError
      ? { status: kindOf(list.error) === "forbidden" ? "forbidden" : "error" }
      : { status: "loading" };
  const detailState: BillingInvoicesProps["detail"] =
    selectedId === null
      ? null
      : detail.data
        ? { status: "ready", data: detail.data }
        : detail.isError
          ? {
              status:
                kindOf(detail.error) === "not_found" ? "missing" : "error",
            }
          : { status: "loading" };

  return (
    <BillingInvoicesSurface
      copy={copy}
      formatters={formatters}
      links={links}
      accountName={accountName}
      state={state}
      selectedId={selectedId}
      detail={detailState}
      more={
        list.isFetchingNextPage
          ? "loading"
          : list.isFetchNextPageError
            ? "failed"
            : "idle"
      }
      onMore={() => void list.fetchNextPage()}
      payment={{
        state: payment.state,
        actionUrl: payment.actionUrl,
        onPay: payment.pay,
      }}
      document={{ state: file.state, onDownload: file.download }}
      onRetry={() => void list.refetch()}
      onRetryDetail={() => void detail.refetch()}
    />
  );
}
