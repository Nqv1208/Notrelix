import { describe, expect, it } from "vitest";

import {
  assignFailureOf,
  parseAccessExplanation,
  grantChange,
  heldCustomRole,
  parseCatalogBaselines,
  parseWorkspaceCustomRoles,
  parseWorkspaceRoleList,
} from "../core/workspace-roles";

const catalog = parseCatalogBaselines({
  actions: [
    {
      action: "CreateBoard",
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "allow",
        guest: "deny",
      },
    },
    {
      action: "UpdateItem",
      baseline: {
        owner: "allow",
        admin: "level",
        member: "level",
        guest: "level",
      },
    },
    {
      action: "ReadAudit",
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "deny",
        guest: "deny",
      },
    },
    {
      action: "ReadBilling",
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "deny",
        guest: "deny",
      },
    },
    { baseline: {} },
  ],
});

const roles = parseWorkspaceCustomRoles({
  roles: [
    { kind: "BuiltIn", name: "Member", baseRole: "Member" },
    {
      kind: "Custom",
      id: "r-audit",
      name: "Kiểm toán nội bộ",
      baseRole: "Member",
      status: "Active",
      addedActions: ["ReadAudit", "ReadBilling"],
      removedActions: ["CreateBoard", "UpdateItem"],
      holderUserIds: ["u-lan", "u-dang"],
    },
  ],
});

describe("workspace custom roles", () => {
  it("keeps the custom rows and finds who holds them", () => {
    expect(catalog).toHaveLength(4);
    expect(roles).toHaveLength(1);
    expect(heldCustomRole(roles, "u-lan")?.id).toBe("r-audit");
    expect(heldCustomRole(roles, "u-huong")).toBeNull();
  });

  it("says what moving to and from a custom role gives and takes, in catalog order", () => {
    const audit = roles[0];
    if (!audit) throw new Error("fixture");
    expect(grantChange(catalog, "Member", audit)).toEqual({
      gained: ["ReadAudit", "ReadBilling"],
      lost: ["CreateBoard", "UpdateItem"],
    });
    expect(grantChange(catalog, audit, "Member")).toEqual({
      gained: ["CreateBoard", "UpdateItem"],
      lost: ["ReadAudit", "ReadBilling"],
    });
  });

  it("reads the server's refusals", () => {
    expect(
      assignFailureOf({ status: 403, code: "plan.feature_not_enabled" }),
    ).toBe("frozen");
    expect(
      assignFailureOf({ status: 422, ruleCode: "Governance_Role_NoSeat" }),
    ).toBe("no-seat");
    expect(
      assignFailureOf({ status: 422, ruleCode: "Governance_Role_SeatsOnHold" }),
    ).toBe("seats-on-hold");
    // The same reasons when the refused role is a built-in one.
    expect(
      assignFailureOf({
        status: 400,
        details: { ruleCode: "Workspaces_Member_SeatUnavailable" },
      }),
    ).toBe("no-seat");
    expect(
      assignFailureOf({
        status: 400,
        details: { ruleCode: "Workspaces_Member_SeatsOnHold" },
      }),
    ).toBe("seats-on-hold");
    expect(
      assignFailureOf({
        status: 422,
        details: { ruleCode: "Governance_Role_Archived" },
      }),
    ).toBe("archived");
    expect(
      assignFailureOf({
        status: 422,
        ruleCode: "Governance_Role_BillingOwnerOnly",
      }),
    ).toBe("billing-owner-only");
    expect(assignFailureOf({ status: 403 })).toBe("forbidden");
    expect(assignFailureOf({ status: 404 })).toBe("gone");
    expect(assignFailureOf(new Error("x"))).toBe("failed");
  });
});

describe("workspace role list", () => {
  it("reads whether the plan still gives custom roles", () => {
    expect(
      parseWorkspaceRoleList({ roles: [], customRolesEnabled: true }).enabled,
    ).toBe(true);
    expect(parseWorkspaceRoleList({ roles: [] }).enabled).toBe(false);
  });
});

describe("parseAccessExplanation", () => {
  it("keeps the decision, the sources and the steps in the server's order", () => {
    const parsed = parseAccessExplanation({
      allowed: false,
      decision: "Denied",
      storedRole: "Member",
      effectiveRole: "Member",
      customRoleName: "Internal audit",
      sources: ["custom-role", 7],
      steps: [
        { order: 2, code: "baseline", outcome: "allows", detail: "x" },
        { order: 1, code: "membership", outcome: "applies", detail: "x" },
        { order: 3, code: "odd", outcome: "maybe", detail: "x" },
      ],
    });
    expect(parsed.allowed).toBe(false);
    expect(parsed.customRoleName).toBe("Internal audit");
    expect(parsed.sources).toEqual(["custom-role"]);
    expect(parsed.steps.map((step) => step.code)).toEqual([
      "membership",
      "baseline",
    ]);
  });

  it("reads an unknown role as Member and a missing body as not allowed", () => {
    const parsed = parseAccessExplanation(null);
    expect(parsed.allowed).toBe(false);
    expect(parsed.storedRole).toBe("Member");
    expect(parsed.steps).toEqual([]);
  });
});
