import { act, type ReactNode } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { BillingOperationResult } from "../billing-api";
import { useInvoiceDocument, useInvoicePayment } from "../use-invoice-actions";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const answer = (
  id: string,
  status: BillingOperationResult["status"],
  rest: Partial<BillingOperationResult> = {},
): BillingOperationResult => ({
  id,
  status,
  url: null,
  errorCode: null,
  ...rest,
});

let root: Root | null = null;
let host: HTMLDivElement | null = null;
afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

/** Mounts both hooks with a fake api; the answers of `operation` are chosen by the read count. */
function setup(reads: (id: string, n: number) => BillingOperationResult) {
  let read = 0;
  const api = {
    payInvoice: vi.fn(async (_ws: string, _invoice: string, id: string) =>
      answer(id, "Pending"),
    ),
    requestInvoiceDocument: vi.fn(
      async (_ws: string, _invoice: string, id: string) =>
        answer(id, "Pending"),
    ),
    operation: vi.fn(async (_ws: string, id: string) => reads(id, read++)),
  };
  const onSettled = vi.fn();
  const open = vi.fn();
  const result: {
    payment: ReturnType<typeof useInvoicePayment>;
    file: ReturnType<typeof useInvoiceDocument>;
  } = { payment: undefined as never, file: undefined as never };
  function Probe(): ReactNode {
    result.payment = useInvoicePayment(api, "ws-1", onSettled, 20);
    result.file = useInvoiceDocument(api, "ws-1", open, 20);
    return null;
  }
  const client = new QueryClient();
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  act(() =>
    root!.render(
      <QueryClientProvider client={client}>
        <Probe />
      </QueryClientProvider>,
    ),
  );
  return { api, onSettled, open, result };
}

async function until(check: () => boolean) {
  for (let i = 0; i < 100 && !check(); i++) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 10));
    });
  }
  expect(check()).toBe(true);
}

describe("useInvoicePayment", () => {
  it("FUI[workspace.billing-invoice-payment:sent] a payment the provider took is sent, not paid, and the invoice is read again", async () => {
    const { api, onSettled, result } = setup((id, n) =>
      answer(id, n < 2 ? "Pending" : "Succeeded"),
    );
    await act(async () => {
      result.payment.pay("inv-1");
      result.payment.pay("inv-1");
    });
    await until(() => result.payment.state === "sending");
    await act(async () => result.payment.pay("inv-1"));
    await until(() => result.payment.state === "sent");

    expect(new Set(api.payInvoice.mock.calls.map((call) => call[2])).size).toBe(
      1,
    );
    expect(result.payment.actionUrl).toBeNull();
    expect(onSettled).toHaveBeenCalledOnce();
  });

  it("FUI[workspace.billing-invoice-payment:existing] follows the attempt the server already had", async () => {
    const { api, result } = setup((id) => answer(id, "Succeeded"));
    api.payInvoice.mockResolvedValueOnce(answer("first-attempt", "Pending"));
    await act(async () => result.payment.pay("inv-1"));
    await until(() => result.payment.state === "sent");
    expect(api.operation).toHaveBeenCalledWith("ws-1", "first-attempt");
  });

  it("FUI[workspace.billing-invoice-payment:results] tells the ends of an attempt apart, and the next click is a new one", async () => {
    let next = answer("", "Failed", { errorCode: "billing.provider.declined" });
    const { api, result } = setup((id) => ({ ...next, id }));
    await act(async () => result.payment.pay("inv-1"));
    await until(() => result.payment.state === "declined");

    next = answer("", "Succeeded", {
      url: "https://invoice.stripe.com/i/test_1",
    });
    await act(async () => result.payment.pay("inv-1"));
    await until(() => result.payment.state === "action");
    expect(result.payment.actionUrl).toBe(next.url);

    next = answer("", "Unknown");
    await act(async () => result.payment.pay("inv-1"));
    await until(() => result.payment.state === "unknown");

    api.payInvoice.mockRejectedValueOnce({
      ruleCode: "billing.invoice.not-payable",
    });
    await act(async () => result.payment.pay("inv-1"));
    await until(() => result.payment.state === "notPayable");
    expect(new Set(api.payInvoice.mock.calls.map((call) => call[2])).size).toBe(
      4,
    );

    await act(async () => result.payment.reset());
    expect(result.payment.state).toBe("idle");
  });
});

describe("useInvoiceDocument", () => {
  it("FUI[workspace.billing-invoice-document:open] opens a fresh link once per request", async () => {
    const url = "https://pay.stripe.com/invoice/acct_1/test_1/pdf";
    const { open, result } = setup((id, n) =>
      n === 0 ? answer(id, "Pending") : answer(id, "Succeeded", { url }),
    );
    await act(async () => result.file.download("inv-1"));
    await until(() => open.mock.calls.length === 1);
    expect(open).toHaveBeenCalledWith(url);
    expect(result.file.state).toBe("idle");

    await act(async () => result.file.download("inv-1"));
    await until(() => open.mock.calls.length === 2);
  });

  it("FUI[workspace.billing-invoice-document:failed] a document that could not be prepared is said", async () => {
    const { open, result } = setup((id) => answer(id, "Failed"));
    await act(async () => result.file.download("inv-1"));
    await until(() => result.file.state === "failed");
    expect(open).not.toHaveBeenCalled();
  });
});
