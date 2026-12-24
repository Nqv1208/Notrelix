import type { OperationResponse } from "@notrelix/contracts";
import type { WorkReportDto } from "@notrelix/features-workspace/web";
import { readSpaceRows } from "./space-rows";

/** The calls behind the work report page; every call is quiet, the page says what went wrong. */
export interface WorkReportApiClient {
  get<T>(url: string, options?: { skipGlobalErrorToast?: boolean }): Promise<T>;
}

const QUIET = { skipGlobalErrorToast: true } as const;
const root = (workspaceId: string) =>
  `/workspaces/${encodeURIComponent(workspaceId)}`;

type BoardReport = NonNullable<
  OperationResponse<"Analytics.Reports.GetBoardReport">
>;
type WorkspaceReport = NonNullable<
  OperationResponse<"Analytics.Reports.GetWorkspaceReport">
>;
type AutomationReport = NonNullable<
  OperationResponse<"Analytics.Reports.GetAutomationRunReport">
>;
type DocumentsReport = NonNullable<
  OperationResponse<"Analytics.Reports.GetDocumentsActivityReport">
>;
type CollaborationReport = NonNullable<
  OperationResponse<"Analytics.Reports.GetCollaborationActivityReport">
>;
type IntegrationReport = NonNullable<
  OperationResponse<"Analytics.Reports.GetIntegrationSyncReport">
>;

/** Pages created and edited per week, over the pages the caller can read. */
export interface DocumentsActivityReportDto {
  /** The readable pages the report covers; 0 means there is nothing to report on. */
  pageCount: number;
  /** Every week of the period, oldest first; a page counts once a week as edited. */
  perWeek: { weekStart: string; created: number; edited: number }[];
  generatedAt: string | null;
}

/** Comments and mentions per week, over the pages and boards the caller can read: counts only. */
export interface CollaborationActivityReportDto {
  boardCount: number;
  pageCount: number;
  /** Every week of the period, oldest first. */
  perWeek: { weekStart: string; comments: number; mentions: number }[];
  generatedAt: string | null;
}

/** How the syncs of one connection went; the counts are null when its provider keeps none (a calendar), never zero. */
export interface ConnectionSyncDto {
  connectionId: string;
  provider: string;
  syncHealth: string;
  syncs: number | null;
  failures: number | null;
  lastSuccessAt: string | null;
  /** Whole days since the last success; null when no sync ever succeeded. */
  daysSinceLastSuccess: number | null;
}

/** How a workspace's automation did over the last weeks: counts only, no payload or error text. */
export interface AutomationRunReportDto {
  runs: number;
  succeeded: number;
  failed: number;
  cancelled: number;
  /** Failed against succeeded plus failed, whole percent; null when no run finished. */
  failureRatePercent: number | null;
  failuresByCategory: { category: string; runs: number }[];
  generatedAt: string | null;
}

type Report =
  NonNullable<BoardReport["report"]> | NonNullable<WorkspaceReport["report"]>;

function toReport(
  row: Report | undefined,
  generatedAt: string | null,
): WorkReportDto {
  return {
    total: row?.total ?? 0,
    open: row?.open ?? 0,
    done: row?.done ?? 0,
    overdue: row?.overdue ?? 0,
    byStatus: (row?.byStatus ?? []).map((s) => ({
      optionId: s.optionId ?? null,
      name: s.name ?? null,
      color: s.color ?? null,
      category: s.category ?? "None",
      count: s.count ?? 0,
    })),
    byAssignee: (row?.byAssignee ?? []).map((a) => ({
      userId: a.userId ?? null,
      name: a.name ?? null,
      items: a.items ?? 0,
      open: a.open ?? 0,
      overdue: a.overdue ?? 0,
    })),
    completedPerWeek: (row?.completedPerWeek ?? []).map((w) => ({
      weekStart: w.weekStart ?? "",
      completed: w.completed ?? 0,
    })),
    averageCompletionSeconds: row?.averageCompletionSeconds ?? null,
    generatedAt,
  };
}

/** The person the numbers are narrowed to; the server keeps it inside the boards the caller can read. */
const assigneeQuery = (assigneeId: string | null) =>
  assigneeId ? `&assigneeId=${encodeURIComponent(assigneeId)}` : "";

export interface ReportBoardOption {
  readonly id: string;
  readonly title: string;
}

export interface ReportSpaceOption {
  readonly id: string;
  readonly name: string;
}

type BoardRow = { id?: string; title?: string | null; isArchived?: boolean };

