/**
 * Workspace audit log copy (UC-GOV-H02, H03), vi and en.
 * Registered as the `workspace-audit` catalog.
 */
export const en = {
  title: "Audit log",
  description:
    "Who did what in {{workspace}}, newest first. Rows cannot be edited or deleted and are kept for 365 days.",
  loading: "Loading the audit log",
  error: "The audit log couldn't load. Nothing was changed.",
  retry: "Try again",
  forbidden: {
    title: "Only workspace Owners and Admins can read the audit log",
    text: "Ask an Owner or Admin of this workspace if you need to see what happened.",
  },
  filters: {
    label: "Filter the audit log",
    actor: "Person",
    anyone: "Anyone",
    outcome: "Result",
    outcomes: { all: "All results", Succeeded: "Done", Denied: "Denied" },
    period: "Period",
    periods: {
      all: "All time",
      "7d": "Last 7 days",
      "30d": "Last 30 days",
      "90d": "Last 90 days",
    },
    clear: "Clear filters",
  },
  table: {
    label: "Audit log of {{workspace}}",
    head: {
      time: "When",
      actor: "Who",
      action: "What",
      target: "About",
      outcome: "Result",
    },
    system: "Notrelix (automatic)",
    unknownActor: "Former member",
    outcome: { succeeded: "Done", denied: "Denied" },
    count_one: "{{count}} row",
    count_other: "{{count}} rows",
  },
  empty: {
    title: "No activity recorded yet",
    text: "Changes to members, roles, sharing and tokens appear here as they happen.",
  },
  noMatch: {
    title: "No rows match these filters",
    text: "Widen the period or clear a filter.",
  },
  rule: {
    target: "Automation rule",
    actions: {
      AutomationRuleCreated: "Rule created",
      AutomationRuleEdited: "Rule edited",
      AutomationRuleRunnerChanged: "Rule runner changed",
      AutomationRuleEnabled: "Rule enabled",
      AutomationRuleDisabled: "Rule disabled",
      AutomationRuleRemoved: "Rule removed",
      AutomationRuleRestored: "Rule restored",
    } as Readonly<Record<string, string>>,
    renamed: "{{previous}} → {{name}}",
  },
  more: "Show more",
  moreLoading: "Loading more…",
  moreFailed: "More rows couldn't load.",
  export: {
    action: "Export CSV",
    pending: "Preparing the file…",
    ownerOnly: "Only the workspace Owner can export",
    note: "An export has at most 10,000 rows from the last 365 days, and is itself recorded in this log.",
    failed: "The export failed. Nothing was downloaded.",
    tooLarge:
      "More than 10,000 rows match. Narrow the person, result or period, then export again.",
    forbidden: "Only the workspace Owner can export the audit log.",
  },
};

export const vi: typeof en = {
  title: "Nhật ký hoạt động",
  description:
    "Ai đã làm gì trong {{workspace}}, mới nhất ở trên. Không sửa hay xoá được dòng nào và nhật ký giữ 365 ngày.",
  loading: "Đang tải nhật ký hoạt động",
  error: "Không tải được nhật ký hoạt động. Chưa có gì thay đổi.",
  retry: "Thử lại",
  forbidden: {
    title: "Chỉ chủ sở hữu và quản trị workspace đọc được nhật ký",
    text: "Hãy hỏi chủ sở hữu hoặc quản trị của workspace nếu bạn cần xem điều gì đã xảy ra.",
  },
  filters: {
    label: "Lọc nhật ký hoạt động",
    actor: "Người thực hiện",
    anyone: "Tất cả mọi người",
    outcome: "Kết quả",
    outcomes: { all: "Mọi kết quả", Succeeded: "Đã làm", Denied: "Bị từ chối" },
    period: "Khoảng thời gian",
    periods: {
      all: "Toàn bộ",
      "7d": "7 ngày qua",
      "30d": "30 ngày qua",
      "90d": "90 ngày qua",
    },
    clear: "Bỏ lọc",
  },
  table: {
    label: "Nhật ký hoạt động của {{workspace}}",
    head: {
      time: "Lúc",
      actor: "Ai",
      action: "Việc gì",
      target: "Liên quan đến",
      outcome: "Kết quả",
    },
    system: "Notrelix (tự động)",
    unknownActor: "Thành viên cũ",
    outcome: { succeeded: "Đã làm", denied: "Bị từ chối" },
    count_one: "{{count}} dòng",
    count_other: "{{count}} dòng",
  },
  empty: {
    title: "Chưa ghi nhận hoạt động nào",
    text: "Thay đổi về thành viên, vai trò, chia sẻ và token sẽ hiện ở đây ngay khi xảy ra.",
  },
  noMatch: {
    title: "Không có dòng nào khớp bộ lọc",
    text: "Mở rộng khoảng thời gian hoặc bỏ một bộ lọc.",
  },
  rule: {
    target: "Quy tắc tự động",
    actions: {
      AutomationRuleCreated: "Đã tạo quy tắc",
      AutomationRuleEdited: "Đã sửa quy tắc",
      AutomationRuleRunnerChanged: "Đã đổi người chạy quy tắc",
      AutomationRuleEnabled: "Đã bật quy tắc",
      AutomationRuleDisabled: "Đã tắt quy tắc",
      AutomationRuleRemoved: "Đã xoá quy tắc",
      AutomationRuleRestored: "Đã khôi phục quy tắc",
    },
    renamed: "{{previous}} → {{name}}",
  },
  more: "Xem thêm",
  moreLoading: "Đang tải thêm…",
  moreFailed: "Không tải thêm được.",
  export: {
    action: "Xuất CSV",
    pending: "Đang tạo tệp…",
    ownerOnly: "Chỉ chủ sở hữu workspace xuất được",
    note: "Một lần xuất có tối đa 10.000 dòng trong 365 ngày gần nhất và bản thân việc xuất cũng được ghi vào nhật ký.",
    failed: "Xuất không thành công. Chưa tải gì xuống.",
    tooLarge:
      "Có hơn 10.000 dòng khớp. Thu hẹp người thực hiện, kết quả hoặc khoảng thời gian rồi xuất lại.",
    forbidden: "Chỉ chủ sở hữu workspace xuất được nhật ký hoạt động.",
  },
};

export type WorkspaceAuditCopy = typeof en;

export function workspaceAuditCopy(locale: "vi" | "en"): WorkspaceAuditCopy {
  return locale === "en" ? en : vi;
}
