import { useMemo, useRef } from "react";
import { useNavigate } from "@tanstack/react-router";
import { workspaceQueryKey } from "@notrelix/query";
import { useAppRuntime } from "@notrelix/runtime-web";
import {
  DASHBOARD_CAPABILITIES,
  formatCopy,
  useReportsCopy,
  type ReportCapabilities,
  type ReportLinks,
} from "@notrelix/features-workspace/web";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";
import { destinationHref } from "@/shell/workspace/workspace-destinations";
import { createDashboardsApi, type DashboardsApi } from "./dashboards-api";
import type { ReportsApiClient } from "./reports-api";

/** What the pages call: the dashboards of the backend (the mock backend serves the same routes). */
export type ReportsPageApi = DashboardsApi;

/** What the screens offer: dashboards have no filter bar and no export yet; they reload, drill down and start from layouts. */
export function useReportCapabilities(): ReportCapabilities {
  return DASHBOARD_CAPABILITIES;
}

export function useReportsApi(): ReportsPageApi {
  const { api: runtimeClient } = useAppRuntime();
  const { workspaceId, workspace } = useWorkspaceContext();
  const copy = useReportsCopy();
  const viewer = useWorkspaceViewer(workspaceId);
  // Owner and Admin, less what a custom role removed. The server decides; this only shapes the dialog.
  const manager =
    (viewer.role === "owner" || viewer.role === "admin") &&
    viewer.can("ManageDashboards");
  const managerRef = useRef(manager);
  managerRef.current = manager;
  const workspaceName = workspace?.name ?? "";
  return useMemo(() => {
    const client = runtimeClient.api as unknown as ReportsApiClient;
    return createDashboardsApi(client, {
      workspaceName,
      privateLabel: copy.dash.scopePrivate,
      untitled: copy.list.unnamed,
      kindTitle: (kind) => copy.dash.kinds[kind],
      shareTarget: formatCopy(copy.dash.share.target, {
        workspace: workspaceName,
      }),
      canShareWithWorkspace: () => managerRef.current,
    });
  }, [runtimeClient, workspaceName, copy]);
}

/** Workspace-scoped query keys of the Reports pages. */
export const reportsKeys = {
  all: (workspaceId: string) => workspaceQueryKey(workspaceId, "reports"),
  list: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "reports", "list"),
  report: (workspaceId: string, reportId: string, assigneeId: string | null) =>
    workspaceQueryKey(workspaceId, "reports", "report", reportId, {
      assigneeId,
    }),
  reportAll: (workspaceId: string, reportId: string) =>
    workspaceQueryKey(workspaceId, "reports", "report", reportId),
  drill: (workspaceId: string, reportId: string, key: string) =>
    workspaceQueryKey(workspaceId, "reports", "drill", reportId, key),
  sharing: (workspaceId: string, reportId: string) =>
    workspaceQueryKey(workspaceId, "reports", "sharing", reportId),
  options: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "reports", "widget-options"),
  exportJob: (workspaceId: string, jobId: string) =>
    workspaceQueryKey(workspaceId, "reports", "export", jobId),
} as const;

/** Where the pages of a report and what it counts live. */
export function useReportLinks(): ReportLinks {
  const { workspaceId } = useWorkspaceContext();
  const navigate = useNavigate();
  return useMemo(() => {
    const base = `/workspaces/${encodeURIComponent(workspaceId)}/reports`;
    return {
      list: {
        href: base,
        onNavigate: () =>
          void navigate({
            to: "/workspaces/$workspaceId/reports",
            params: { workspaceId },
          } as never),
      },
      workReport: {
        href: `${base}?view=work`,
        onNavigate: () =>
          void navigate({
            to: "/workspaces/$workspaceId/reports",
            params: { workspaceId },
            search: { view: "work" },
          } as never),
      },
      report: (reportId) => ({
        href: `${base}?report=${encodeURIComponent(reportId)}`,
        onNavigate: () =>
          void navigate({
            to: "/workspaces/$workspaceId/reports",
            params: { workspaceId },
            search: { report: reportId },
          } as never),
      }),
      board: (boardId) => {
        const destination = {
          section: "board",
          boardId,
          view: "table",
        } as const;
        return {
          href: destinationHref(workspaceId, destination),
          onNavigate: () =>
            void navigate({
              to: "/workspaces/$workspaceId/boards/$boardId",
              params: { workspaceId, boardId },
              search: { view: "table" },
            } as never),
        };
      },
      item: (boardId, itemId) => {
        const destination = {
          section: "board",
          boardId,
          item: itemId,
        } as const;
        return {
          href: destinationHref(workspaceId, destination),
          onNavigate: () =>
            void navigate({
              to: "/workspaces/$workspaceId/boards/$boardId",
              params: { workspaceId, boardId },
              search: { item: itemId },
            } as never),
        };
      },
    };
  }, [navigate, workspaceId]);
}
