/**
 * Account navigation copy, vi and en, registered as the `account-nav`
 * catalog. The host's account sidebar resolves it with `useAccountNavCopy`.
 */
export const en = {
  label: "Account settings",
  title: "Your account",
  profile: "Profile",
  appearance: "Appearance",
  security: "Security",
  notifications: "Notifications",
  email: "Sign-in email",
  providers: "Connected accounts",
  tokens: "API tokens",
  workspaces: "Your workspaces",
  accounts: "Your accounts",
  menuSettings: "Settings",
};

export type AccountNavCopy = typeof en;

export const vi: AccountNavCopy = {
  label: "Cài đặt tài khoản",
  title: "Tài khoản của bạn",
  profile: "Hồ sơ",
  appearance: "Giao diện",
  security: "Bảo mật",
  notifications: "Thông báo",
  email: "Email đăng nhập",
  providers: "Tài khoản liên kết",
  tokens: "Token API",
  workspaces: "Workspace của bạn",
  accounts: "Tài khoản của tôi",
  menuSettings: "Cài đặt",
};

export function accountNavCopy(locale: "vi" | "en"): AccountNavCopy {
  return locale === "vi" ? vi : en;
}
