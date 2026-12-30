import {
  auditLogQuery,
  parseAuditLogPage,
  type AuditLogFilters,
  type AuditLogPage,
} from "../audit-log";
import type { GovernanceApiClient } from "./governance.service";

export interface AuditLogEndpoints {
  readonly list: (workspaceId: string) => string;
  readonly exportCsv: (workspaceId: string) => string;
}

/** The api client of the app also reads a file; the Governance client type does not. */
export interface AuditLogApiClient extends GovernanceApiClient {
  getBlob(url: string, options?: unknown): Promise<Blob>;
}

// The Audit screen shows its own failure states; the global toast would repeat them.
const QUIET = { skipGlobalErrorToast: true } as const;

export const AUDIT_PAGE_SIZE = 50;

export function createAuditLogService(
  api: AuditLogApiClient,
  endpoints: AuditLogEndpoints,
) {
  return {
    async list(
      workspaceId: string,
      filters: AuditLogFilters,
      cursor: string | null,
    ): Promise<AuditLogPage> {
      const query = auditLogQuery(filters, {
        limit: String(AUDIT_PAGE_SIZE),
        ...(cursor ? { cursor } : {}),
      });
      return parseAuditLogPage(
        await api.get<unknown>(`${endpoints.list(workspaceId)}${query}`, QUIET),
      );
    },

    /** The CSV of the rows the filters match (Owner only); a refusal reaches the caller as the api error. */
    exportCsv(workspaceId: string, filters: AuditLogFilters): Promise<Blob> {
      return api.getBlob(
        `${endpoints.exportCsv(workspaceId)}${auditLogQuery(filters)}`,
        QUIET,
      );
    },
  };
}
