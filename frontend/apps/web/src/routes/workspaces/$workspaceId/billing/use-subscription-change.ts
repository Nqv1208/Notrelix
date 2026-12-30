import { useEffect, useRef, useState } from "react";
import type { BillingSubscriptionChangeUi } from "@notrelix/features-workspace/web";
import type { BillingOperationResult } from "./billing-api";
import { OPERATION_POLL_MS, useOperationRun } from "./use-billing-operation";

interface SubscriptionApi {
  changeSubscription(
    workspaceId: string,
    operationId: string,
    change: "cancel" | "resume",
    expectedVersion: number,
  ): Promise<BillingOperationResult | null>;
  operation(
    workspaceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
}

function refusal(rule: string | null): BillingSubscriptionChangeUi {
  switch (rule) {
    case "billing.subscription.stale":
      return "stale";
    case "billing.subscription.change-pending":
      return "busy";
    case "billing.subscription.not-managed":
      return "notManaged";
    default:
      return "failed";
  }
}

/**
 * One request to cancel the subscription or to keep it. The provider taking the request does not change the subscription: only
 * its own report does, so every end reads the subscription again (`refresh`) and the read says what is waited for. The click
 * stays busy until that read is back.
 */
export function useSubscriptionChange(
  api: SubscriptionApi,
  workspaceId: string,
  refresh: () => Promise<unknown>,
  pollMs: number = OPERATION_POLL_MS,
): {
  state: BillingSubscriptionChangeUi;
  ask: (change: "cancel" | "resume", expectedVersion: number) => void;
} {
  const { run, start } = useOperationRun<{
    change: "cancel" | "resume";
    expectedVersion: number;
  }>(
    api,
    workspaceId,
    (id, { change, expectedVersion }) =>
      api.changeSubscription(workspaceId, id, change, expectedVersion),
    pollMs,
  );
  const [refreshing, setRefreshing] = useState(false);
  const read = useRef(refresh);
  read.current = refresh;
  const settled = run.phase !== "idle" && run.phase !== "running";
  useEffect(() => {
    if (!settled) return;
    let current = true;
    setRefreshing(true);
    void read
      .current()
      .catch(() => undefined)
      .then(() => {
        if (current) setRefreshing(false);
      });
    return () => {
      current = false;
    };
  }, [settled, run.phase]);

  const state: BillingSubscriptionChangeUi =
    run.phase === "running" || refreshing
      ? "sending"
      : run.phase === "idle" || run.phase === "succeeded"
        ? "idle"
        : run.phase === "refused"
          ? refusal(run.rule)
          : run.phase === "failed"
            ? "failed"
            : "unknown";
  return {
    state,
    ask: (change, expectedVersion) => {
      if (!refreshing) start({ change, expectedVersion });
    },
  };
}
