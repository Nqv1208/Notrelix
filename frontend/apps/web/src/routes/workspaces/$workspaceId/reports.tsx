import { useLocale } from "@notrelix/i18n";
import { useSearch } from "@tanstack/react-router";
import {
  BoardConnectionNotice,
  useBoardHeaderCopy,
} from "@notrelix/work-management-web";
import { backendCapabilities } from "@/config/backend-capabilities";
import { useRealtimeConnection } from "../../../realtime/use-realtime-connection";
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
  // The figures have no live notice of their own: they are read again after a gap or a reconnect
  // (handleWorkspaceRecovery), so while the connection is down the page says they may be old.
  const connection = useRealtimeConnection();
  const copy = useBoardHeaderCopy();
  const { locale } = useLocale();
  return (
    <>
      {/* `view=work` opens the read-only work report; otherwise the dashboards, on either backend. */}
      {backendCapabilities.reports && search.view !== "work" ? (
        <AvailableReportsPage />
      ) : (
        <WorkReportPage />
      )}
      <BoardConnectionNotice
        state={connection.state}
        lostAt={connection.lostAt}
        copy={copy}
        locale={locale}
        onReconnect={connection.reconnect}
      />
    </>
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
