import { describe, expect, it } from "vitest";

import {
  actionRule,
  draftProblems,
  isOn,
  parsePermissionCatalog,
  roleSaveFailureOf,
  toggleAction,
  type RoleDraft,
} from "../core/roles";

const [audit, createBoard, viewBoard, apiKeys] = parsePermissionCatalog({
  actions: [
    {
      action: "ReadAudit",
      area: "audit",
      canAdd: true,
      canRemove: true,
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "deny",
        guest: "deny",
      },
    },
    {
      action: "CreateBoard",
      area: "boards",
      canAdd: true,
      canRemove: true,
      baseline: {
        owner: "allow",
        admin: "allow",
        member: "allow",
        guest: "deny",
      },
    },
    {
      action: "ViewBoard",
      area: "boards",
      canAdd: false,
      canRemove: true,
      baseline: {
        owner: "allow",
        admin: "level",
        member: "level",
        guest: "level",
      },
    },
    {
      action: "ManageApiKeys",
      area: "workspace",
      locked: true,
      baseline: {
        owner: "allow",
        admin: "deny",
        member: "deny",
        guest: "deny",
      },
    },
  ],
});
if (!audit || !createBoard || !viewBoard || !apiKeys)
  throw new Error("fixture");

const blank: RoleDraft = {
  name: "Kiểm toán",
  description: "",
  baseRole: "Member",
  added: [],
  removed: [],
};

describe("a custom role draft", () => {
  it("judges each action the way the server does", () => {
    expect(actionRule(apiKeys, "Admin")).toBe("owner-only");
    expect(actionRule(audit, "Member")).toBe("toggle");
    expect(actionRule(audit, "Guest")).toBe("guest-capped");
    expect(actionRule(createBoard, "Guest")).toBe("guest-capped");
    expect(actionRule(viewBoard, "Guest")).toBe("toggle");
  });

  it("records a toggle only when it differs from the base", () => {
    const added = toggleAction(blank, audit, true);
    expect(added.added).toEqual(["ReadAudit"]);
    expect(isOn(added, audit)).toBe(true);

    const removed = toggleAction(added, createBoard, false);
    expect(removed.removed).toEqual(["CreateBoard"]);
    expect(isOn(removed, createBoard)).toBe(false);

    const back = toggleAction(
      toggleAction(removed, audit, false),
      createBoard,
      true,
    );
    expect(back.added).toEqual([]);
    expect(back.removed).toEqual([]);
  });

  it("lists what the form must fix before saving", () => {
    expect(draftProblems({ ...blank, name: " " }, [])).toEqual([
      "name-required",
      "no-changes",
    ]);
    expect(
      draftProblems(
        { ...blank, name: "x".repeat(61), added: ["ReadAudit"] },
        [],
      ),
    ).toEqual(["name-too-long"]);
    expect(
      draftProblems({ ...blank, name: " kiểm TOÁN ", added: ["ReadAudit"] }, [
        "Kiểm toán",
      ]),
    ).toEqual(["name-taken"]);
    expect(draftProblems({ ...blank, baseRole: null }, [])).toEqual([
      "base-required",
    ]);
    expect(draftProblems({ ...blank, removed: ["CreateBoard"] }, [])).toEqual(
      [],
    );
  });

  it("names a refused save", () => {
    expect(
      roleSaveFailureOf({ status: 409, code: "governance.role.name_taken" }),
    ).toBe("name-taken");
    expect(roleSaveFailureOf({ status: 412 })).toBe("stale");
    expect(
      roleSaveFailureOf({
        status: 422,
        code: "business_rule",
        ruleCode: "Governance_Role_LimitReached",
      }),
    ).toBe("limit");
    expect(
      roleSaveFailureOf({
        status: 422,
        details: { ruleCode: "Governance_Role_NoChanges" },
      }),
    ).toBe("no-changes");
    expect(
      roleSaveFailureOf({ status: 403, code: "plan.feature_not_enabled" }),
    ).toBe("plan");
    expect(roleSaveFailureOf({ status: 403 })).toBe("forbidden");
    expect(roleSaveFailureOf({ status: 422 })).toBe("invalid");
    expect(roleSaveFailureOf(new TypeError("network"))).toBe("failed");
  });
});
