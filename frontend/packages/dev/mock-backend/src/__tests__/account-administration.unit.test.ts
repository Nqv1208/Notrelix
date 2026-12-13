import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { createMockFetch } from "../transport/create-mock-fetch";
import { MockStore } from "../state/mock-store";
import { MOCK_AUTH } from "../state/mock-auth-directory";

/** Account administration in the mock world: versions, roles, last Owner, token flow, close and reopen. */
function world(options: { owner?: boolean } = {}) {
  const store = new MockStore();
  if (options.owner === false) store.auth.accountOwner = false;
  const { api } = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return { store, api };
}
type Api = ReturnType<typeof world>["api"];

async function proof(api: Api): Promise<string> {
  const purpose = "ManageAccountLifecycle";
  const requirement = (await api.post("/auth/security/step-up/requirement", {
    purpose,
  })) as { requiredFactor: string; challengeToken: string | null };
  const answer = (await (requirement.requiredFactor === "MfaChallenge"
    ? api.post("/auth/security/step-up/complete-mfa", {
        purpose,
        challengeToken: requirement.challengeToken,
        code: MOCK_AUTH.otpCode,
      })
    : api.post("/auth/security/step-up/complete-password", {
        purpose,
        password: MOCK_AUTH.personalPassword,
      }))) as { proofToken: string };
  return answer.proofToken;
}

const current = (api: Api) =>
  api.get("/accounts/current") as Promise<{
    name: string;
    status: string;
    version: number;
  }>;

describe("rename", () => {
  it("saves with the version, bumps it, and refuses a stale version, a bad name and a Member", async () => {
    const { api } = world();
    const before = await current(api);
    await api.put("/accounts/rename", {
      name: "Acme",
      expectedVersion: before.version,
    });
    expect(await current(api)).toMatchObject({
      name: "Acme",
      version: before.version + 1,
    });
    await expect(
      api.put("/accounts/rename", {
        name: "Late",
        expectedVersion: before.version,
      }),
    ).rejects.toMatchObject({ status: 412 });
    await expect(
      api.put("/accounts/rename", {
        name: "  ",
        expectedVersion: before.version + 1,
      }),
    ).rejects.toMatchObject({ status: 400 });
    const member = world({ owner: false });
    await expect(
      member.api.put("/accounts/rename", { name: "X", expectedVersion: 1 }),
    ).rejects.toMatchObject({ status: 403 });
  });
});

describe("create an account", () => {
  const post = (api: Api, body: unknown, key = "key-0001-abcd") =>
    api.post("/accounts", body, { idempotencyKey: key });
  const list = async (api: Api) =>
    ((await api.get("/accounts")) as { items: { id: string; slug: string }[] })
      .items;

  it("creates a Team Account the person owns, listed with the others", async () => {
    const { api } = world();
    const created = (await post(api, { name: "Acme Co", slug: "acme-co" })) as {
      slug: string;
      type: string;
      myRole: string;
    };
    expect(created).toMatchObject({
      slug: "acme-co",
      type: "Team",
      myRole: "Owner",
    });
    expect((await list(api)).map((a) => a.slug)).toContain("acme-co");
  });

  it("replays the first Account for the same key and refuses another body under it", async () => {
    const { api } = world();
    const first = (await post(api, { name: "Retry Co", slug: "retry-co" })) as {
      id: string;
    };
    const again = (await post(api, { name: "Retry Co", slug: "retry-co" })) as {
      id: string;
    };
    expect(again.id).toBe(first.id);
    expect((await list(api)).filter((a) => a.slug === "retry-co")).toHaveLength(
      1,
    );
    await expect(
      post(api, { name: "Other", slug: "other-co" }),
    ).rejects.toMatchObject({ status: 409 });
  });

  it("refuses a taken address on the address, a bad body, no key and the 11th owned Account", async () => {
    const { api } = world();
    await expect(
      post(api, { name: "X", slug: "acme" }, "key-taken-001"),
    ).rejects.toMatchObject({ status: 409 });
    await expect(
      post(api, { name: "", slug: "ok-slug" }, "key-name-001"),
    ).rejects.toMatchObject({ status: 400 });
    await expect(
      post(api, { name: "X", slug: "Bad Slug" }, "key-slug-001"),
    ).rejects.toMatchObject({ status: 400 });
    await expect(
      api.post(
        "/accounts",
        { name: "X" },
        { headers: { "Idempotency-Key": "" } },
      ),
    ).rejects.toMatchObject({ status: 400 });
    for (let n = 0; n < 9; n += 1)
      await post(
        api,
        { name: `Own ${n}`, slug: `own-co-${n}` },
        `key-own-000${n}`,
      );
    await expect(
      post(api, { name: "Own 9", slug: "own-co-9" }, "key-own-0009"),
    ).rejects.toMatchObject({ status: 409 });
    expect(await list(api)).toHaveLength(10);
  });

  it("makes an address from the name when none is asked for", async () => {
    const { api } = world();
    const created = (await post(api, { name: "Công ty An Phát" })) as {
      slug: string;
    };
    expect(created.slug).toBe("cong-ty-an-phat");
  });
});

