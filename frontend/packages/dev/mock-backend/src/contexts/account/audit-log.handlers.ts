/**
 * The workspace audit log on the Governance contracts (`Governance.AuditLog.*`):
 *
 *   GET /workspaces/:workspaceId/audit-logs          newest first, cursor page (default 50, max 200); Owner and Admin
 *   GET /workspaces/:workspaceId/audit-logs/export   a CSV of the same rows (at most 10,000); Owner only
 *
 * Anyone else gets the NotFound of a missing workspace (a non-member) or 403. Rows are seeded from the workspace's
 * own members, so a filter by person finds somebody. `occurredTo` is exclusive, as on the producer.
 */
import { defineMockOperation } from "../../operations/types";
import type { MockStore } from "../../state/mock-store";
import { notFound, ok } from "../../transport/create-response";

const DEFAULT_LIMIT = 50;
const MAX_LIMIT = 200;
const SEED_ROWS = 120;
const WINDOW_DAYS = 365;

interface Row {
  id: string;
  occurredAt: string;
  actorUserId: string | null;
  actorType: "User" | "System";
  action: string;
  resourceType: string | null;
  resourceId: string | null;
  subjectType: string | null;
  subjectId: string | null;
  severity: "Info" | "Warning";
  outcome: "Succeeded" | "Denied";
  metadata: Record<string, never>;
  before: unknown;
  after: unknown;
}

const KINDS = [
  { action: "MemberRoleChanged", resourceType: "workspaces.member" },
  { action: "ShareLinkCreated", resourceType: "governance.share-link" },
  { action: "AccessDenied", resourceType: "workspaces.workspace" },
  { action: "ApiTokenIssued", resourceType: "identity.api-token" },
  { action: "SharingPolicyChanged", resourceType: "workspaces.workspace" },
  { action: "TeamCreated", resourceType: "workspaces.team" },
  // A rule change carries the rule's name and status before and after, keyed as the producer writes them.
  {
    action: "AutomationRuleEnabled",
    resourceType: "automation.rule",
    before: { Name: "Weekly digest", Status: "Disabled", Version: 3 },
    after: { Name: "Weekly digest", Status: "Active", Version: 4 },
  },
] as const;

const CACHE = new WeakMap<MockStore, Map<string, Row[]>>();

function rowsOf(store: MockStore, workspaceId: string): Row[] {
  let byWorkspace = CACHE.get(store);
  if (!byWorkspace) {
    byWorkspace = new Map();
    CACHE.set(store, byWorkspace);
  }
  const cached = byWorkspace.get(workspaceId);
  if (cached) return cached;
  const members = store.getWorkspaceMembers(workspaceId);
  const rows: Row[] = Array.from({ length: SEED_ROWS }, (_, index) => {
    const kind = KINDS[index % KINDS.length]!;
    const system = index % 17 === 16 || members.length === 0;
    const denied = kind.action === "AccessDenied";
    return {
      id: `00000000-0000-4000-8000-${String(index).padStart(12, "0")}`,
      occurredAt: store.getClock().offsetMinutes(-(index * 53 + 7)),
      actorUserId: system ? null : members[index % members.length]!.userId,
      actorType: system ? "System" : "User",
      action: system ? "RetentionSweep" : kind.action,
      resourceType: system ? null : kind.resourceType,
      resourceId: null,
      subjectType: null,
      subjectId: null,
      severity: denied ? "Warning" : "Info",
      outcome: denied && !system ? "Denied" : "Succeeded",
      metadata: {},
      before: system ? null : "before" in kind ? kind.before : null,
      after: system ? null : "after" in kind ? kind.after : null,
    };
  });
  byWorkspace.set(workspaceId, rows);
  return rows;
}

interface Filters {
  actorUserId?: string;
  outcome?: string;
  occurredFrom?: string;
  occurredTo?: string;
}

function matching(
  store: MockStore,
  workspaceId: string,
  filters: Filters,
  floor: number | null,
): Row[] {
  const from = filters.occurredFrom ? Date.parse(filters.occurredFrom) : null;
  const to = filters.occurredTo ? Date.parse(filters.occurredTo) : null;
  return rowsOf(store, workspaceId).filter((row) => {
    const at = Date.parse(row.occurredAt);
    return (
      (!filters.actorUserId || row.actorUserId === filters.actorUserId) &&
      (!filters.outcome || row.outcome === filters.outcome) &&
      (from === null || at >= from) &&
      (to === null || at < to) &&
      (floor === null || at >= floor)
    );
  });
}

const refused = (detail: string) => ({
  status: 403,
  body: { title: "Forbidden", status: 403, detail },
});

const csvCell = (value: string | null) => {
  const text = value ?? "";
  const safe = /^[=+\-@\t\r]/.test(text) ? `'${text}` : text;
  return /[",\r\n]/.test(safe) ? `"${safe.replace(/"/g, '""')}"` : safe;
};

export const auditLogOperations = [
  defineMockOperation<
    { workspaceId: string },
    never,
    Filters & { cursor?: string; limit?: string }
  >({
    id: "governance.auditLog.list",
    contract: { kind: "openapi", operationId: "Governance.AuditLog.List" },
    method: "GET",
    route: "/workspaces/:workspaceId/audit-logs",
    async handle({ params, query, store }) {
      const role = store.getCurrentMemberRole(params.workspaceId);
      if (role === null) return notFound();
      if (role !== "owner" && role !== "admin")
        return refused("Only an Owner or Admin can read the audit log.");
      const limit =
        query.limit === undefined ? DEFAULT_LIMIT : Number(query.limit);
      if (!Number.isInteger(limit) || limit < 1 || limit > MAX_LIMIT)
        return { status: 400, body: { title: "Limit is out of range." } };
      const start = query.cursor === undefined ? 0 : Number(query.cursor);
      const all = matching(store, params.workspaceId, query, null);
      return ok({
        items: all.slice(start, start + limit),
        nextCursor: start + limit < all.length ? String(start + limit) : null,
      });
    },
  }),

  defineMockOperation<{ workspaceId: string }, never, Filters>({
    id: "governance.auditLog.export",
    contract: { kind: "openapi", operationId: "Governance.AuditLog.Export" },
    method: "GET",
    route: "/workspaces/:workspaceId/audit-logs/export",
    async handle({ params, query, store }) {
      const role = store.getCurrentMemberRole(params.workspaceId);
      if (role === null) return notFound();
      if (role !== "owner")
        return refused("Only the workspace Owner can export the audit log.");
      const floor =
        Date.parse(store.getClock().offsetMinutes(0)) -
        WINDOW_DAYS * 86_400_000;
      const rows = matching(store, params.workspaceId, query, floor);
      const lines = [
        "occurred_at,actor_user_id,actor_type,action,outcome,severity,resource_type,resource_id",
        ...rows.map((row) =>
          [
            row.occurredAt,
            row.actorUserId,
            row.actorType,
            row.action,
            row.outcome,
            row.severity,
            row.resourceType,
            row.resourceId,
          ]
            .map(csvCell)
            .join(","),
        ),
      ];
      return {
        status: 200,
        headers: {
          "Content-Type": "text/csv; charset=utf-8",
          "Content-Disposition": 'attachment; filename="audit-log.csv"',
        },
        rawBody: `${lines.join("\r\n")}\r\n`,
      };
    },
  }),
];
