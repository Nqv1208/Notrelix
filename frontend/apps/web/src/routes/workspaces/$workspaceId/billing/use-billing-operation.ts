import { useEffect, useRef, useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import type { BillingOperationUi } from "@notrelix/features-workspace/web";
import { workspaceQueryKey } from "@notrelix/query";
import type { BillingOperationResult } from "./billing-api";

/** How often a pending operation is read again. The provider call runs outside the request, so the page waits for it. */
export const OPERATION_POLL_MS = 1500;

interface OperationApi {
  startCheckout(
    workspaceId: string,
    operationId: string,
    planCode: string,
  ): Promise<BillingOperationResult>;
  openPortal(
    workspaceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
  operation(
    workspaceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
}

export type BillingOperationKind = "checkout" | "portal";

function refusal(failure: unknown): BillingOperationUi {
  // The specific refusal is the problem's ruleCode; its errorCode is only the category (CONFLICT).
  const rule = (failure as { ruleCode?: unknown } | null)?.ruleCode;
  return rule === "billing.operation.already-subscribed"
    ? "alreadySubscribed"
    : rule === "billing.operation.no-customer"
      ? "noCustomer"
      : "failed";
}

/**
 * One billing operation from the page: a checkout of a plan or the provider's portal. A click stores the operation and gets
 * its id; the page reads the operation until it settles, then sends the browser to the provider's hosted page once. One id
 * per click intent, so a second click while it runs reuses it and never starts a second provider session. A failed or unknown
 * operation is final: the next click starts a new one.
 */
export function useBillingOperation(
  api: OperationApi,
  workspaceId: string,
  kind: BillingOperationKind,
  redirect: (url: string) => void = (url) => window.location.assign(url),
  pollMs: number = OPERATION_POLL_MS,
): { state: BillingOperationUi; start: (planCode?: string) => void } {
  const [operationId, setOperationId] = useState<string | null>(null);
  const [refused, setRefused] = useState<BillingOperationUi | null>(null);
  const sent = useRef<string | null>(null);
  // The id lives in a ref as well, so a click right after a final failure already reads the cleared value.
  const idRef = useRef<string | null>(null);

  const accept = useMutation({
    mutationFn: (planCode?: string) => {
      const id = idRef.current ?? (idRef.current = crypto.randomUUID());
      setOperationId(id);
      setRefused(null);
      return kind === "checkout"
        ? api.startCheckout(workspaceId, id, planCode ?? "")
        : api.openPortal(workspaceId, id);
    },
    onError: (failure) => {
      idRef.current = null;
      setOperationId(null);
      setRefused(refusal(failure));
    },
  });

  const read = useQuery({
    queryKey: workspaceQueryKey(
      workspaceId,
      "billing",
      "operation",
      operationId ?? "none",
    ),
    queryFn: () => api.operation(workspaceId, operationId ?? ""),
    enabled: operationId !== null && accept.isSuccess,
    retry: false,
    refetchInterval: (query) =>
      query.state.data?.status === "Pending" ? pollMs : false,
  });

  const settled = read.data;
  const url =
    settled?.status === "Succeeded" && settled.url !== null
      ? settled.url
      : null;
  useEffect(() => {
    if (url !== null && sent.current !== operationId) {
      sent.current = operationId;
      redirect(url);
    }
  }, [url, operationId, redirect]);

  let state: BillingOperationUi = refused ?? "idle";
  if (operationId !== null) {
    if (read.isError) state = "failed";
    else if (settled?.status === "Failed") state = "failed";
    else if (settled?.status === "Unknown") state = "unknown";
    else if (settled?.status === "Succeeded")
      state = url !== null ? "redirecting" : "failed";
    else state = "pending";
  }

  return {
    state,
    start: (planCode) => {
      // A settled failure is final: forget it, so this click is a new operation.
      if (state === "failed" || state === "unknown") {
        idRef.current = null;
        setOperationId(null);
        sent.current = null;
      }
      if (state === "pending" || state === "redirecting") return;
      accept.mutate(planCode);
    },
  };
}
