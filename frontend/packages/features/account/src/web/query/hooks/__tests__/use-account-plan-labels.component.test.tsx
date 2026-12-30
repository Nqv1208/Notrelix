import type { ReactNode } from "react";
import { describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import { renderHook, waitFor } from "@notrelix/testing";

import type {
  AccountApiClient,
  AccountEndpoints,
} from "../../../../core/api/account.service";
import type { MyAccount } from "../../../../core/my-accounts";
import { createUseAccountPlanLabels } from "../use-account-plan-labels";

const endpoints = {
  accounts: { planLabel: (id: string) => `/accounts/${id}/billing/plan-label` },
} as unknown as AccountEndpoints;

const account = (id: string, myRole: MyAccount["myRole"]): MyAccount => ({
  id,
  name: id,
  slug: id,
  type: "Team",
  status: "Active",
  myRole,
});

function mount(read: (url: string) => unknown, accounts: MyAccount[]) {
  const get = vi.fn(async (url: string) => read(url));
  const api = { get } as unknown as AccountApiClient;
  const useAccountPlanLabels = createUseAccountPlanLabels({ api, endpoints });
  const queryClient = new QueryClient();
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>
      <AccountScopeProvider accountId="acc-1">{children}</AccountScopeProvider>
    </QueryClientProvider>
  );
  return {
    get,
    ...renderHook(() => useAccountPlanLabels(accounts), { wrapper }),
  };
}

describe("createUseAccountPlanLabels", () => {
  it("asks Billing only for the Accounts the person owns or administers", async () => {
    const { result, get } = mount(
      (url) => ({
        name: url.includes("owned") ? "Enterprise" : "Business",
        tier: "Pro",
      }),
      [
        account("owned", "Owner"),
        account("admin", "Admin"),
        account("member", "Member"),
        account("billing", "BillingAdmin"),
        account("security", "SecurityAdmin"),
      ],
    );
    await waitFor(() => expect(Object.keys(result.current)).toHaveLength(2));
    expect(result.current).toEqual({
      owned: { name: "Enterprise", tier: "Pro" },
      admin: { name: "Business", tier: "Pro" },
    });
    expect(get.mock.calls.map(([url]) => url).sort()).toEqual([
      "/accounts/admin/billing/plan-label",
      "/accounts/owned/billing/plan-label",
    ]);
  });

  it("leaves an Account out when Billing refuses or fails, and still shows the others", async () => {
    const { result } = mount(
      (url) => {
        if (url.includes("refused"))
          throw Object.assign(new Error("no"), { status: 403 });
        return { name: "Business", tier: "Pro" };
      },
      [account("refused", "Admin"), account("fine", "Owner")],
    );
    await waitFor(() => expect(result.current.fine).toBeDefined());
    expect(result.current.refused).toBeUndefined();
  });

  it("asks nothing for a person who is a Member everywhere", async () => {
    const { result, get } = mount(
      () => ({ name: "x", tier: "x" }),
      [account("a", "Member")],
    );
    expect(result.current).toEqual({});
    expect(get).not.toHaveBeenCalled();
  });
});