describe("my accounts", () => {
  it("lists the person's own Account with their role, bounded, and refuses a bad limit or cursor", async () => {
    const { api } = world();
    const page = (await api.get("/accounts")) as {
      items: { id: string; myRole: string; status: string; slug: string }[];
      nextCursor: string | null;
    };
    expect(page.items).toHaveLength(1);
    expect(page.items[0]?.myRole).toBe("Owner");
    expect(page.items[0]?.status).toBe("Active");
    expect(page.nextCursor).toBeNull();
    await expect(api.get("/accounts?limit=101")).rejects.toMatchObject({
      status: 400,
    });
    await expect(api.get("/accounts?cursor=-1")).rejects.toMatchObject({
      status: 400,
    });
    const past = (await api.get("/accounts?cursor=5")) as { items: unknown[] };
    expect(past.items).toEqual([]);
  });

  it("lists nothing for a person who reaches the Account through a workspace alone", async () => {
    const { api } = world({ owner: false });
    const page = (await api.get("/accounts")) as { items: unknown[] };
    expect(page.items).toEqual([]);
  });
});

describe("the Account a request names", () => {
  it("answers the Account read for the person's own Account and refuses any other id alike", async () => {
    const { api } = world();
    const own = await current(api);
    const named = (id: string) =>
      api.get("/accounts/current", { headers: { "X-Account-Id": id } });
    expect(await named((own as { id?: string }).id ?? "")).toMatchObject({
      name: own.name,
    });
    await expect(
      named("00000000-0000-0000-0000-000000000099"),
    ).rejects.toMatchObject({
      status: 403,
    });
  });
});

describe("the plan label of an Account", () => {
  it("is read by the Owner of the person's own Account and refused to a Member and for any other Account", async () => {
    const { api } = world();
    const own = (await current(api)) as { id?: string };
    expect(
      await api.get(`/accounts/${own.id}/billing/plan-label`),
    ).toMatchObject({ code: "pro", name: "Pro", tier: "Pro" });
    await expect(
      api.get(
        "/accounts/00000000-0000-0000-0000-000000000099/billing/plan-label",
      ),
    ).rejects.toMatchObject({ status: 403 });
    const member = world({ owner: false });
    await expect(
      member.api.get(`/accounts/${own.id}/billing/plan-label`),
    ).rejects.toMatchObject({ status: 403 });
  });
});

describe("members", () => {
  it("lists people with me marked, refuses the last Owner and applies a role with its version", async () => {
    const { api } = world();
    const members = (
      (await api.get("/accounts/members")) as {
        items: { id: string; role: string; isMe: boolean; version: number }[];
      }
    ).items;
    const me = members.find((m) => m.isMe)!;
    expect(me.role).toBe("Owner");
    await expect(
      api.put(`/accounts/members/${me.id}/role`, {
        role: "Member",
        expectedVersion: me.version,
      }),
    ).rejects.toMatchObject({
      status: 422,
      details: { ruleCode: "Accounts_Owner_CannotDowngradeLastOwner" },
    });
    await expect(
      api.put(`/accounts/members/${me.id}/status`, {
        action: "Remove",
        expectedVersion: me.version,
      }),
    ).rejects.toMatchObject({ status: 422 });
    const other = members.find((m) => !m.isMe)!;
    await api.put(`/accounts/members/${other.id}/role`, {
      role: "BillingAdmin",
      expectedVersion: other.version,
    });
    await expect(
      api.put(`/accounts/members/${other.id}/role`, {
        role: "Member",
        expectedVersion: other.version,
      }),
    ).rejects.toMatchObject({ status: 412 });
    await api.put(`/accounts/members/${other.id}/status`, {
      action: "Remove",
      expectedVersion: other.version + 1,
    });
    expect(
      ((await api.get("/accounts/members")) as { items: unknown[] }).items
        .length,
    ).toBe(members.length - 1);
    const owners = (await api.get("/accounts/members?role=Owner")) as {
      items: { role: string }[];
      total: number;
    };
    expect(owners.items.every((m) => m.role === "Owner")).toBe(true);
    expect(owners.total).toBe(owners.items.length);
    expect(
      (await api.get("/accounts/members?search=no-one-has-this-name")) as {
        items: unknown[];
      },
    ).toMatchObject({ items: [], nextCursor: null, total: 0 });
  });
});

