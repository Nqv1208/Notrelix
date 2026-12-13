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
  create: {
    open: "Create team account",
    title: "Create team account",
    nameLabel: "Account name",
    namePlaceholder: "For example: An Phat Company",
    slugLabel: "Address",
    slugPrefix: "notrelix.app/",
    slugHint:
      "Used in the address and cannot be changed later. You can rename the account at any time.",
    owner:
      "You will be the owner of the new account. Its plan, people and billing are kept apart from your other accounts.",
    cancel: "Cancel",
    submit: "Create account",
    submitting: "Creating…",
    nameRequired: "Enter an account name.",
    slugInvalid:
      "Use 3 to 63 lowercase letters, digits and single hyphens, or leave it empty.",
    slugTaken: "That address is already taken. Choose another.",
    limit: "You already own 10 accounts, the most one person may own.",
    denied: "Confirm your sign-in email before you create an account.",
    failed: "We couldn't create the account. Try again.",
    created: "Account {{name}} created.",
  },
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
  create: {
    open: "Tạo tài khoản nhóm",
    title: "Tạo tài khoản nhóm",
    nameLabel: "Tên tài khoản",
    namePlaceholder: "Ví dụ: Công ty An Phát",
    slugLabel: "Mã định danh",
    slugPrefix: "notrelix.app/",
    slugHint:
      "Dùng trong địa chỉ và không đổi được sau này. Có thể đổi tên hiển thị bất cứ lúc nào.",
    owner:
      "Bạn sẽ là Chủ sở hữu tài khoản mới. Gói, thành viên và thanh toán tách riêng với các tài khoản khác của bạn.",
    cancel: "Huỷ",
    submit: "Tạo tài khoản",
    submitting: "Đang tạo…",
    nameRequired: "Nhập tên tài khoản.",
    slugInvalid:
      "Dùng 3 đến 63 chữ thường, chữ số và dấu gạch ngang đơn, hoặc để trống.",
    slugTaken: "Mã định danh này đã có người dùng. Hãy chọn mã khác.",
    limit: "Bạn đã sở hữu 10 tài khoản, mức tối đa cho một người.",
    denied: "Hãy xác nhận email đăng nhập trước khi tạo tài khoản.",
    failed: "Không tạo được tài khoản. Hãy thử lại.",
    created: "Đã tạo tài khoản {{name}}.",
  },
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
