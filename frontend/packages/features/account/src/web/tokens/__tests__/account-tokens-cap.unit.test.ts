import { describe, expect, it } from "vitest";
import type { AccountApiToken } from "../../../core/types/account";
import { isOverCap } from "../account-tokens-surface";

const DAY = 24 * 60 * 60 * 1000;
const token = (
  days: number,
  over: Partial<AccountApiToken> = {},
): AccountApiToken => ({
  id: "t",
  name: "CI",
  status: "active",
  lastUsedAt: null,
  createdAt: new Date(0).toISOString(),
  expiresAt: new Date(days * DAY).toISOString(),
  suffix: null,
  scopes: ["work:read"],
  ...over,
});

describe("isOverCap", () => {
  it("flags an active token issued for longer than the workspace cap", () => {
    expect(isOverCap(token(365), 90)).toBe(true);
    expect(isOverCap(token(90), 90)).toBe(false);
  });

  it("flags nothing without a cap, or for a revoked, expired or never-ending token", () => {
    expect(isOverCap(token(365), null)).toBe(false);
    expect(isOverCap(token(365, { status: "revoked" }), 90)).toBe(false);
    expect(isOverCap(token(365, { status: "expired" }), 90)).toBe(false);
    expect(isOverCap(token(365, { expiresAt: null }), 90)).toBe(false);
  });
});
