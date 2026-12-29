import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

const state = vi.hoisted(() => ({
  reports: false,
  search: {} as Record<string, unknown>,
  connection: "connected",
}));

vi.mock("@/config/backend-capabilities", () => ({
  backendCapabilities: {
    get reports() {
      return state.reports;
    },
  },
}));
vi.mock("@tanstack/react-router", () => ({
  useSearch: () => state.search,
}));
vi.mock("../realtime/use-realtime-connection", () => ({
  useRealtimeConnection: () => ({
    state: state.connection,
    lostAt: null,
    reconnect: () => undefined,
  }),
}));
vi.mock("@notrelix/i18n", async (original) => ({
  ...(await original()),
  useLocale: () => ({ locale: "en" }),
}));
vi.mock("../routes/workspaces/$workspaceId/reports/work-report-page", () => ({
  WorkReportPage: () => <p>work report</p>,
}));
vi.mock("../routes/workspaces/$workspaceId/reports/report-list-page", () => ({
  ReportListPage: () => <p>report list</p>,
}));
vi.mock("../routes/workspaces/$workspaceId/reports/report-page", () => ({
  ReportPage: ({ reportId }: { reportId: string }) => <p>report {reportId}</p>,
}));

import { ReportsPage } from "../routes/workspaces/$workspaceId/reports";

let root: Root | undefined;
let host: HTMLElement | undefined;

beforeEach(() => {
  state.reports = false;
  state.search = {};
  state.connection = "connected";
});

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = undefined;
  host = undefined;
});

function mount(): string {
  host = document.createElement("div");
  document.body.appendChild(host);
  root = createRoot(host);
  act(() => root?.render(<ReportsPage />));
  return host.textContent ?? "";
}

describe("The Reports page on each backend", () => {
  it("shows the dashboard list on the real backend, one dashboard for the address of one, and the work report only when asked for it", () => {
    state.reports = true;
    expect(mount()).toBe("report list");
    act(() => root?.unmount());
    host?.remove();

    state.search = { report: "r1" };
    expect(mount()).toBe("report r1");
    act(() => root?.unmount());
    host?.remove();

    state.search = { view: "work" };
    expect(mount()).toBe("work report");
  });

  it("falls back to the work report while a backend has no producer for dashboards", () => {
    state.reports = false;
    expect(mount()).toBe("work report");
    act(() => root?.unmount());
    host?.remove();

    state.search = { report: "r1" };
    expect(mount()).toBe("work report");
  });

  it("says so while the live connection is coming back, and nothing while it is up", () => {
    state.reports = true;
    expect(mount()).toBe("report list");
    act(() => root?.unmount());
    host?.remove();

    state.connection = "reconnecting";
    expect(mount()).toBe("report listReconnecting…");
  });
});
