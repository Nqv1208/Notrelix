import { describe, expect, it, vi } from "vitest";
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
