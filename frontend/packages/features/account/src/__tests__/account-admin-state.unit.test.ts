import { describe, expect, it } from "vitest";

import type { AccountAdminOverview } from "../core/types/account";
import { accountAdminStateOf } from "../web/admin/account-admin-surface";

const overviewOf = (
  myRole: AccountAdminOverview["account"]["myRole"],
): AccountAdminOverview => ({
  account: { id: "acc-1", name: "Minh An", myRole, people: 3 },
  workspaces: [],
  roles: { builtIn: 4, customActive: 0, archived: 0 },
  plan: { name: "Business", customRoles: true },
  activity: [],
});

describe("accountAdminStateOf (UC-ACC-H01)", () => {
  it.each(["Owner", "Admin"] as const)("opens the area for %s", (role) => {
    const overview = overviewOf(role);
    expect(accountAdminStateOf(overview, false)).toEqual({
      status: "ready",
      overview,
    });
  });

  it.each(["Member", "BillingAdmin", "SecurityAdmin", null] as const)(
    "turns %s away before any control is drawn",
    (role) => {
      expect(accountAdminStateOf(overviewOf(role), false)).toEqual({
        status: "forbidden",
      });
    },
  );

  it("is loading without an answer and an error when the read failed, even over an old answer", () => {
    expect(accountAdminStateOf(undefined, false)).toEqual({
      status: "loading",
    });
    expect(accountAdminStateOf(null, false)).toEqual({ status: "loading" });
    expect(accountAdminStateOf(overviewOf("Owner"), true)).toEqual({
      status: "error",
    });
  });
});
