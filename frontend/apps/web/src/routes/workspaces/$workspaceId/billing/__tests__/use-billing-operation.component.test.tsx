import { act, type ReactNode } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { BillingOperationResult } from "../billing-api";
import { useBillingOperation } from "../use-billing-operation";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const pending = (id: string): BillingOperationResult => ({
  id,
  status: "Pending",
  url: null,
  errorCode: null,
});
const succeeded = (id: string): BillingOperationResult => ({
  id,
  status: "Succeeded",
  url: "https://checkout.stripe.com/c/pay/cs_test_1",
  errorCode: null,
});

let root: Root | null = null;
let host: HTMLDivElement | null = null;

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

/** Mounts the hook with a fake api; the answers of `operation` are chosen by the read count. */
function setup(reads: (id: string, n: number) => BillingOperationResult) {
  let read = 0;
  const api = {
    startCheckout: vi.fn(async (_ws: string, id: string) => pending(id)),
    openPortal: vi.fn(async (_ws: string, id: string) => pending(id)),
    operation: vi.fn(async (_ws: string, id: string) => reads(id, read++)),
  };
  const redirect = vi.fn();
  const client = new QueryClient();
  const result: { current: ReturnType<typeof useBillingOperation> } = {
    current: undefined as never,
  };
  function Probe(): ReactNode {
    result.current = useBillingOperation(api, "ws-1", "checkout", redirect, 20);
    return null;
  }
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
  return { api, redirect, result };
}

/** Lets the pending work run until the check holds. */
async function until(check: () => boolean) {
  for (let i = 0; i < 100 && !check(); i++) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 10));
    });
  }
  expect(check()).toBe(true);
}

describe("useBillingOperation", () => {
  it("FUI[workspace.billing-operation:checkout] shows pending, never success, until the operation settles, then redirects once", async () => {
    const { api, redirect, result } = setup((id, n) =>
      n < 2 ? pending(id) : succeeded(id),
    );
    expect(result.current.state).toBe("idle");

    await act(async () => result.current.start("pro"));
    await until(() => api.operation.mock.calls.length >= 1);
    expect(redirect).not.toHaveBeenCalled();
    expect(result.current.state).toBe("pending");

    await until(() => redirect.mock.calls.length === 1);
    expect(redirect).toHaveBeenCalledWith(
      "https://checkout.stripe.com/c/pay/cs_test_1",
    );
    expect(result.current.state).toBe("redirecting");
    expect(api.startCheckout).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.billing-operation:repeat] a second click while the operation runs starts nothing new", async () => {
    const { api, result } = setup((id) => pending(id));

    await act(async () => result.current.start("pro"));
    await until(() => result.current.state === "pending");
    await act(async () => result.current.start("pro"));

    expect(api.startCheckout).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.billing-operation:failed] a refusal is said, and the next click is a new operation with a new id", async () => {
    const { api, result } = setup((id) => ({
      id,
      status: "Failed",
      url: null,
      errorCode: "billing.provider.rejected",
    }));

    await act(async () => result.current.start("pro"));
    await until(() => result.current.state === "failed");
    await act(async () => result.current.start("pro"));
    await until(() => api.startCheckout.mock.calls.length === 2);

    const [first, second] = api.startCheckout.mock.calls.map((call) => call[1]);
    expect(first).not.toBe(second);
  });

  it("FUI[workspace.billing-operation:unknown] an unknown outcome is shown as unknown, not as success", async () => {
    const { redirect, result } = setup((id) => ({
      id,
      status: "Unknown",
      url: null,
      errorCode: "billing.provider.unavailable",
    }));

    await act(async () => result.current.start("pro"));
    await until(() => result.current.state === "unknown");
    expect(redirect).not.toHaveBeenCalled();
  });

  it("FUI[workspace.billing-operation:refused] a subscribed account or a missing customer is told apart from a failure", async () => {
    const { api, result } = setup((id) => pending(id));
    api.startCheckout.mockRejectedValueOnce({
      ruleCode: "billing.operation.already-subscribed",
    });
    await act(async () => result.current.start("pro"));
    await until(() => result.current.state === "alreadySubscribed");

    api.startCheckout.mockRejectedValueOnce({
      ruleCode: "billing.operation.no-customer",
    });
    await act(async () => result.current.start("pro"));
    await until(() => result.current.state === "noCustomer");

    api.startCheckout.mockRejectedValueOnce(new Error("boom"));
    await act(async () => result.current.start("pro"));
    await until(() => result.current.state === "failed");
  });
});
