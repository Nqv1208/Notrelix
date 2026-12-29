import type { WorkspaceRulesPanelProps } from "../components/board-settings/board-settings-types";

/**
 * Mockup world of the workspace automation rules in the board settings, for
 * stories and tests only. Deterministic: every date is a literal.
 */
const noop = () => undefined;
const written = () => Promise.resolve({ ok: true } as const);

const GROUPS = [
  { id: "g-todo", name: "Cần làm" },
  { id: "g-done", name: "Hoàn thành" },
];
const STATUSES = [
  { id: "s-open", name: "Đang làm" },
  { id: "s-review", name: "Chờ duyệt" },
];
const PEOPLE = [
  { id: "u-lan", name: "Lan Phạm" },
  { id: "u-minh", name: "Minh Trần" },
];
const FIELDS = [
  { id: "f-note", name: "Ghi chú", type: "text" as const },
  { id: "f-points", name: "Điểm", type: "number" as const },
  { id: "f-handover", name: "Ngày bàn giao", type: "date" as const },
  { id: "f-signed", name: "Đã ký", type: "checkbox" as const },
];

export function workspaceRulesPanel(
  overrides: Partial<WorkspaceRulesPanelProps> = {},
): WorkspaceRulesPanelProps {
  return {
    boardId: "b-1",
    status: "ready",
    rules: [
      {
        id: "r-1",
        name: "Chuyển việc xong cho người duyệt",
        trigger: "ItemMovedToGroup",
        actions: [
          { type: "ChangeStatus", optionId: "s-review" },
          { type: "AssignPerson", userId: "u-lan" },
          {
            type: "NotifyMember",
            userId: "u-lan",
            message: "Có việc cần duyệt",
          },
        ],
        conditions: [{ type: "status", optionId: "s-open" }],
        boardId: "b-1",
        triggerGroupId: "g-done",
        enabled: true,
        disabledReason: null,
        version: 3,
        createdAt: "2026-10-12T03:40:00.000Z",
        changedAt: "2026-10-12T03:40:00.000Z",
        executorUserId: "u-lan",
      },
      {
        id: "r-2",
        name: "Báo khi giao việc",
        trigger: "ItemAssigned",
        actions: [
          {
            type: "SendEmail",
            userId: "u-minh",
            subject: "Việc mới",
            body: "",
          },
        ],
        conditions: [],
        boardId: "b-1",
        triggerGroupId: null,
        enabled: false,
        disabledReason: "Disabled after 5 consecutive failed executions.",
        version: 1,
        createdAt: "2026-10-11T03:40:00.000Z",
        changedAt: null,
      },
    ],
    groups: GROUPS,
    statuses: STATUSES,
    people: PEOPLE,
    fields: FIELDS,
    onReload: noop,
    onCreate: written,
    onUpdate: written,
    onDelete: written,
    onSetEnabled: written,
    onSetRunner: written,
    onCheck: async () => ({ ok: true, items: [] }),
    items: [
      { id: "i-1", name: "Soạn hợp đồng" },
      { id: "i-2", name: "Gửi báo giá" },
    ],
    onTestRun: async () => ({
      ok: true,
      outcome: "would-run",
      problems: [],
      steps: [{ index: 0, type: "ChangeStatus", outcome: "would-run" }],
    }),
    onCancelRun: written,
    onRerunStep: written,
    deleted: {
      status: "ready",
      data: [
        {
          id: "r-gone",
          name: "Nhắc người duyệt",
          trigger: "ItemCreated",
          actions: [{ type: "NotifyMember", userId: "u-lan", message: "" }],
          conditions: [],
          boardId: "b-1",
          triggerGroupId: null,
          enabled: false,
          disabledReason: null,
          version: 2,
          createdAt: "2026-09-01T03:40:00.000Z",
          changedAt: "2026-10-02T03:40:00.000Z",
        },
      ],
    },
    onOpenDeleted: noop,
    onRestore: written,
    openRuleId: null,
    onOpenRuns: noop,
    onReloadRuns: noop,
    runs: { status: "ready", data: [] },
    ...overrides,
  };
}

export const WORKSPACE_RULE_RUNS: WorkspaceRulesPanelProps["runs"] = {
  status: "ready",
  data: [
    {
      id: "x-2",
      status: "failed",
      attempts: 3,
      error: "Action 2 (AssignPerson): Target action business rejection.",
      failureClass: "target_rejected",
      ruleVersion: 2,
      steps: [
        { index: 0, type: "ChangeStatus", status: "succeeded", error: null },
        {
          index: 1,
          type: "AssignPerson",
          status: "failed",
          error: "Target action business rejection.",
        },
        { index: 2, type: "NotifyMember", status: "not-run", error: null },
      ],
      createdAt: "2026-10-12T04:10:00.000Z",
    },
    {
      id: "x-1",
      status: "succeeded",
      attempts: 1,
      error: null,
      failureClass: null,
      ruleVersion: 3,
      steps: [],
      createdAt: "2026-10-12T03:50:00.000Z",
    },
  ],
};

/** Runs that did not run: by their conditions, and by each reason the system keeps. */
const SKIPPED: readonly (readonly [string, string | null])[] = [
  ["x-s5", "automation.rate-limited"],
  ["x-s4", "automation.chain-stopped"],
  ["x-s3", "automation.conditions-unevaluable"],
  ["x-s2", "account.suspended"],
  ["x-s1", null],
];

export const WORKSPACE_RULE_SKIPPED_RUNS: WorkspaceRulesPanelProps["runs"] = {
  status: "ready",
  data: SKIPPED.map(([id, skipReason], index) => ({
    id,
    status: "skipped" as const,
    attempts: 0,
    error: skipReason,
    failureClass: null,
    ruleVersion: 3,
    skipReason,
    steps: [],
    createdAt: `2026-10-12T03:5${index}:00.000Z`,
  })),
};
