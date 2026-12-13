import { describe, expect, it, vi } from "vitest";
import { renderPureUi } from "@notrelix/testing";
import { AccountScopeProvider } from "@notrelix/query";
import { createAccountService } from "../api/account.service";

const endpoints = {
  auth: { bootstrap: "/auth/bootstrap" },
  accounts: { current: "/accounts/current" },
} as never;

const account = {
  id: "acc-b",
  name: "B",
  myRole: "Owner",
  people: 2,
};

/** The host makes an Account active while it renders; this renders it once, like the app does. */
function activate(accountId: string | null) {
  renderPureUi(<AccountScopeProvider accountId={accountId} />).unmount();
}

describe("the Account a request acts in", () => {
  it("names the Account the host made active, without reading the bootstrap", async () => {
    activate("acc-b");
    const get = vi.fn(() => Promise.resolve(account));
    const service = createAccountService({ get } as never, endpoints);

    await service.getCurrentAccount();

    expect(get).toHaveBeenCalledTimes(1);
    expect(get).toHaveBeenCalledWith(
      "/accounts/current",
      expect.objectContaining({ headers: { "X-Account-Id": "acc-b" } }),
    );
  });

  it("names the Account of the bootstrap while none is active", async () => {
    activate(null);
    const get = vi.fn((url: string) =>
      Promise.resolve(
        url === "/auth/bootstrap" ? { accountId: "acc-default" } : account,
      ),
    );
    const service = createAccountService({ get } as never, endpoints);

    await service.getCurrentAccount();

    expect(get).toHaveBeenLastCalledWith(
      "/accounts/current",
      expect.objectContaining({ headers: { "X-Account-Id": "acc-default" } }),
    );
  });
});
