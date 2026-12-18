import { describe, expect, it, vi } from "vitest";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
} from "../core/api/account.service";
import { adminFailureOf, invitationLink } from "../core/administration";
import { parseSsoDomain } from "../core/sso";

function harness(answers: Record<string, unknown> = {}) {
  const calls: {
    method: string;
    url: string;
    body?: unknown;
    headers?: unknown;
  }[] = [];
  const reply = (
    method: string,
    url: string,
    body?: unknown,
    options?: unknown,
  ) => {
    calls.push({
      method,
      url,
      body,
      headers: (options as { headers?: unknown } | undefined)?.headers,
    });
    if (url === "/auth/bootstrap")
      return Promise.resolve({ accountId: "acc-1" });
    return Promise.resolve(answers[`${method} ${url}`]);
  };
  const api = {
    get: vi.fn((url: string, options?: unknown) =>
      reply("GET", url, undefined, options),
    ),
    post: vi.fn((url: string, body?: unknown, options?: unknown) =>
      reply("POST", url, body, options),
    ),
    put: vi.fn((url: string, body?: unknown, options?: unknown) =>
      reply("PUT", url, body, options),
    ),
    delete: vi.fn(),
    patch: vi.fn(),
    upload: vi.fn(),
  } as unknown as AccountApiClient;
  const endpoints = {
    auth: { bootstrap: "/auth/bootstrap" },
    accounts: {
      current: "/current",
      rename: "/rename",
      legalName: "/legal-name",
      members: "/members",
      memberRole: (id: string) => `/members/${id}/role`,
      memberStatus: (id: string) => `/members/${id}/status`,
      memberTransfer: (id: string) => `/members/${id}/transfer-ownership`,
      invitations: "/invitations",
      invitationRevoke: (id: string) => `/invitations/${id}/revoke`,
      invitationAccept: "/invitations/accept",
      lifecycle: "/lifecycle",
      lifecycleClose: "/lifecycle/close",
      lifecycleReopen: "/lifecycle/reopen",
      region: "/region",
      routes: "/routes",
      routeChange: (id: string) => `/routes/${id}/change`,
      ssoDomainAutoJoin: (id: string) => `/sso/domains/${id}/auto-join`,
    },
  } as unknown as AccountEndpoints;
  return { service: createAccountService(api, endpoints), calls };
}

