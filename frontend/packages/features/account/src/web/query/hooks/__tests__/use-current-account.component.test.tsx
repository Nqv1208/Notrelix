import type { ReactNode } from "react";
import { describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import { renderHook, waitFor } from "@notrelix/testing";

import type {
  AccountApiClient,
  AccountEndpoints,
} from "../../../../core/api/account.service";
import { createUseCurrentAccount } from "../use-current-account";

const endpoints = {
  auth: { bootstrap: "/auth/bootstrap" },
  accounts: { current: "/accounts/current" },
} as unknown as AccountEndpoints;

function mount(current: () => unknown) {
  const get = vi.fn(async (url: string, _options?: unknown) =>
    url === "/auth/bootstrap" ? { accountId: "acc-1" } : current(),
  );
  const api = { get } as unknown as AccountApiClient;
  const useCurrentAccount = createUseCurrentAccount({ api, endpoints });
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>
      <AccountScopeProvider accountId="acc-1">{children}</AccountScopeProvider>
    </QueryClientProvider>
  );
  return { get, ...renderHook(() => useCurrentAccount(), { wrapper }) };
}

describe("createUseCurrentAccount (UC-ACC-B01)", () => {
  it("is null until the server answers, then the Account, role and head count it sent", async () => {
    const { result, get } = mount(() => ({
      id: "acc-1",
      name: "Minh An",
      myRole: "Admin",
      people: 142,
    }));
    // Never a name made up from the person's own name while the answer is on its way.
    expect(result.current).toBeNull();
    await waitFor(() => expect(result.current).not.toBeNull());
    expect(result.current).toEqual({
      id: "acc-1",
      name: "Minh An",
      myRole: "Admin",
      people: 142,
    });
    const read = get.mock.calls.find(([url]) => url === "/accounts/current");
    expect(read?.[1]).toMatchObject({ headers: { "X-Account-Id": "acc-1" } });
  });

  it("reads a role it does not know as none, so no screen opens on a guess", async () => {
    const { result } = mount(() => ({
      id: "acc-1",
      name: "Minh An",
      myRole: "Superuser",
      people: 1,
    }));
    await waitFor(() => expect(result.current).not.toBeNull());
    expect(result.current?.myRole).toBeNull();
  });

  it("stays null when the read is refused (a non-member and an unknown Account look the same)", async () => {
    const refused = vi.fn(() => {
      throw Object.assign(new Error("not found"), { status: 404 });
    });
    const { result } = mount(refused);
    await waitFor(() => expect(refused).toHaveBeenCalled());
    expect(result.current).toBeNull();
  });
});
