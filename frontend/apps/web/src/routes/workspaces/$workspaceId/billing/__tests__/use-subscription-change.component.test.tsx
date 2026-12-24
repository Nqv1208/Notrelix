import { act, type ReactNode } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { BillingOperationResult } from "../billing-api";
import { useSubscriptionChange } from "../use-subscription-change";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const answer = (
  id: string,
  status: BillingOperationResult["status"],
): BillingOperationResult => ({ id, status, url: null, errorCode: null });

let root: Root | null = null;
let host: HTMLDivElement | null = null;
afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = null;
  host = null;
});

type Send = (id: string) => Promise<BillingOperationResult | null>;

function setup(
  send: Send,
  end: BillingOperationResult["status"] = "Succeeded",
  refresh: () => Promise<unknown> = async () => undefined,
) {
  let reads = 0;
  const api = {
    changeSubscription: vi.fn((_ws: string, id: string) => send(id)),
    operation: vi.fn(async (_ws: string, id: string) =>
      answer(id, reads++ === 0 ? "Pending" : end),
    ),
  };
  const read = vi.fn(refresh);
  const result = {
    current: undefined as never as ReturnType<typeof useSubscriptionChange>,
  };
  function Probe(): ReactNode {
    result.current = useSubscriptionChange(api, "ws-1", read, 20);
    return null;
  }
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
  act(() =>
    root!.render(
      <QueryClientProvider client={new QueryClient()}>
        <Probe />
      </QueryClientProvider>,
    ),
  );
  return { api, read, result };
}

async function until(check: () => boolean) {
  for (let i = 0; i < 100 && !check(); i++) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 10));
    });
  }
  expect(check()).toBe(true);
}

const refused = (ruleCode: string) => () =>
  Promise.reject(Object.assign(new Error("refused"), { ruleCode }));

describe("useSubscriptionChange", () => {
  it("asks against the version the person saw, follows the operation, and stays busy until the subscription was read again", async () => {
    let release: (() => void) | undefined;
    const { api, read, result } = setup(
      async (id) => answer(id, "Pending"),
      "Succeeded",
      () => new Promise<void>((resolve) => (release = resolve)),
    );
    act(() => result.current.ask("cancel", 7));
    await until(() => read.mock.calls.length === 1);
    expect(api.changeSubscription).toHaveBeenCalledTimes(1);
    expect(api.changeSubscription.mock.calls[0]).toEqual([
      "ws-1",
      expect.any(String),
      "cancel",
      7,
    ]);
    expect(result.current.state).toBe("sending");
    act(() => result.current.ask("cancel", 7));
    release?.();
    await until(() => result.current.state === "idle");
  });

  it("ends at once when the subscription is already as asked, and polls nothing", async () => {
    const { api, read, result } = setup(async () => null);
    act(() => result.current.ask("resume", 7));
    await until(() => read.mock.calls.length === 1);
    await until(() => result.current.state === "idle");
    expect(api.operation).not.toHaveBeenCalled();
  });

  it.each([
    ["billing.subscription.stale", "stale"],
    ["billing.subscription.change-pending", "busy"],
    ["billing.subscription.not-managed", "notManaged"],
    ["anything.else", "failed"],
  ] as const)("names the refusal %s", async (rule, state) => {
    const { read, result } = setup(refused(rule));
    act(() => result.current.ask("cancel", 7));
    await until(() => result.current.state === state);
    expect(read).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["Failed", "failed"],
    ["Unknown", "unknown"],
  ] as const)(
    "says that a request the provider answered with %s did not go through as known",
    async (end, state) => {
      const { result } = setup(async (id) => answer(id, "Pending"), end);
      act(() => result.current.ask("cancel", 7));
      await until(() => result.current.state === state);
    },
  );

  it("sends a new request after one that failed", async () => {
    const { api, result } = setup(refused("anything.else"));
    act(() => result.current.ask("cancel", 7));
    await until(() => result.current.state === "failed");
    act(() => result.current.ask("cancel", 8));
    await until(() => api.changeSubscription.mock.calls.length === 2);
    const [first, second] = api.changeSubscription.mock.calls;
    expect(first![1]).not.toBe(second![1]);
    await until(() => result.current.state === "failed");
  });
});