describe("account service: administration", () => {
  it("reads the account with its status and version and renames with the version", async () => {
    const { service, calls } = harness({
      "GET /current": {
        id: "a",
        name: "Acme",
        slug: "acme",
        legalName: "Acme Inc.",
        status: "Closed",
        version: 4,
        myRole: "Admin",
      },
    });
    expect(await service.getAccountInfo()).toEqual({
      id: "a",
      name: "Acme",
      slug: "acme",
      legalName: "Acme Inc.",
      status: "Closed",
      version: 4,
      myRole: "Admin",
    });
    await service.renameAccount("New", 4);
    expect(calls.at(-1)).toMatchObject({
      method: "PUT",
      url: "/rename",
      body: { name: "New", expectedVersion: 4 },
      headers: { "X-Account-Id": "acc-1" },
    });
    await service.setLegalName("Acme Inc.", 5);
    expect(calls.at(-1)).toMatchObject({
      method: "PUT",
      url: "/legal-name",
      body: { legalName: "Acme Inc.", expectedVersion: 5 },
      headers: { "X-Account-Id": "acc-1" },
    });
  });

  it("maps members and quotes the version on role and status writes", async () => {
    const { service, calls } = harness({
      "GET /members": {
        items: [
          {
            id: "m",
            userId: "u",
            name: "An",
            email: "an@x.io",
            role: "Admin",
            status: "Suspended",
            version: 2,
            isMe: true,
          },
        ],
        nextCursor: "50",
        total: 120,
      },
      "GET /members?search=an&role=Admin&status=Suspended&cursor=50": {
        items: [],
        nextCursor: null,
        total: 0,
      },
    });
    expect(await service.listMembers()).toEqual({
      items: [
        {
          id: "m",
          userId: "u",
          name: "An",
          email: "an@x.io",
          role: "Admin",
          status: "Suspended",
          version: 2,
          isMe: true,
        },
      ],
      nextCursor: "50",
      total: 120,
    });
    await service.listMembers({
      search: " an ",
      role: "Admin",
      status: "Suspended",
      cursor: "50",
    });
    expect(calls.at(-1)).toMatchObject({
      url: "/members?search=an&role=Admin&status=Suspended&cursor=50",
    });
    await service.changeMemberRole("m", "Member", 2);
    expect(calls.at(-1)).toMatchObject({
      method: "PUT",
      url: "/members/m/role",
      body: { role: "Member", expectedVersion: 2 },
    });
    await service.setMemberStatus("m", "Remove", 3);
    expect(calls.at(-1)).toMatchObject({
      url: "/members/m/status",
      body: { action: "Remove", expectedVersion: 3 },
    });
    await service.transferOwnership("m", {
      keepOwnerRole: false,
      expectedVersion: 3,
      stepUpToken: "proof",
    });
    expect(calls.at(-1)).toMatchObject({
      method: "POST",
      url: "/members/m/transfer-ownership",
      body: { keepOwnerRole: false, expectedVersion: 3, stepUpToken: "proof" },
    });
  });

  it("returns the invitation token only from the create answer", async () => {
    const invitation = {
      id: "i",
      email: "n@x.io",
      role: "Member",
      status: "Pending",
      expiresAt: "2026-12-20T00:00:00Z",
      createdAt: "2026-12-06T00:00:00Z",
      version: 1,
    };
    const { service, calls } = harness({
      "POST /invitations": { invitation, token: "tok", existing: false },
      "GET /invitations": [invitation],
    });
    const result = await service.invitePerson({
      email: "n@x.io",
      role: "Member",
      expiryDays: 7,
    });
    expect(result).toMatchObject({ token: "tok", existing: false });
    expect(calls.at(-1)?.body).toEqual({
      email: "n@x.io",
      role: "Member",
      expiryDays: 7,
    });
    expect(JSON.stringify(await service.listInvitations())).not.toContain(
      "tok",
    );
    await service.revokeInvitation("i", 1);
    expect(calls.at(-1)).toMatchObject({
      url: "/invitations/i/revoke",
      body: { expectedVersion: 1 },
    });
  });

  it("accepts an invitation without an Account header", async () => {
    const { service, calls } = harness({
      "POST /invitations/accept": { accountId: "a9", alreadyMember: true },
    });
    expect(await service.acceptInvitation("tok")).toEqual({
      accountId: "a9",
      alreadyMember: true,
    });
    expect(calls.at(-1)).toMatchObject({ body: { token: "tok" } });
    expect(calls.at(-1)?.headers).toBeUndefined();
  });

  it("sends the close and reopen proofs and reads the lifecycle", async () => {
    const { service, calls } = harness({
      "GET /lifecycle": {
        name: "Acme",
        status: "Active",
        version: 2,
        members: 3,
        pendingInvitations: 1,
        workspaces: 2,
        routes: 1,
        reopenWindowDays: 30,
        closedAt: null,
      },
    });
    expect(await service.getLifecycle()).toMatchObject({
      members: 3,
      reopenWindowDays: 30,
      closedAt: null,
    });
    await service.closeAccount({
      confirmName: "Acme",
      expectedVersion: 2,
      stepUpToken: "p",
    });
    expect(calls.at(-1)).toMatchObject({
      url: "/lifecycle/close",
      body: { confirmName: "Acme", expectedVersion: 2, stepUpToken: "p" },
    });
    await service.reopenAccount({
      expectedVersion: 3,
      stepUpToken: "q",
      reason: "x",
    });
    expect(calls.at(-1)).toMatchObject({
      url: "/lifecycle/reopen",
      body: { expectedVersion: 3, stepUpToken: "q", reason: "x" },
    });
  });

  it("reads and sets the region and the routes", async () => {
    const { service, calls } = harness({
      "GET /region": {
        defaultRegionCode: null,
        version: 1,
        supported: [{ code: "VN", name: "Vietnam" }],
      },
      "GET /routes": {
        routes: [
          {
            id: "r",
            slug: "s",
            workspaceId: null,
            isDefault: true,
            version: 2,
          },
        ],
        workspaces: [{ id: "w", name: "W", slug: "w", status: "Active" }],
      },
      "POST /routes": {
        id: "r2",
        slug: "t",
        workspaceId: "w",
        isDefault: false,
        version: 1,
      },
    });
    expect(await service.getRegion()).toMatchObject({
      defaultRegionCode: null,
      supported: [{ code: "VN" }],
    });
    await service.setRegion("VN", 1);
    expect(calls.at(-1)).toMatchObject({
      method: "PUT",
      url: "/region",
      body: { regionCode: "VN", expectedVersion: 1 },
    });
    expect((await service.listRoutes()).routes[0]).toMatchObject({
      slug: "s",
      isDefault: true,
    });
    expect(
      await service.createRoute({
        slug: "t",
        workspaceId: "w",
        isDefault: false,
      }),
    ).toMatchObject({ id: "r2" });
    await service.changeRoute("r", "Link", 2, "w");
    expect(calls.at(-1)).toMatchObject({
      url: "/routes/r/change",
      body: { change: "Link", workspaceId: "w", expectedVersion: 2 },
    });
  });

  it("switches a domain's auto-join with its version, and the domain row carries both", async () => {
    const { service, calls } = harness();
    await service.setDomainAutoJoin("d1", true, 6);
    expect(calls.at(-1)).toMatchObject({
      method: "PUT",
      url: "/sso/domains/d1/auto-join",
      body: { enabled: true, expectedVersion: 6 },
    });
    expect(
      parseSsoDomain({
        id: "d",
        domain: "a.io",
        status: "Verified",
        txtHost: "a.io",
        txtValue: null,
        verifiedAt: null,
        autoJoin: true,
        version: 6,
      }),
    ).toMatchObject({ autoJoin: true, version: 6 });
    expect(
      parseSsoDomain({
        id: "d",
        domain: "a.io",
        status: "Pending",
        txtHost: "a.io",
        txtValue: "v",
        verifiedAt: null,
      }),
    ).toMatchObject({ autoJoin: false, version: 0 });
  });
});

