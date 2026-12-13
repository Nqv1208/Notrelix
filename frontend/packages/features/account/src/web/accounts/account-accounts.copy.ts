/**
 * Copy of the "Your accounts" page of the account (Acc-List), vi and en, registered as the
 * `account-accounts` catalog (`account-accounts.catalog.ts`). Placeholders use `{{name}}`.
 */
export const en = {
  title: "Your accounts",
  description:
    "Each account has its own people, plan and administration. Pick an account to open or administer it.",
  loading: "Loading your accounts…",
  loadError: "We couldn't load your accounts.",
  retry: "Try again",
  empty: "You are not a member of any account yet.",
  columnAccount: "Account",
  columnRole: "Role",
  columnPlan: "Plan",
  statusLabels: {
    Suspended: "Suspended",
    Closed: "Closed",
  },
  loadMore: "Load more",
  open: "Open",
  /** The Account in use cannot be opened again. */
  openActive: "In use",
  openLost: "You can no longer open {{name}}. The list is up to date.",
  openUnavailable: "We couldn't open {{name}}. Try again.",
  roles: {
    Owner: "Owner",
    Admin: "Admin",
    Member: "Member",
    BillingAdmin: "Billing admin",
    SecurityAdmin: "Security admin",
  },
};

export type AccountAccountsCopy = typeof en;

export const vi: AccountAccountsCopy = {
  title: "Tài khoản của tôi",
  description:
    "Mỗi tài khoản có thành viên, gói và quản trị riêng. Chọn tài khoản để mở hoặc quản trị.",
  loading: "Đang tải các tài khoản của bạn…",
  loadError: "Không tải được các tài khoản của bạn.",
  retry: "Thử lại",
  empty: "Bạn chưa là thành viên của tài khoản nào.",
  columnAccount: "Tài khoản",
  columnRole: "Vai trò",
  columnPlan: "Gói",
  statusLabels: {
    Suspended: "Đã tạm khoá",
    Closed: "Đã đóng",
  },
  loadMore: "Tải thêm",
  open: "Mở",
  openActive: "Đang dùng",
  openLost: "Bạn không còn mở được {{name}}. Danh sách đã được cập nhật.",
  openUnavailable: "Chưa mở được {{name}}. Bạn thử lại nhé.",
  roles: {
    Owner: "Chủ sở hữu",
    Admin: "Quản trị viên",
    Member: "Thành viên",
    BillingAdmin: "Quản trị thanh toán",
    SecurityAdmin: "Quản trị bảo mật",
  },
};

export function accountAccountsCopy(locale: "vi" | "en"): AccountAccountsCopy {
  return locale === "vi" ? vi : en;
}
