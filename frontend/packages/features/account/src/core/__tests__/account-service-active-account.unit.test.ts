import { describe, expect, it, vi } from "vitest";
import { createAccountService } from "../api/account.service";

const endpoints = {
  auth: { bootstrap: "/auth/bootstrap" },
  accounts: {
    current: "/accounts/current",
    planLabel: (id: string) => `/accounts/${id}/billing/plan-label`,
  },
} as never;

const account = {
  id: "acc-b",
  name: "B",
  myRole: "Owner",
  people: 2,
};

describe("isMemberOf", () => {
  const service = (get: () => Promise<unknown>) =>
    createAccountService({ get } as never, endpoints);

  it("is true when the server answers the Account read for that Account", async () => {
    const get = vi.fn(() => Promise.resolve(account));
    expect(await service(get).isMemberOf("acc-b")).toBe(true);
    expect(get).toHaveBeenCalledWith(
      "/accounts/current",
      expect.objectContaining({ headers: { "X-Account-Id": "acc-b" } }),
    );
  });

  it.each([403, 404])(
    "is false when the server refuses with %i",
    async (status) => {
      const get = () => Promise.reject({ status });
      expect(await service(get).isMemberOf("acc-x")).toBe(false);
    },
  );

  it.each([500, 401, undefined])(
    "does not guess when the answer is %s: the failure is thrown",
    async (status) => {
      const get = () => Promise.reject({ status });
      await expect(service(get).isMemberOf("acc-x")).rejects.toEqual({
        status,
      });
    },
  );
});

describe("getPlanLabel", () => {
  const service = (get: () => Promise<unknown>) =>
    createAccountService({ get } as never, endpoints);

  it("reads the plan name and tier of the Account asked for", async () => {
    const get = vi.fn(() =>
      Promise.resolve({ code: "pro", name: "Pro", tier: "Pro" }),
    );
    expect(await service(get).getPlanLabel("acc-b")).toEqual({
      name: "Pro",
      tier: "Pro",
    });
    expect(get).toHaveBeenCalledWith(
      "/accounts/acc-b/billing/plan-label",
      expect.objectContaining({ skipGlobalErrorToast: true }),
    );
  });

  it.each([403, 404, 500, undefined])(
    "is nothing, never an error, when the answer is %s",
    async (status) => {
      const get = () => Promise.reject({ status });
      expect(await service(get).getPlanLabel("acc-b")).toBeNull();
    },
  );

  it("is nothing for a body without a name", async () => {
    expect(
      await service(() => Promise.resolve({})).getPlanLabel("a"),
    ).toBeNull();
  });
});
