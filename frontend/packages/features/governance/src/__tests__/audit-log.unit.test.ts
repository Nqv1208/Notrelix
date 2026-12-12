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
