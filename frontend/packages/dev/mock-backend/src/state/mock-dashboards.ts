import { mockIds } from "./mock-ids";

/**
 * The dashboards the Reports pages list and open (`Analytics.Dashboards.*`): what the real producer
 * stores of a dashboard and its widgets. Figures are never stored; the handlers count them for the
 * viewer every time a dashboard is read.
 */
export type MockDashboardVisibility = "Private" | "Workspace";
export type MockDashboardStatus = "Active" | "Archived";
export const WIDGET_TYPES = [
  "ItemsByStatus",
  "CompletedVsCreated",
  "OpenItemsPerAssignee",
  "OverdueItems",
] as const;
export type MockWidgetType = (typeof WIDGET_TYPES)[number];

export interface MockWidgetConfig {
  scope: { boardIds?: string[]; spaceIds?: string[] };
  weeks: number;
  /** The released Metric version the widget shows; schema 1 rows have none and read as 1. */
  metricVersion?: number;
}

export interface MockDashboardWidget {
  id: string;
  title: string;
  type: MockWidgetType;
  config: MockWidgetConfig;
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface MockDashboard {
  id: string;
  workspaceId: string;
  name: string;
  visibility: MockDashboardVisibility;
  status: MockDashboardStatus;
  ownerUserId: string;
  version: number;
  createdAt: string;
  updatedAt: string | null;
  widgets: MockDashboardWidget[];
}

/** A board the viewer may not read: a widget that names it says "some boards hidden". */
export const HIDDEN_BOARD_ID = "mock-board-hidden-finance";

export const DASHBOARD_IDS = {
  erp: "mock-dashboard-erp",
  team: "mock-dashboard-team",
  mine: "mock-dashboard-mine",
  old: "mock-dashboard-old",
} as const;

const WORKSPACE = mockIds.workspaces.primary;

function seedRows(): MockDashboard[] {
  const erp = mockIds.boards.erp;
  const widget = (
    id: string,
    title: string,
    type: MockWidgetType,
    config: MockWidgetConfig,
    place: [number, number, number, number],
  ): MockDashboardWidget => ({
    id,
    title,
    type,
    config,
    x: place[0],
    y: place[1],
    w: place[2],
    h: place[3],
  });
  const erpScope = (weeks: number): MockWidgetConfig => ({
    scope: { boardIds: [erp] },
    weeks,
  });
  return [
    {
      id: DASHBOARD_IDS.erp,
      workspaceId: WORKSPACE,
      name: "Tổng quan triển khai ERP Q4",
      visibility: "Workspace",
      status: "Active",
      ownerUserId: mockIds.users.owner,
      version: 4,
      createdAt: "2026-10-06T04:00:00.000Z",
      updatedAt: "2026-10-12T03:38:00.000Z",
      widgets: [
        widget(
          "mock-dwidget-flow",
          "Hoàn thành so với tạo mới",
          "CompletedVsCreated",
          erpScope(8),
          [0, 0, 8, 4],
        ),
        widget(
          "mock-dwidget-status",
          "Việc theo trạng thái",
          "ItemsByStatus",
          erpScope(8),
          [0, 4, 4, 3],
        ),
        widget(
          "mock-dwidget-late",
          "Việc quá hạn",
          "OverdueItems",
          { scope: {}, weeks: 8 },
          [0, 7, 8, 5],
        ),
        widget(
          "mock-dwidget-people",
          "Việc đang mở theo người",
          "OpenItemsPerAssignee",
          erpScope(8),
          [8, 0, 4, 5],
        ),
      ],
    },
    {
      id: DASHBOARD_IDS.team,
      workspaceId: WORKSPACE,
      name: "Báo cáo tuần Ban giám đốc",
      visibility: "Workspace",
      status: "Active",
      ownerUserId: mockIds.users.admin,
      version: 2,
      createdAt: "2026-10-07T04:00:00.000Z",
      updatedAt: "2026-10-09T09:00:00.000Z",
      widgets: [
        // Names a board the viewer may not read next to one they may: said, never counted.
        widget(
          "mock-dwidget-mixed",
          "Việc theo trạng thái",
          "ItemsByStatus",
          { scope: { boardIds: [erp, HIDDEN_BOARD_ID] }, weeks: 8 },
          [0, 0, 8, 3],
        ),
        // Names only a board the viewer may not read: no figure, never a zero.
        widget(
          "mock-dwidget-none",
          "Việc đang mở theo người",
          "OpenItemsPerAssignee",
          { scope: { boardIds: [HIDDEN_BOARD_ID] }, weeks: 4 },
          [8, 0, 4, 5],
        ),
      ],
    },
    {
      id: DASHBOARD_IDS.mine,
      workspaceId: WORKSPACE,
      name: "Bảng nháp của tôi",
      visibility: "Private",
      status: "Active",
      ownerUserId: mockIds.users.owner,
      version: 1,
      createdAt: "2026-10-12T02:00:00.000Z",
      updatedAt: null,
      widgets: [],
    },
    {
      id: DASHBOARD_IDS.old,
      workspaceId: WORKSPACE,
      name: "Báo cáo quý 3",
      visibility: "Private",
      status: "Archived",
      ownerUserId: mockIds.users.owner,
      version: 3,
      createdAt: "2026-07-01T04:00:00.000Z",
      updatedAt: "2026-10-01T04:00:00.000Z",
      widgets: [
        widget(
          "mock-dwidget-old",
          "Việc theo trạng thái",
          "ItemsByStatus",
          erpScope(12),
          [0, 0, 4, 3],
        ),
      ],
    },
  ];
}

export class MockDashboards {
  private rows = new Map<string, MockDashboard>();
  private sequence = 0;
  private seeded = false;

  reset(): void {
    this.rows.clear();
    this.sequence = 0;
    this.seeded = false;
  }

  private seed(): void {
    if (this.seeded) return;
    this.seeded = true;
    for (const row of seedRows()) this.rows.set(row.id, row);
  }

  nextId(prefix: string): string {
    this.sequence += 1;
    return `${prefix}-${this.sequence}`;
  }

  list(workspaceId: string): MockDashboard[] {
    this.seed();
    return [...this.rows.values()].filter(
      (row) => row.workspaceId === workspaceId,
    );
  }

  get(id: string): MockDashboard | undefined {
    this.seed();
    return this.rows.get(id);
  }

  put(row: MockDashboard): void {
    this.seed();
    this.rows.set(row.id, row);
  }

  remove(id: string): void {
    this.seed();
    this.rows.delete(id);
  }
}
