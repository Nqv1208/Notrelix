/**
 * Account administration copy, vi and en (UC-ACC-H01, Acc-Admin-* artboards), registered as the
 * `account-admin` catalog. Placeholders: {{account}}, {{count}}, {{actor}}, {{role}}, {{person}},
 * {{workspace}}, {{plan}}.
 */
export const en = {
  title: "Account administration",
  scope: "{{account}} · {{workspaces}} · {{people}}",
  workspaces_one: "{{count}} workspace",
  workspaces_other: "{{count}} workspaces",
  people_one: "{{count}} person",
  people_other: "{{count}} people",
  navLabel: "Account administration sections",
  nav: {
    overview: "Overview",
    workspaces: "Workspaces",
    roles: "Roles and permissions",
    billing: "Plan and billing",
    audit: "Audit log",
  },
  overview: {
    title: "Overview",
    leadOwner:
      "{{account}} has {{workspaces}} sharing roles, the plan and the audit log. You are the Account Owner.",
    leadAdmin:
      "{{account}} has {{workspaces}} sharing roles, the plan and the audit log. You are an Account Admin: only Owners see plan and billing.",
    loading: "Loading the account overview…",
    errorScope: "{{account}} · Account administration",
    errorTitle: "The overview could not load",
    errorBody:
      "The connection dropped. Earlier numbers are no longer shown to avoid confusion; try again for fresh ones.",
    retry: "Try again",
  },
  cards: {
    workspaces: "Workspaces",
    openWorkspaces: "Open the list",
    roles: "Roles and permissions",
    rolesBody:
      "{{builtIn}} built in, {{custom}} custom in use. {{archived}} archived.",
    rolesBodyNoArchived: "{{builtIn}} built in, {{custom}} custom in use.",
    openRoles: "Open roles and permissions",
    billing: "Plan and billing",
    planCustomRoles: "Custom roles are included in this plan.",
    planNoCustomRoles: "Custom roles need a higher plan.",
    planUnknown: "—",
    planUnreadable: "The plan could not be read.",
    openBilling: "Open plan and billing",
    locked: "Locked",
    lockedBody:
      "Only Account Owners see the plan, invoices and usage. Ask an Owner if you need it.",
    audit: "Audit log",
    auditLatest: "Latest event: {{event}}.",
    auditNone: "No events yet.",
    openAudit: "Open the log",
  },
  activity: {
    title: "Recent activity",
    openAudit: "View the audit log",
    empty: "No changes to roles yet.",
    // Sentences: {{actor}} and {{role}} are shown in bold.
    Created: "{{actor}} created the role {{role}}",
    Updated: "{{actor}} changed the role {{role}}",
    Archived: "{{actor}} archived the role {{role}}",
    Assigned: "{{actor}} assigned {{role}} to {{person}} in {{workspace}}",
    Removed: "{{actor}} removed {{role}} from {{person}} in {{workspace}}",
    // The audit card's short form, without the actor.
    short: {
      Created: "created the role {{role}}",
      Updated: "changed the role {{role}}",
      Archived: "archived the role {{role}}",
      Assigned: "assigned {{role}}",
      Removed: "removed {{role}}",
    },
    someone: "Someone",
    aWorkspace: "a workspace",
    aPerson: "a person",
  },
  forbidden: {
    title: "You do not have access to Account administration",
    body: "Only Account Owners and Admins can open it. Ask an Owner to give you a role, then open it again from Settings.",
    home: "Back to Home",
  },
};

export type AccountAdminCopy = typeof en;

export const vi: AccountAdminCopy = {
  title: "Quản trị tài khoản",
  scope: "{{account}} · {{workspaces}} · {{people}}",
  workspaces_one: "{{count}} workspace",
  workspaces_other: "{{count}} workspace",
  people_one: "{{count}} người",
  people_other: "{{count}} người",
  navLabel: "Mục quản trị tài khoản",
  nav: {
    overview: "Tổng quan",
    workspaces: "Workspace",
    roles: "Vai trò và quyền",
    billing: "Gói và thanh toán",
    audit: "Nhật ký kiểm toán",
  },
  overview: {
    title: "Tổng quan",
    leadOwner:
      "{{account}} có {{workspaces}} dùng chung vai trò, gói và nhật ký kiểm toán. Bạn là Chủ sở hữu tài khoản.",
    leadAdmin:
      "{{account}} có {{workspaces}} dùng chung vai trò, gói và nhật ký kiểm toán. Bạn là Quản trị tài khoản: gói và thanh toán chỉ Chủ sở hữu xem được.",
    loading: "Đang tải tổng quan tài khoản…",
    errorScope: "{{account}} · Quản trị tài khoản",
    errorTitle: "Chưa tải được tổng quan",
    errorBody:
      "Mất kết nối. Dữ liệu lần trước không còn hiển thị để tránh nhầm; thử lại để lấy số mới.",
    retry: "Thử lại",
  },
  cards: {
    workspaces: "Workspace",
    openWorkspaces: "Mở danh sách",
    roles: "Vai trò và quyền",
    rolesBody:
      "{{builtIn}} có sẵn, {{custom}} tuỳ chỉnh đang dùng. {{archived}} vai trò đã lưu trữ.",
    rolesBodyNoArchived: "{{builtIn}} có sẵn, {{custom}} tuỳ chỉnh đang dùng.",
    openRoles: "Mở vai trò và quyền",
    billing: "Gói và thanh toán",
    planCustomRoles: "Vai trò tuỳ chỉnh có trong gói này.",
    planNoCustomRoles: "Vai trò tuỳ chỉnh cần gói cao hơn.",
    planUnknown: "—",
    planUnreadable: "Chưa đọc được gói.",
    openBilling: "Mở gói và thanh toán",
    locked: "Đã khoá",
    lockedBody:
      "Chỉ Chủ sở hữu tài khoản xem được gói, hoá đơn và mức dùng. Nhờ một Chủ sở hữu nếu bạn cần.",
    audit: "Nhật ký kiểm toán",
    auditLatest: "Sự kiện gần nhất: {{event}}.",
    auditNone: "Chưa có sự kiện nào.",
    openAudit: "Mở nhật ký",
  },
  activity: {
    title: "Hoạt động gần đây",
    openAudit: "Xem nhật ký kiểm toán",
    empty: "Chưa có thay đổi nào về vai trò.",
    Created: "{{actor}} tạo vai trò {{role}}",
    Updated: "{{actor}} sửa vai trò {{role}}",
    Archived: "{{actor}} lưu trữ vai trò {{role}}",
    Assigned: "{{actor}} gán {{role}} cho {{person}} ở {{workspace}}",
    Removed: "{{actor}} gỡ {{role}} khỏi {{person}} ở {{workspace}}",
    short: {
      Created: "tạo vai trò {{role}}",
      Updated: "sửa vai trò {{role}}",
      Archived: "lưu trữ vai trò {{role}}",
      Assigned: "gán {{role}}",
      Removed: "gỡ {{role}}",
    },
    someone: "Ai đó",
    aWorkspace: "một workspace",
    aPerson: "một người",
  },
  forbidden: {
    title: "Bạn không có quyền vào Quản trị tài khoản",
    body: "Chỉ Chủ sở hữu và Quản trị tài khoản mở được. Nhờ một Chủ sở hữu cấp vai trò cho bạn, rồi mở lại từ Cài đặt.",
    home: "Về Trang chủ",
  },
};

export function accountAdminCopy(locale: "vi" | "en"): AccountAdminCopy {
  return locale === "vi" ? vi : en;
}
