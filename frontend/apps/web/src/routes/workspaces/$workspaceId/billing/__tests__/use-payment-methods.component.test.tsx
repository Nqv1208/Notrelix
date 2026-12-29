import { act, type ReactNode } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type {
  BillingPaymentMethodDto,
  BillingPaymentMethodsDto,
} from "@notrelix/features-workspace/web";
import { usePaymentMethods } from "../use-payment-methods";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const visa: BillingPaymentMethodDto = {
  id: "pm-1",
  brand: "visa",
  last4: "4821",
  expiryMonth: 8,
  expiryYear: 2028,
  isDefault: true,
  warning: "None",
  version: 1,
};
const list = (
  ...items: BillingPaymentMethodDto[]
): BillingPaymentMethodsDto => ({ items, canManage: true });

let root: Root | null = null;
let host: HTMLDivElement | null = null;

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

/** Mounts the hook the way the page does, back from the provider when `returned` says so. */
async function setup(
  returned: { outcome?: "success" | "canceled"; setupId?: string } = {},
  confirm: () => Promise<BillingPaymentMethodsDto> = async () => list(visa),
) {
  const api = {
    paymentMethods: vi.fn(async () => list()),
    startPaymentMethodSetup: vi.fn(async () => ({
      url: "https://checkout.stripe.com/c/pay/cs_test_1",
    })),
    confirmPaymentMethodSetup: vi.fn(confirm),
    setDefaultPaymentMethod: vi.fn(async () => undefined),
    removePaymentMethod: vi.fn(async () => undefined),
  };
  const redirect = vi.fn();
  const handled = vi.fn();
  const result: { current: ReturnType<typeof usePaymentMethods> } = {
    current: undefined as never,
  };
  function Probe(): ReactNode {
    result.current = usePaymentMethods(
      api,
      "ws-1",
      { outcome: returned.outcome, setupId: returned.setupId },
      handled,
      redirect,
    );
    return null;
  }
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  await act(async () =>
    root!.render(
      <QueryClientProvider client={new QueryClient()}>
        <Probe />
      </QueryClientProvider>,
    ),
  );
  return { api, redirect, handled, result };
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

describe("usePaymentMethods", () => {
  it("FUI[workspace.billing-payment-methods-flow:add] leaves for the provider's page and stays busy until the browser has gone", async () => {
    const { redirect, result } = await setup();
    await act(async () => result.current.onAdd());
    await until(() => redirect.mock.calls.length === 1);
    expect(redirect).toHaveBeenCalledWith(
      "https://checkout.stripe.com/c/pay/cs_test_1",
    );
    expect(result.current.busy).toEqual({ kind: "adding" });
  });

  it("FUI[workspace.billing-payment-methods-flow:return] confirms the returned setup once, shows the new list and cleans the address", async () => {
    const { api, handled, result } = await setup({
      outcome: "success",
      setupId: "cs_test_1",
    });
    await until(() => result.current.notice === "added");
    expect(api.confirmPaymentMethodSetup).toHaveBeenCalledTimes(1);
    expect(api.confirmPaymentMethodSetup).toHaveBeenCalledWith(
      "ws-1",
      "cs_test_1",
    );
    expect(handled).toHaveBeenCalledTimes(1);
    expect(result.current.state).toEqual({ status: "ready", data: list(visa) });
  });

  it("FUI[workspace.billing-payment-methods-flow:save-again] keeps a card that could not be saved and repeats the same setup", async () => {
    let busy = true;
    const { api, result } = await setup(
      { outcome: "success", setupId: "cs_test_1" },
      async () => {
        if (busy) throw { ruleCode: "billing.payments.unavailable" };
        return list(visa);
      },
    );
    await until(() => result.current.notice === "notSaved");
    busy = false;
    await act(async () => result.current.onRetrySave?.());
    await until(() => result.current.notice === "added");
    expect(
      api.confirmPaymentMethodSetup.mock.calls.map(
        (call: unknown[]) => call[1],
      ),
    ).toEqual(["cs_test_1", "cs_test_1"]);
    expect(result.current.onRetrySave).toBeUndefined();
  });

  it.each([
    [{ ruleCode: "billing.payment-methods.setup-incomplete" }, "incomplete"],
    [{ kind: "not_found" }, "failed"],
    [{ kind: "forbidden" }, "forbidden"],
  ] as const)(
    "FUI[workspace.billing-payment-methods-flow:final] a refused setup is said and not offered again",
    async (failure, notice) => {
      const { result } = await setup(
        { outcome: "success", setupId: "cs_test_1" },
        async () => {
          throw failure;
        },
      );
      await until(() => result.current.notice === notice);
      expect(result.current.onRetrySave).toBeUndefined();
    },
  );

  it("FUI[workspace.billing-payment-methods-flow:canceled] a person who came back without a card confirms nothing", async () => {
    const { api, result } = await setup({ outcome: "canceled" });
    await until(() => result.current.notice === "canceled");
    expect(api.confirmPaymentMethodSetup).not.toHaveBeenCalled();
  });

  it("FUI[workspace.billing-payment-methods-flow:busy-provider] says the provider was busy and reloads what is true", async () => {
    const { api, result } = await setup();
    api.removePaymentMethod.mockRejectedValueOnce({
      ruleCode: "billing.payments.unavailable",
    });
    const reads = api.paymentMethods.mock.calls.length;
    await act(async () => result.current.onRemove(visa));
    await until(
      () => result.current.notice === "unavailable" && !result.current.busy,
    );
    expect(api.paymentMethods.mock.calls.length).toBeGreaterThan(reads);
  });
});
