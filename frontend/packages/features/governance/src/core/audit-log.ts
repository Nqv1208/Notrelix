/**
 * The workspace audit log as an administrator reads it (UC-GOV-H02, H03). Framework-neutral: no React, no DOM.
 */

export interface AuditLogRow {
  readonly id: string;
  readonly occurredAt: string;
  /** `null` for a platform (System) change. */
  readonly actorUserId: string | null;
  readonly actorType: string;
  /** The audit action name, for example `MemberRoleChanged`. */
  readonly action: string;
  readonly resourceType: string | null;
  readonly resourceId: string | null;
  readonly severity: string;
  /** `Succeeded`, `Denied`, ... as the producer wrote it. */
  readonly outcome: string;
}

export interface AuditLogPage {
  readonly items: readonly AuditLogRow[];
  readonly nextCursor: string | null;
}

/** Every filter is optional and they combine; `occurredFrom` is inclusive and `occurredTo` exclusive. */
export interface AuditLogFilters {
  readonly actorUserId?: string | null;
  readonly outcome?: string | null;
  readonly occurredFrom?: string | null;
  readonly occurredTo?: string | null;
}

/** The producer's code for an export whose filters match more rows than the cap. */
export const AUDIT_EXPORT_TOO_LARGE = "governance.audit-log.export-too-large";

function text(value: unknown): string | null {
  return typeof value === "string" && value.length > 0 ? value : null;
}

export function parseAuditLogPage(body: unknown): AuditLogPage {
  const wire = body as { items?: unknown; nextCursor?: unknown } | null;
  const rows = Array.isArray(wire?.items) ? wire.items : [];
  return {
    items: rows.flatMap((row): AuditLogRow[] => {
      const r = row as Record<string, unknown> | null;
      const id = text(r?.id);
      const occurredAt = text(r?.occurredAt);
      const action = text(r?.action);
      if (!r || !id || !occurredAt || !action) return [];
      return [
        {
          id,
          occurredAt,
          actorUserId: text(r.actorUserId),
          actorType: text(r.actorType) ?? "User",
          action,
          resourceType: text(r.resourceType),
          resourceId: text(r.resourceId),
          severity: text(r.severity) ?? "Info",
          outcome: text(r.outcome) ?? "Succeeded",
        },
      ];
    }),
    nextCursor: text(wire?.nextCursor),
  };
}

/** The query string of the list and export routes: only the filters that are set. */
export function auditLogQuery(
  filters: AuditLogFilters,
  extra: Readonly<Record<string, string>> = {},
): string {
  const query = new URLSearchParams(extra);
  if (filters.actorUserId) query.set("actorUserId", filters.actorUserId);
  if (filters.outcome) query.set("outcome", filters.outcome);
  if (filters.occurredFrom) query.set("occurredFrom", filters.occurredFrom);
  if (filters.occurredTo) query.set("occurredTo", filters.occurredTo);
  const text = query.toString();
  return text.length > 0 ? `?${text}` : "";
}
