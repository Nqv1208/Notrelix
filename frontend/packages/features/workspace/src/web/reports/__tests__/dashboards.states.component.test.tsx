import { describe, expect, it, vi } from "vitest";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";
import {
  REPORTS_FIXTURE_COPY as copy,
  REPORT_LINKS,
  dashboardScenario,
  emptyReport,
  erpReport,
  listScenario,
} from "../../../verification/workspace-reports-fixtures";
import { ReportDashboardSurface } from "../report-dashboard-surface";
import { ReportListSurface } from "../report-list-surface";
import {
  DASHBOARD_CAPABILITIES,
  type ReportDto,
  type ReportListItemDto,
  type ReportWidgetDto,
} from "../reports-models";

const base = erpReport();
const widgetBase = {
  id: "w",
  spec: { id: "w", kind: "OverdueItems", size: "wide" as const },
  size: "wide" as const,
  title: "Bảng quá hạn",
  titleKey: null,
  staleAsOf: null,
};

const row = (over: Partial<ReportListItemDto>): ReportListItemDto => ({
  id: "d",
  name: "Bảng",
  scope: { id: "private", label: "Chỉ mình bạn", tone: "gold" },
  owner: { id: "u", name: "An", tone: "blue" },
  access: "edit",
  mine: true,
  sourceBoardName: null,
  multiSource: false,
  widgetCount: 2,
  sharedWith: [],
  includesViewer: false,
  excludedBoardCount: 0,
  updatedAt: "2026-10-12T03:00:00.000Z",
  ...over,
});

const dash = (over: Partial<ReportDto> = {}): ReportDto => ({
  ...base,
  filters: { board: null, time: null, assignee: null, sources: null },
  summary: null,
  sourceBoard: null,
  excludedBoardCount: 0,
  ...over,
});

const real = DASHBOARD_CAPABILITIES;