export function createWorkReportApi(api: WorkReportApiClient) {
  return {
    /** The work report of one board the caller can read. */
    async board(
      boardId: string,
      weeks: number,
      assigneeId: string | null = null,
    ): Promise<WorkReportDto> {
      const row = await api.get<BoardReport>(
        `/boards/${encodeURIComponent(boardId)}/report?weeks=${weeks}${assigneeQuery(assigneeId)}`,
        QUIET,
      );
      return toReport(row.report, row.generatedAt ?? null);
    },
    /** The work report across the readable boards, optionally narrowed to a department. */
    async workspace(
      workspaceId: string,
      spaceId: string | null,
      weeks: number,
      assigneeId: string | null = null,
    ): Promise<WorkReportDto> {
      const query = `?weeks=${weeks}${
        spaceId ? `&spaceId=${encodeURIComponent(spaceId)}` : ""
      }${assigneeQuery(assigneeId)}`;
      const row = await api.get<WorkspaceReport>(
        `${root(workspaceId)}/work-report${query}`,
        QUIET,
      );
      return toReport(row.report, row.generatedAt ?? null);
    },
    /** The automation run outcomes of the workspace (owner and admin), optionally for one rule. */
    async automationRuns(
      workspaceId: string,
      weeks: number,
      ruleId: string | null = null,
    ): Promise<AutomationRunReportDto> {
      const row = await api.get<AutomationReport>(
        `${root(workspaceId)}/automation-report?weeks=${weeks}${
          ruleId ? `&ruleId=${encodeURIComponent(ruleId)}` : ""
        }`,
        QUIET,
      );
      return {
        runs: row.runs ?? 0,
        succeeded: row.succeeded ?? 0,
        failed: row.failed ?? 0,
        cancelled: row.cancelled ?? 0,
        failureRatePercent: row.failureRatePercent ?? null,
        failuresByCategory: (row.failuresByCategory ?? []).map((c) => ({
          category: c.category ?? "",
          runs: c.runs ?? 0,
        })),
        generatedAt: row.generatedAt ?? null,
      };
    },
    /** The pages created and edited per week, over the pages the caller can read. */
    async documentsActivity(
      workspaceId: string,
      weeks: number,
    ): Promise<DocumentsActivityReportDto> {
      const row = await api.get<DocumentsReport>(
        `${root(workspaceId)}/documents-report?weeks=${weeks}`,
        QUIET,
      );
      return {
        pageCount: row.pageCount ?? 0,
        perWeek: (row.perWeek ?? []).map((w) => ({
          weekStart: w.weekStart ?? "",
          created: w.created ?? 0,
          edited: w.edited ?? 0,
        })),
        generatedAt: row.generatedAt ?? null,
      };
    },
    /** The comments and mentions per week, over the pages and boards the caller can read. */
    async collaborationActivity(
      workspaceId: string,
      weeks: number,
    ): Promise<CollaborationActivityReportDto> {
      const row = await api.get<CollaborationReport>(
        `${root(workspaceId)}/collaboration-report?weeks=${weeks}`,
        QUIET,
      );
      return {
        boardCount: row.boardCount ?? 0,
        pageCount: row.pageCount ?? 0,
        perWeek: (row.perWeek ?? []).map((w) => ({
          weekStart: w.weekStart ?? "",
          comments: w.comments ?? 0,
          mentions: w.mentions ?? 0,
        })),
        generatedAt: row.generatedAt ?? null,
      };
    },
    /** The sync health of the workspace's connections (owner and admin), optionally of one connection. */
    async integrationSync(
      workspaceId: string,
      weeks: number,
      connectionId: string | null = null,
    ): Promise<ConnectionSyncDto[]> {
      const row = await api.get<IntegrationReport>(
        `${root(workspaceId)}/integration-report?weeks=${weeks}${
          connectionId
            ? `&connectionId=${encodeURIComponent(connectionId)}`
            : ""
        }`,
        QUIET,
      );
      return (row.connections ?? []).map((c) => ({
        connectionId: c.connectionId ?? "",
        provider: c.provider ?? "",
        syncHealth: c.syncHealth ?? "",
        syncs: c.syncs ?? null,
        failures: c.failures ?? null,
        lastSuccessAt: c.lastSuccessAt ?? null,
        daysSinceLastSuccess: c.daysSinceLastSuccess ?? null,
      }));
    },
    /** The boards the caller can read, for the board picker. */
    async boards(workspaceId: string): Promise<ReportBoardOption[]> {
      const rows =
        (await api.get<BoardRow[] | null>(
          `${root(workspaceId)}/boards`,
          QUIET,
        )) ?? [];
      return rows
        .filter((b) => b.id && !b.isArchived)
        .map((b) => ({ id: b.id ?? "", title: b.title ?? "" }));
    },
    /** The department spaces, for the admin filter. */
    async departments(workspaceId: string): Promise<ReportSpaceOption[]> {
      const rows = await readSpaceRows(api, workspaceId);
      return rows
        .filter((s) => s.id && !s.isArchived && s.spaceType === "Department")
        .map((s) => ({ id: s.id ?? "", name: s.name ?? "" }));
    },
  };
}
