import { describe, expect, it, vi } from "vitest";
import {
  createAccountService,
  mergeAuditPage,
  type AccountApiClient,
  type AccountEndpoints,
} from "../core/api/account.service";
import type { AccountAuditEntry } from "../core";

const endpoints = {
  auth: { bootstrap: "/auth/bootstrap" },
  accounts: {
    audit: "/accounts/audit",
    role: (roleId: string) => `/accounts/roles/${roleId}`,
    roleArchive: (roleId: string) => `/accounts/roles/${roleId}/archive`,
    roleUsage: (roleId: string) => `/accounts/roles/${roleId}/usage`,
    roleActivity: "/accounts/roles/activity",
    permissionCatalog: "/permissions/catalog",
  },
} as unknown as AccountEndpoints;

function change(id: string, at: string): AccountAuditEntry {
  return {
    source: "account",
    id,
    kind: "AccountRenamed",
    actorName: "Lan",
    summary: "A → B",
    occurredAt: at,
  };
}

function role(id: string, at: string): AccountAuditEntry {
  return {
    source: "role",
    id,
    kind: "Created",
    actorName: "Lan",
    roleName: "Reviewer",
    workspaceId: null,
    subjectName: null,
    occurredAt: at,
  };
}

const both = { account: { before: null }, role: { before: null } };

describe("merging the Account trail and the role trail", () => {
  it("shows the newest rows of both, newest first", () => {
    const page = mergeAuditPage(
      both,
      {
        items: [
          change("c2", "2026-11-28T00:00:00Z"),
          change("c1", "2026-11-20T00:00:00Z"),
        ],
        hasMore: false,
      },
      { items: [role("r1", "2026-11-25T00:00:00Z")], hasMore: false },
      20,
    );

    expect(page.entries.map((e) => e.id)).toEqual(["c2", "r1", "c1"]);
    expect(page.next).toBeNull();
  });

  it("continues each trail from its last shown row so a row left over is read again", () => {
    const page = mergeAuditPage(
      both,
      {
        items: [
          change("c2", "2026-11-28T00:00:00Z"),
          change("c1", "2026-11-10T00:00:00Z"),
        ],
        hasMore: false,
      },
      {
        items: [
          role("r2", "2026-11-27T00:00:00Z"),
          role("r1", "2026-11-26T00:00:00Z"),
        ],
        hasMore: true,
      },
      3,
    );

    expect(page.entries.map((e) => e.id)).toEqual(["c2", "r2", "r1"]);
    expect(page.next).toEqual({
      account: { before: "2026-11-28T00:00:00Z" },
      role: { before: "2026-11-26T00:00:00Z" },
    });
  });

  it("restarts a trail from where it stood when none of its rows made the page", () => {
    const page = mergeAuditPage(
      { account: { before: "2026-11-01T00:00:00Z" }, role: { before: null } },
      { items: [change("c1", "2026-10-01T00:00:00Z")], hasMore: false },
      { items: [role("r1", "2026-11-27T00:00:00Z")], hasMore: false },
      1,
    );

    expect(page.entries.map((e) => e.id)).toEqual(["r1"]);
    expect(page.next).toEqual({
      account: { before: "2026-11-01T00:00:00Z" },
      role: null,
    });
  });
});

describe("reading an audit page", () => {
  it("asks only the Account trail for Security, with its kinds and the window start", async () => {
    const get = vi
      .fn()
      .mockResolvedValueOnce({ accountId: "acc-1" })
      .mockResolvedValueOnce({
        items: [
          {
            id: "c1",
            kind: "MfaRequirementChanged",
            actorName: null,
            summary: "On",
            occurredAt: "2026-11-28T00:00:00Z",
          },
          {
            id: "c0",
            kind: "SomethingNew",
            summary: "",
            occurredAt: "2026-11-27T00:00:00Z",
          },
        ],
        hasMore: false,
      });
    const service = createAccountService(
      { get } as unknown as AccountApiClient,
      endpoints,
    );

    const page = await service.getAuditPage(
      "security",
      "2026-11-01T00:00:00.000Z",
      null,
    );

    expect(get).toHaveBeenCalledTimes(2);
    const url = new URL(get.mock.calls[1]?.[0] as string, "http://x");
    expect(url.pathname).toBe("/accounts/audit");
    expect(url.searchParams.getAll("kind")).toContain("SsoDomainVerified");
    expect(url.searchParams.getAll("kind")).not.toContain("AccountRenamed");
    expect(url.searchParams.get("from")).toBe("2026-11-01T00:00:00.000Z");
    expect(get.mock.calls[1]?.[1]).toMatchObject({
      headers: { "X-Account-Id": "acc-1" },
    });
    expect(page.entries).toEqual([
      {
        source: "account",
        id: "c1",
        kind: "MfaRequirementChanged",
        actorName: null,
        summary: "On",
        occurredAt: "2026-11-28T00:00:00Z",
      },
    ]);
    expect(page.next).toBeNull();
  });

  it("asks only the role trail for Roles", async () => {
    const get = vi
      .fn()
      .mockResolvedValueOnce({ accountId: "acc-1" })
      .mockResolvedValueOnce({ items: [], hasMore: false });
    const service = createAccountService(
      { get } as unknown as AccountApiClient,
      endpoints,
    );

    await service.getAuditPage("roles", null, null);

    expect(get).toHaveBeenCalledTimes(2);
    expect(get.mock.calls[1]?.[0]).toMatch(
      /^\/accounts\/roles\/activity\?limit=20$/,
    );
  });
});
