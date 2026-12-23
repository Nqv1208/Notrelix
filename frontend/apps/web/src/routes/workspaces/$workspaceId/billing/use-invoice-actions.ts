import { useEffect, useRef } from "react";
import type { BillingPaymentUi } from "@notrelix/features-workspace/web";
import type { BillingOperationResult } from "./billing-api";
import { OPERATION_POLL_MS, useOperationRun } from "./use-billing-operation";

interface InvoiceApi {
  payInvoice(
    workspaceId: string,
    invoiceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
  requestInvoiceDocument(
    workspaceId: string,
    invoiceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
  operation(
    workspaceId: string,
    operationId: string,
  ): Promise<BillingOperationResult>;
}

/**
 * One payment attempt of an invoice. The attempt ending well is not the invoice being paid: only the provider's own report
 * does that, so the page reads the invoice again (`onSettled`) and keeps saying that the payment waits.
 */
export function useInvoicePayment(
  api: InvoiceApi,
  workspaceId: string,
  onSettled: () => void,
  pollMs: number = OPERATION_POLL_MS,
): {
  state: BillingPaymentUi;
  actionUrl: string | null;
  pay: (invoiceId: string) => void;
  reset: () => void;
} {
  const { run, start, reset } = useOperationRun<string>(
    api,
    workspaceId,
    (id, invoiceId) => api.payInvoice(workspaceId, invoiceId, id),
    pollMs,
  );
  const settled = run.phase !== "idle" && run.phase !== "running";
  const notify = useRef(onSettled);
  notify.current = onSettled;
  useEffect(() => {
    if (settled) notify.current();
  }, [settled, run.phase]);

  const actionUrl = run.phase === "succeeded" ? run.url : null;
  const state: BillingPaymentUi =
    run.phase === "idle"
      ? "idle"
      : run.phase === "running"
        ? "sending"
        : run.phase === "succeeded"
          ? actionUrl !== null
            ? "action"
            : "sent"
          : run.phase === "unknown"
            ? "unknown"
            : run.phase === "failed"
              ? run.errorCode === "billing.provider.declined"
                ? "declined"
                : "failed"
              : run.phase === "refused" &&
                  run.rule === "billing.invoice.not-payable"
                ? "notPayable"
                : "failed";
  return { state, actionUrl, pay: start, reset };
}

/** Opens the provider's file. It answers with an attachment, so the page stays where it is. */
function openFile(url: string): void {
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.rel = "noopener noreferrer";
  anchor.download = "";
  anchor.click();
}

/** Prepares a fresh link to an invoice's document and opens it once. */
export function useInvoiceDocument(
  api: InvoiceApi,
  workspaceId: string,
  open: (url: string) => void = openFile,
  pollMs: number = OPERATION_POLL_MS,
): {
  state: "idle" | "preparing" | "failed";
  download: (invoiceId: string) => void;
  reset: () => void;
} {
  const { run, start, reset } = useOperationRun<string>(
    api,
    workspaceId,
    (id, invoiceId) => api.requestInvoiceDocument(workspaceId, invoiceId, id),
    pollMs,
  );
  const opened = useRef<string | null>(null);
  const id = run.phase === "succeeded" ? run.id : null;
  const url = run.phase === "succeeded" ? run.url : null;
  useEffect(() => {
    if (url !== null && opened.current !== id) {
      opened.current = id;
      open(url);
    }
  }, [url, id, open]);
  const state =
    run.phase === "running"
      ? "preparing"
      : run.phase === "idle" || url !== null
        ? "idle"
        : "failed";
  return { state, download: start, reset };
}
