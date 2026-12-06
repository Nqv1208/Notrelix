import { useSearch } from "@tanstack/react-router";
import { backendCapabilities } from "@/config/backend-capabilities";
import type { ReportsSearch } from "../../../router/schemas/reports-search-schema";
import { ReportListPage } from "./reports/report-list-page";
import { ReportPage } from "./reports/report-page";
import { WorkReportPage } from "./reports/work-report-page";

const ROUTE = "/workspaces/$workspaceId/reports";

/**
 * Reports (Final-Reports): the dashboards a person sees, or one when the
 * address names it. Both live at one path so the sidebar's "Báo cáo" stays
 * current while one is open. The read-only work report is at `?view=work`.
 */
export function ReportsPage() {
  const search: ReportsSearch = useSearch({ from: ROUTE });
  // `view=work` opens the read-only work report; otherwise the dashboards, on either backend.
  return backendCapabilities.reports && search.view !== "work" ? (
    <AvailableReportsPage />
  ) : (
    <WorkReportPage />
  );
}

function AvailableReportsPage() {
  const search: ReportsSearch = useSearch({ from: ROUTE });
  return search.report ? (
    <ReportPage key={search.report} reportId={search.report} />
  ) : (
    <ReportListPage />
  );
}
