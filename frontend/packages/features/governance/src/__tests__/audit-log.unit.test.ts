import { describe, expect, it } from "vitest";
import { auditLogQuery, parseAuditLogPage } from "../core/audit-log";

describe("parseAuditLogPage", () => {
  it("reads rows and the cursor, and keeps a System row without an actor", () => {
    const page = parseAuditLogPage({
      items: [
        {
          id: "a",
          occurredAt: "2026-12-10T09:00:00Z",
          actorUserId: null,
          actorType: "System",
          action: "RetentionSweep",
          resourceType: null,
          severity: "Info",
          outcome: "Succeeded",
        },
      ],
      nextCursor: "next",
    });
    expect(page.nextCursor).toBe("next");
    expect(page.items).toEqual([
      expect.objectContaining({
        id: "a",
        actorUserId: null,
        actorType: "System",
      }),
    ]);
  });

  it("reads a rule change's name, the name before a rename and the reason of a platform stop, whichever way the keys are cased", () => {
    const row = (action: string, before: unknown, after: unknown) => ({
      id: action,
      occurredAt: "2026-12-10T09:00:00Z",
      actorUserId: null,
      actorType: "System",
      action,
      resourceType: "automation.rule",
      before,
      after,
    });
    const page = parseAuditLogPage({
      items: [
        row(
          "AutomationRuleDisabled",
          { Name: "Digest", Status: "Active" },
          {
            Name: "Digest",
            Status: "Disabled",
            Reason: "The rule's board was archived.",
          },
        ),
        row(
          "AutomationRuleEdited",
          { name: "Digest" },
          { name: "Weekly digest" },
        ),
        row("AutomationRuleCreated", null, { Name: "Digest", Reason: null }),
      ],
      nextCursor: null,
    });
    expect(page.items.map((r) => r.rule)).toEqual([
      {
        name: "Digest",
        previousName: null,
        reason: "The rule's board was archived.",
      },
      { name: "Weekly digest", previousName: "Digest", reason: null },
      { name: "Digest", previousName: null, reason: null },
    ]);
  });

  it("gives no rule summary to a row of another resource kind", () => {
    const page = parseAuditLogPage({
      items: [
        {
          id: "a",
          occurredAt: "2026-12-10T09:00:00Z",
          action: "MemberRoleChanged",
          resourceType: "workspaces.member",
          after: { Name: "x" },
        },
      ],
    });
    expect(page.items[0]?.rule).toBeNull();
  });

  it("drops a row with no id, time or action and tolerates an empty body", () => {
    expect(
      parseAuditLogPage({ items: [{ id: "a" }, null, "x"], nextCursor: "" }),
    ).toEqual({ items: [], nextCursor: null });
    expect(parseAuditLogPage(null)).toEqual({ items: [], nextCursor: null });
  });
});

describe("auditLogQuery", () => {
  it("writes only the filters that are set", () => {
    expect(auditLogQuery({})).toBe("");
    expect(
      auditLogQuery(
        { actorUserId: "u1", outcome: "Denied", occurredFrom: null },
        { limit: "50" },
      ),
    ).toBe("?limit=50&actorUserId=u1&outcome=Denied");
  });
});
