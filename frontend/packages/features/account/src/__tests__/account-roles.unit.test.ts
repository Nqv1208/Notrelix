import { describe, expect, it } from "vitest";

import {
  groupByArea,
  parseCustomRoles,
  parsePermissionCatalog,
} from "../core/roles";
import { cellFor } from "../web/admin/account-roles-surface";

describe("account roles", () => {
  it("reads custom roles and drops rows it cannot show", () => {
    const roles = parseCustomRoles({
      roles: [
        {
          id: "r-1",
          name: "Kiểm toán nội bộ",
          description: "  ",
          baseRole: "Member",
          status: "Active",
          addedActions: ["ReadAudit", 3],
          removedActions: null,
          version: 4,
          memberCount: 3,
        },
        { id: "r-2", name: "Cũ", baseRole: "Member", status: "Archived" },
        { id: "r-3", name: "Không gốc", baseRole: "Owner2" },
        { name: "Không id", baseRole: "Member" },
      ],
    });

    expect(roles).toEqual([
      {
        id: "r-1",
        name: "Kiểm toán nội bộ",
        description: null,
        baseRole: "Member",
        status: "Active",
        addedActions: ["ReadAudit"],
        removedActions: [],
        version: 4,
        memberCount: 3,
      },
      {
        id: "r-2",
        name: "Cũ",
        description: null,
        baseRole: "Member",
        status: "Archived",
        addedActions: [],
        removedActions: [],
        version: 0,
        memberCount: 0,
      },
    ]);
    expect(parseCustomRoles(null)).toEqual([]);
  });

  it("reads the catalog with each built-in role's default", () => {
    const catalog = parsePermissionCatalog({
      actions: [
        {
          action: "ReadAudit",
          area: "audit",
          level: "workspace",
          canAdd: true,
          canRemove: true,
          locked: false,
          baseline: {
            owner: "allow",
            admin: "allow",
            member: "deny",
            guest: "deny",
          },
        },
        {
          action: "ViewBoard",
          area: "boards",
          level: "resource",
          baseline: {
            owner: "allow",
            admin: "level",
            member: "level",
            guest: "maybe",
          },
        },
        { area: "boards" },
      ],
    });

    expect(catalog).toHaveLength(2);
    expect(catalog[0]?.baseline).toEqual({
      Owner: "allow",
      Admin: "allow",
      Member: "deny",
      Guest: "deny",
    });
    // An unknown cell is read as deny, never as a grant.
    expect(catalog[1]?.baseline.Guest).toBe("deny");
    expect(catalog[1]).toMatchObject({
      level: "resource",
      canAdd: false,
      canRemove: false,
      locked: false,
    });
  });

  it("groups the catalog by area in the order the catalog names them", () => {
    const catalog = parsePermissionCatalog({
      actions: [
        { action: "ReadAudit", area: "audit" },
        { action: "CreateBoard", area: "boards" },
        { action: "ViewBoard", area: "boards" },
      ],
    });

    expect(
      groupByArea(catalog).map((g) => [g.area, g.actions.map((a) => a.action)]),
    ).toEqual([
      ["audit", ["ReadAudit"]],
      ["boards", ["CreateBoard", "ViewBoard"]],
    ]);
  });

  it("applies a custom role's changes on top of its base role", () => {
    const [audit, board] = parsePermissionCatalog({
      actions: [
        {
          action: "ReadAudit",
          area: "audit",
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
          baseline: {
            owner: "allow",
            admin: "allow",
            member: "allow",
            guest: "deny",
          },
        },
      ],
    });
    const [role] = parseCustomRoles({
      roles: [
        {
          id: "r-1",
          baseRole: "Member",
          addedActions: ["ReadAudit"],
          removedActions: ["CreateBoard"],
        },
      ],
    });
    if (!audit || !board || !role) throw new Error("fixture");

    expect(cellFor(audit, { kind: "custom", role })).toEqual({
      cell: "allow",
      changed: true,
    });
    expect(cellFor(board, { kind: "custom", role })).toEqual({
      cell: "deny",
      changed: true,
    });
    expect(cellFor(audit, { kind: "builtIn", role: "Admin" })).toEqual({
      cell: "allow",
      changed: false,
    });
  });
});