describe("administration failures", () => {
  it.each([
    [{ status: 412, code: "common.precondition-failed" }, "stale"],
    [{ status: 403, code: "forbidden" }, "forbidden"],
    [{ status: 403, code: "account.suspended" }, "closed"],
    [{ status: 404, code: "accounts.invitation.invalid" }, "not-found"],
    [
      {
        status: 422,
        code: "business_rule",
        details: { ruleCode: "Accounts_Owner_CannotDowngradeLastOwner" },
      },
      "last-owner",
    ],
    [
      { status: 409, code: "accounts.invitation.already-member" },
      "already-member",
    ],
    [{ status: 400, code: "accounts.close.name-mismatch" }, "name-mismatch"],
    [
      { status: 412, code: "identity.security.step-up-required" },
      "step-up-required",
    ],
    [
      { status: 400, code: "identity.security.step-up-invalid-code" },
      "step-up-invalid",
    ],
    [
      { status: 400, code: "accounts.region.unsupported" },
      "unsupported-region",
    ],
    [{ status: 409, code: "accounts.route.slug-taken" }, "slug-taken"],
    [
      { status: 409, code: "accounts.route.workspace-foreign" },
      "workspace-foreign",
    ],
    [{ status: 500 }, "failed"],
    [null, "failed"],
  ])("reads %j as %s", (error, expected) => {
    expect(adminFailureOf(error)).toBe(expected);
  });

  it("builds the invitation link from the origin and an encoded token", () => {
    expect(invitationLink("https://app.example", "a b/c")).toBe(
      "https://app.example/account-invitation?token=a%20b%2Fc",
    );
  });
});