describe("invitations", () => {
  it("returns the token once, answers a repeat as existing, refuses a member, accepts once and revokes", async () => {
    const { api } = world();
    const first = (await api.post("/accounts/invitations", {
      email: "New@Example.com",
      role: "Member",
      expiryDays: 7,
    })) as {
      token: string | null;
      existing: boolean;
      invitation: { id: string; version: number; email: string };
    };
    expect(first.token).toMatch(/^mock-invite-token-/);
    expect(first.invitation.email).toBe("new@example.com");
    const again = (await api.post("/accounts/invitations", {
      email: "new@example.com",
      role: "Member",
    })) as { token: string | null; existing: boolean };
    expect(again).toMatchObject({ token: null, existing: true });
    const me = (
      (await api.get("/accounts/members")) as {
        items: { email: string; isMe: boolean }[];
      }
    ).items.find((m) => m.isMe)!;
    await expect(
      api.post("/accounts/invitations", { email: me.email, role: "Member" }),
    ).rejects.toMatchObject({
      status: 409,
      code: "accounts.invitation.already-member",
    });
    await expect(
      api.post("/accounts/invitations", {
        email: "x@example.com",
        role: "Member",
        expiryDays: 31,
      }),
    ).rejects.toMatchObject({ status: 400 });
    expect(
      JSON.stringify(await api.get("/accounts/invitations")),
    ).not.toContain(first.token);
    const accepted = (await api.post("/accounts/invitations/accept", {
      token: first.token,
    })) as { alreadyMember: boolean };
    expect(accepted.alreadyMember).toBe(true);
    await expect(
      api.post("/accounts/invitations/accept", { token: first.token }),
    ).rejects.toMatchObject({
      status: 404,
      code: "accounts.invitation.invalid",
    });
    const second = (await api.post("/accounts/invitations", {
      email: "second@example.com",
      role: "Admin",
    })) as { token: string; invitation: { id: string; version: number } };
    await api.post(`/accounts/invitations/${second.invitation.id}/revoke`, {
      expectedVersion: second.invitation.version,
    });
    await expect(
      api.post("/accounts/invitations/accept", { token: second.token }),
    ).rejects.toMatchObject({
      status: 404,
      code: "accounts.invitation.invalid",
    });
  });
});

describe("close and reopen", () => {
  it("needs the name and a step-up proof, makes the Account read-only, then reopens inside the window", async () => {
    const { api } = world();
    const lifecycle = (await api.get("/accounts/lifecycle")) as {
      name: string;
      version: number;
      reopenWindowDays: number;
      status: string;
    };
    expect(lifecycle.status).toBe("Active");
    await expect(
      api.post("/accounts/lifecycle/close", {
        confirmName: "nope",
        expectedVersion: lifecycle.version,
        stepUpToken: await proof(api),
      }),
    ).rejects.toMatchObject({
      status: 400,
      code: "accounts.close.name-mismatch",
    });
    await expect(
      api.post("/accounts/lifecycle/close", {
        confirmName: lifecycle.name,
        expectedVersion: lifecycle.version,
      }),
    ).rejects.toMatchObject({
      status: 412,
      code: "identity.security.step-up-required",
    });
    await expect(
      api.post("/accounts/lifecycle/close", {
        confirmName: lifecycle.name,
        expectedVersion: lifecycle.version + 5,
        stepUpToken: await proof(api),
      }),
    ).rejects.toMatchObject({ status: 412 });
    await api.post("/accounts/lifecycle/close", {
      confirmName: lifecycle.name,
      expectedVersion: lifecycle.version,
      stepUpToken: await proof(api),
    });
    const closed = (await api.get("/accounts/lifecycle")) as {
      status: string;
      closedAt: string;
      version: number;
    };
    expect(closed.status).toBe("Closed");
    await expect(
      api.put("/accounts/region", { regionCode: "SG", expectedVersion: 1 }),
    ).rejects.toMatchObject({ status: 403, code: "account.suspended" });
    await api.post("/accounts/lifecycle/reopen", {
      expectedVersion: closed.version,
      stepUpToken: await proof(api),
      reason: "oops",
    });
    expect(
      ((await api.get("/accounts/lifecycle")) as { status: string }).status,
    ).toBe("Active");
    const member = world({ owner: false });
    await expect(member.api.get("/accounts/lifecycle")).rejects.toMatchObject({
      status: 403,
    });
  });
});