describe("dashboard list states", () => {
  it("says it is loading", () => {
    renderPureUi(
      <ReportListSurface
        {...listScenario({ state: { status: "loading" }, capabilities: real })}
      />,
    );
    expect(screen.getByRole("status").textContent).toBe(copy.list.loading);
  });

  it("says it is empty", () => {
    renderPureUi(
      <ReportListSurface
        {...listScenario({
          state: { status: "ready", data: [] },
          capabilities: real,
        })}
      />,
    );
    expect(screen.getByText(copy.list.emptyTitle)).toBeTruthy();
  });

  it("says it failed and retries", () => {
    const onRetry = vi.fn();
    renderPureUi(
      <ReportListSurface
        {...listScenario({
          state: { status: "error" },
          onRetry,
          capabilities: real,
        })}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.list.retry }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  it("says it is forbidden, without a retry", () => {
    renderPureUi(
      <ReportListSurface
        {...listScenario({
          state: { status: "error", reason: "forbidden" },
          capabilities: real,
        })}
      />,
    );
    expect(screen.getByText(copy.dash.forbiddenTitle)).toBeTruthy();
    expect(screen.queryByRole("button", { name: copy.list.retry })).toBeNull();
  });

  it("keeps archived dashboards on their own tab, with their count, and links the work report", () => {
    const onFilter = vi.fn();
    const data = [
      row({ id: "a", name: "Đang dùng" }),
      row({ id: "z", name: "Cũ", archived: true }),
    ];
    const { rerender } = renderPureUi(
      <ReportListSurface
        {...listScenario({
          state: { status: "ready", data },
          capabilities: real,
          onFilter,
          links: {
            ...REPORT_LINKS,
            workReport: { href: "/work", onNavigate: () => undefined },
          },
        })}
      />,
    );
    expect(screen.queryByText("Cũ")).toBeNull();
    const tab = screen.getByRole("button", { name: /Đã lưu trữ/ });
    expect(tab.textContent).toContain("1");
    expect(
      screen.getByRole("link", { name: "Báo cáo công việc" }),
    ).toBeTruthy();
    fireEvent.click(tab);
    expect(onFilter).toHaveBeenCalledWith("archived");
    rerender(
      <ReportListSurface
        {...listScenario({
          state: { status: "ready", data },
          capabilities: real,
          filter: "archived",
        })}
      />,
    );
    expect(screen.getByText("Cũ")).toBeTruthy();
    expect(screen.queryByText("Đang dùng")).toBeNull();
    expect(screen.getByText(copy.dash.archivedNote)).toBeTruthy();
  });

  it("says some boards are hidden on a row, never how many", () => {
    renderPureUi(
      <ReportListSurface
        {...listScenario({
          state: {
            status: "ready",
            data: [row({ someBoardsHidden: true })],
          },
          capabilities: real,
        })}
      />,
    );
    expect(screen.getByText(/một số board bị ẩn/)).toBeTruthy();
  });
});

describe("dashboard states", () => {
  it("shows the kinds the server has, the export and a reload, with no filter bar", () => {
    const flow: ReportWidgetDto = {
      ...widgetBase,
      title: "Hoàn thành so với tạo mới",
      kind: "flow",
      weeks: [{ from: "2026-10-05", completed: 2, created: 3 }],
      max: 3,
    };
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [flow] }),
          capabilities: real,
        })}
      />,
    );
    expect(
      screen.getByRole("heading", { level: 2, name: flow.title! }),
    ).toBeTruthy();
    expect(screen.getByRole("img").getAttribute("aria-label")).toContain(
      "hoàn thành 2, tạo mới 3",
    );
    expect(screen.getByRole("button", { name: "Xuất" })).toBeTruthy();
    for (const name of ["Bộ lọc"])
      expect(screen.queryByRole("button", { name })).toBeNull();
    expect(screen.getByRole("button", { name: "Tải lại" })).toBeTruthy();
  });

  it("names the UTC week start beside the weekly chart", () => {
    const flow: ReportWidgetDto = {
      ...widgetBase,
      title: "Hoàn thành so với tạo mới",
      kind: "flow",
      weeks: [{ from: "2026-10-05", completed: 2, created: 3 }],
      max: 3,
    };
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [flow] }),
          capabilities: real,
        })}
      />,
    );
    expect(screen.getByText(/tuần bắt đầu Thứ Hai 00:00 UTC/)).toBeTruthy();
  });

  it("offers csv alone in the export dialog, chosen from the start, with no promise of a 7-day or Inbox link", () => {
    const job = {
      id: "j",
      format: "csv" as const,
      status: "done" as const,
      startedAt: "2026-10-12T03:41:00.000Z",
      filename: "tong-quan.csv",
      downloadUrl: "blob:x",
      expiresAt: null,
    };
    const { rerender } = renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [] }),
          capabilities: real,
          exportOpen: true,
        })}
      />,
    );
    const dialog = screen.getByRole("dialog", { name: "Xuất báo cáo" });
    expect(within(dialog).queryByRole("radio", { name: /PDF/ })).toBeNull();
    expect(
      within(dialog)
        .getByRole("radio", { name: /CSV/ })
        .getAttribute("aria-checked"),
    ).toBe("true");
    rerender(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [] }),
          capabilities: real,
          exportOpen: true,
          exportJob: job,
        })}
      />,
    );
    expect(dialog.textContent).toContain("xoá sau 24 giờ");
    expect(dialog.textContent).not.toContain("7 ngày");
    expect(dialog.textContent).not.toContain("Hộp thư");
    expect(
      within(dialog).getByRole("link", { name: /Tải xuống tong-quan.csv/ }),
    ).toBeTruthy();
  });

  it("shows a queued export as in progress and lets a failed or expired one be asked for again", () => {
    const job = (status: "queued" | "failed" | "expired") => ({
      id: "d:e",
      format: "csv" as const,
      status,
      startedAt: "2026-10-12T03:41:00.000Z",
      filename: "tong-quan.csv",
      downloadUrl: null,
      expiresAt: null,
    });
    const open = (status: "queued" | "failed" | "expired") =>
      dashboardScenario({
        report: dash({ widgets: [] }),
        capabilities: real,
        exportOpen: true,
        exportJob: job(status),
      });
    const { rerender } = renderPureUi(
      <ReportDashboardSurface {...open("queued")} />,
    );
    const dialog = screen.getByRole("dialog", { name: "Xuất báo cáo" });
    expect(dialog.textContent).toContain(copy.export.generating);
    expect(within(dialog).queryByRole("alert")).toBeNull();

    rerender(<ReportDashboardSurface {...open("failed")} />);
    expect(within(dialog).getByRole("alert").textContent).toBe(
      copy.export.failed,
    );
    expect(
      within(dialog).getByRole("button", { name: copy.export.start }),
    ).toBeTruthy();

    rerender(<ReportDashboardSurface {...open("expired")} />);
    expect(within(dialog).getByRole("alert").textContent).toBe(
      copy.export.expired,
    );
    expect(
      within(dialog).getByRole("button", { name: copy.export.start }),
    ).toBeTruthy();
  });

  it("draws no figure for a widget whose boards the viewer may not read", () => {
    const none: ReportWidgetDto = {
      ...widgetBase,
      kind: "unavailable",
      someBoardsHidden: true,
    };
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [none], someBoardsHidden: true }),
          capabilities: real,
        })}
      />,
    );
    expect(screen.getAllByText(copy.widget.unavailable).length).toBeGreaterThan(
      0,
    );
    expect(screen.getByText(copy.dash.hiddenPage).textContent).not.toMatch(
      /\d/,
    );
  });

  it("says a source that could not be read is unavailable, in words that are not a zero and not the denied text", () => {
    const failed: ReportWidgetDto = {
      ...widgetBase,
      kind: "unavailable",
      reason: "failed",
    };
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [failed] }),
          capabilities: real,
        })}
      />,
    );
    expect(screen.getAllByText(copy.widget.unavailableFailed).length).toBe(1);
    expect(screen.queryByText(copy.widget.unavailable)).toBeNull();
  });

  it("shows the Metric version beside a figure and says an older one is not comparable with a newer release", () => {
    const widget = (
      id: string,
      definition: ReportWidgetDto["definition"],
    ): ReportWidgetDto => ({
      ...widgetBase,
      id,
      kind: "unavailable",
      definition,
    });
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({
            widgets: [
              widget("a", { version: 2, latestVersion: 2 }),
              widget("b", { version: 1, latestVersion: 2 }),
            ],
          }),
          capabilities: real,
        })}
      />,
    );
    expect(
      screen.getByText(copy.widget.metricVersion.replace("{{version}}", "2")),
    ).toBeTruthy();
    expect(
      screen.getByText(
        copy.widget.metricOlder
          .replace("{{version}}", "1")
          .replace("{{latest}}", "2"),
      ),
    ).toBeTruthy();
  });

  it("draws an archived dashboard read only, with restore for its owner", async () => {
    const onRestore = vi.fn(() => Promise.resolve(true));
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ archived: true, widgets: [] }),
          capabilities: real,
          onRestore,
        })}
      />,
    );
    expect(screen.getByText(copy.dash.archivedBanner)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Sửa" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: copy.dash.restore }));
    await waitFor(() => expect(onRestore).toHaveBeenCalledTimes(1));
  });

  it("archives after a confirmation", async () => {
    const onArchive = vi.fn(() => Promise.resolve(true));
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [] }),
          capabilities: real,
          onArchive,
        })}
      />,
    );
    fireEvent.keyDown(screen.getByRole("button", { name: copy.page.more }), {
      key: "Enter",
    });
    fireEvent.click(screen.getByRole("menuitem", { name: copy.dash.archive }));
    fireEvent.click(
      screen.getByRole("button", { name: copy.dash.archiveConfirm }),
    );
    await waitFor(() => expect(onArchive).toHaveBeenCalledTimes(1));
  });

  it("adds a widget of one of the four kinds with the config contract", async () => {
    const onAddWidget = vi.fn((spec) =>
      Promise.resolve({ ...widgetBase, spec } as ReportWidgetDto),
    );
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [] }),
          capabilities: real,
          editing: true,
          addOpen: true,
          widgetOptions: {
            status: "ready",
            data: {
              boards: [{ id: "b1", name: "ERP", dimensions: [] }],
              spaces: [{ id: "s1", name: "Kế toán" }],
              metrics: [],
              filters: [],
            },
          },
          onAddWidget,
        })}
      />,
    );
    const dialog = screen.getByRole("dialog", { name: copy.dash.add.title });
    expect(within(dialog).getAllByRole("radio")).toHaveLength(4);
    fireEvent.click(
      within(dialog).getByRole("radio", { name: /Việc quá hạn/ }),
    );
    fireEvent.click(within(dialog).getByRole("checkbox", { name: "ERP" }));
    fireEvent.click(
      within(dialog).getByRole("button", { name: copy.dash.add.submit }),
    );
    await waitFor(() => expect(onAddWidget).toHaveBeenCalledTimes(1));
    expect(onAddWidget).toHaveBeenCalledWith(
      expect.objectContaining({
        kind: "OverdueItems",
        title: "Việc quá hạn",
        config: { scope: { boardIds: ["b1"] }, weeks: 8 },
      }),
    );
  });

  it("refuses an unnamed widget", () => {
    const onAddWidget = vi.fn();
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [] }),
          capabilities: real,
          editing: true,
          addOpen: true,
          onAddWidget,
        })}
      />,
    );
    fireEvent.change(screen.getByLabelText(copy.dash.add.name), {
      target: { value: " " },
    });
    fireEvent.click(screen.getByRole("button", { name: copy.dash.add.submit }));
    expect(screen.getByRole("alert").textContent).toBe(
      copy.dash.add.nameRequired,
    );
    expect(onAddWidget).not.toHaveBeenCalled();
  });

  it("offers the Workspace level only to a manager and says why when it cannot", () => {
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: dash({ widgets: [] }),
          capabilities: real,
          sharing: {
            status: "ready",
            data: {
              targets: [
                { id: "w", label: "Mọi người trong Acme", tone: "blue" },
              ],
              selected: [],
              canEdit: false,
              needsManager: true,
            },
          },
        })}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.page.share }));
    const dialog = screen.getByRole("dialog");
    expect(within(dialog).getByRole("checkbox").hasAttribute("disabled")).toBe(
      true,
    );
    expect(within(dialog).getByText(copy.dash.share.needsManager)).toBeTruthy();
  });

  it("starts an empty dashboard from a layout of its four kinds, or from one widget at a time", async () => {
    const onApplyLayout = vi.fn(() => Promise.resolve(true));
    const onOpenAdd = vi.fn();
    renderPureUi(
      <ReportDashboardSurface
        {...dashboardScenario({
          report: emptyReport(),
          capabilities: real,
          onApplyLayout,
          onOpenAdd,
        })}
      />,
    );
    expect(screen.getByText(copy.dash.startTitle)).toBeTruthy();
    expect(screen.getByText(copy.dash.layouts.team.body)).toBeTruthy();
    expect(screen.queryByText(copy.start.layouts.project.body)).toBeNull();
    fireEvent.click(
      screen.getAllByRole("button", { name: copy.start.use })[1]!,
    );
    await vi.waitFor(() => expect(onApplyLayout).toHaveBeenCalledWith("team"));
    fireEvent.click(
      screen.getAllByRole("button", { name: copy.dash.add.title }).at(-1)!,
    );
    expect(onOpenAdd).toHaveBeenCalled();
  });
});
