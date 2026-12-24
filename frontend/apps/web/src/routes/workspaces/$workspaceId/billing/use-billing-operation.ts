import { useCallback, useEffect, useRef, useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import type { BillingOperationUi } from "@notrelix/features-workspace/web";
import { workspaceQueryKey } from "@notrelix/query";
import type { BillingOperationResult } from "./billing-api";

/** How often a pending operation is read again. The provider call runs outside the request, so the page waits for it. */
export const OPERATION_POLL_MS = 1500;

interface OperationReader {
  operation(
    workspaceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
}

interface OperationApi extends OperationReader {
  startCheckout(
    workspaceId: string,
    operationId: string,
    planCode: string,
  ): Promise<BillingOperationResult>;
  openPortal(
    workspaceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
}

export type BillingOperationKind = "checkout" | "portal";

/**
 * Where one stored operation stands. `refused` is the answer to the click itself (nothing was stored, or the answer was lost),
 * with the rule that refused it; the other ends come from the operation.
 */
export type OperationRun =
  | { readonly phase: "idle" | "running" | "unknown" | "unreadable" }
  | { readonly phase: "refused"; readonly rule: string | null }
  | { readonly phase: "failed"; readonly errorCode: string | null }
  | {
      readonly phase: "succeeded";
      readonly id: string;
      readonly url: string | null;
    };

/**
 * Stores an operation on a click and reads it until it settles. An answer with no operation means that there was nothing to do:
 * it ends as succeeded at once. One id per click intent, so a click while it runs is the same
 * operation; a settled one is final and the next click starts a new one.
 */
export function useOperationRun<TArg>(
  api: OperationReader,
  workspaceId: string,
  send: (
    operationId: string,
    arg: TArg,
  ) => Promise<BillingOperationResult | null>,
  pollMs: number = OPERATION_POLL_MS,
): { run: OperationRun; start: (arg: TArg) => void; reset: () => void } {
  // What the server answers may be an operation that was already pending, so the id to read is the answer's.
  const [operationId, setOperationId] = useState<string | null>(null);
  const [refused, setRefused] = useState<{ rule: string | null } | null>(null);
  const [nothingToDo, setNothingToDo] = useState<string | null>(null);
  // The id lives in a ref as well, so a click right after a final failure already reads the cleared value.
  const idRef = useRef<string | null>(null);

  const accept = useMutation({
    mutationFn: (arg: TArg) => {
      const id = idRef.current ?? (idRef.current = crypto.randomUUID());
      setRefused(null);
      return send(id, arg);
    },
    onSuccess: (accepted) => {
      if (accepted) setOperationId(accepted.id);
      else setNothingToDo(idRef.current);
    },
    onError: (failure) => {
      idRef.current = null;
      setOperationId(null);
      // The specific refusal is the problem's ruleCode; its errorCode is only the category (CONFLICT).
      const rule = (failure as { ruleCode?: unknown } | null)?.ruleCode;
      setRefused({ rule: typeof rule === "string" ? rule : null });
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
    enabled: operationId !== null,
    retry: false,
    refetchInterval: (query) =>
      query.state.data?.status === "Pending" ? pollMs : false,
  });

  const settled = read.data;
  const reset = useCallback(() => {
    idRef.current = null;
    setOperationId(null);
    setRefused(null);
    setNothingToDo(null);
  }, []);

  let run: OperationRun = { phase: "idle" };
  if (refused) run = { phase: "refused", rule: refused.rule };
  else if (accept.isPending) run = { phase: "running" };
  else if (nothingToDo !== null)
    run = { phase: "succeeded", id: nothingToDo, url: null };
  else if (operationId !== null) {
    if (read.isError) run = { phase: "unreadable" };
    else if (settled?.status === "Failed")
      run = { phase: "failed", errorCode: settled.errorCode };
    else if (settled?.status === "Unknown") run = { phase: "unknown" };
    else if (settled?.status === "Succeeded")
      run = { phase: "succeeded", id: operationId, url: settled.url };
    else run = { phase: "running" };
  }

  return {
    run,
    start: (arg) => {
      if (run.phase === "running") return;
      if (run.phase !== "idle") reset();
      accept.mutate(arg);
    },
    reset,
  };
}

function refusal(rule: string | null): BillingOperationUi {
  return rule === "billing.operation.already-subscribed"
    ? "alreadySubscribed"
    : rule === "billing.operation.no-customer"
      ? "noCustomer"
      : "failed";
}

/**
 * A checkout of a plan or the provider's portal from the page: when the operation has its hosted page the browser is sent
 * there once. An operation without one, or one that failed, can be started again.
 */
export function useBillingOperation(
  api: OperationApi,
  workspaceId: string,
  kind: BillingOperationKind,
  redirect: (url: string) => void = (url) => window.location.assign(url),
  pollMs: number = OPERATION_POLL_MS,
): { state: BillingOperationUi; start: (planCode?: string) => void } {
  const { run, start } = useOperationRun<string | undefined>(
    api,
    workspaceId,
    (id, planCode) =>
      kind === "checkout"
        ? api.startCheckout(workspaceId, id, planCode ?? "")
        : api.openPortal(workspaceId, id),
    pollMs,
  );
  const sent = useRef<string | null>(null);
  const id = run.phase === "succeeded" ? run.id : null;
  const url = run.phase === "succeeded" ? run.url : null;
  useEffect(() => {
    if (url !== null && sent.current !== id) {
      sent.current = id;
      redirect(url);
    }
  }, [url, id, redirect]);

  const state: BillingOperationUi =
    run.phase === "idle"
      ? "idle"
      : run.phase === "running"
        ? "pending"
        : run.phase === "unknown"
          ? "unknown"
          : run.phase === "refused"
            ? refusal(run.rule)
            : url !== null
              ? "redirecting"
              : "failed";

  return {
    state,
    start: (planCode) => {
      if (state === "redirecting") return;
      start(planCode);
    },
  };
}