describe("region and routes", () => {
  it("sets a supported region only, and keeps one default route with unique addresses", async () => {
    const { api } = world();
    const region = (await api.get("/accounts/region")) as {
      version: number;
      defaultRegionCode: string;
    };
    await expect(
      api.put("/accounts/region", {
        regionCode: "XX",
        expectedVersion: region.version,
      }),
    ).rejects.toMatchObject({
      status: 400,
      code: "accounts.region.unsupported",
    });
    await api.put("/accounts/region", {
      regionCode: "SG",
      expectedVersion: region.version,
    });
    expect(
      ((await api.get("/accounts/region")) as { defaultRegionCode: string })
        .defaultRegionCode,
    ).toBe("SG");
    const before = (await api.get("/accounts/routes")) as {
      routes: {
        id: string;
        slug: string;
        version: number;
        isDefault: boolean;
      }[];
      workspaces: { id: string }[];
    };
    await expect(
      api.post("/accounts/routes", {
        slug: before.routes[0]!.slug,
        isDefault: false,
      }),
    ).rejects.toMatchObject({ status: 409, code: "accounts.route.slug-taken" });
    await expect(
      api.post("/accounts/routes", {
        slug: "other",
        workspaceId: "foreign",
        isDefault: false,
      }),
    ).rejects.toMatchObject({
      status: 409,
      code: "accounts.route.workspace-foreign",
    });
    const route = (await api.post("/accounts/routes", {
      slug: "new-route",
      workspaceId: before.workspaces[0]!.id,
      isDefault: true,
    })) as { id: string; version: number };
    const after = (await api.get("/accounts/routes")) as {
      routes: { id: string; isDefault: boolean }[];
    };
    expect(after.routes.filter((r) => r.isDefault).map((r) => r.id)).toEqual([
      route.id,
    ]);
    await api.post(`/accounts/routes/${route.id}/change`, {
      change: "Delete",
      expectedVersion: route.version,
    });
    expect(
      ((await api.get("/accounts/routes")) as { routes: unknown[] }).routes
        .length,
    ).toBe(before.routes.length);
  });
});

describe("domain auto-join", () => {
  it("switches on a Verified domain with its version, refuses a stale or Pending one and a Member", async () => {
    const { api } = world();
    const sso = (await api.get("/accounts/security-policy/sso")) as {
      domains: { id: string; autoJoin: boolean; version: number }[];
    };
    const seeded = sso.domains[0]!;
    expect(seeded.autoJoin).toBe(false);
    await api.put(
      `/accounts/security-policy/sso/domains/${seeded.id}/auto-join`,
      { enabled: true, expectedVersion: seeded.version },
    );
    await expect(
      api.put(`/accounts/security-policy/sso/domains/${seeded.id}/auto-join`, {
        enabled: false,
        expectedVersion: seeded.version,
      }),
    ).rejects.toMatchObject({ status: 412 });
    const pending = (await api.post("/accounts/security-policy/sso/domains", {
      domain: "pending.example.org",
    })) as { id: string; version: number };
    await expect(
      api.put(`/accounts/security-policy/sso/domains/${pending.id}/auto-join`, {
        enabled: true,
        expectedVersion: pending.version,
      }),
    ).rejects.toMatchObject({ status: 422 });
    const member = world({ owner: false });
    await expect(
      member.api.put(
        `/accounts/security-policy/sso/domains/${seeded.id}/auto-join`,
        { enabled: true, expectedVersion: 1 },
      ),
    ).rejects.toMatchObject({ status: 403 });
  });
});
