/**
 * Workspace API token policy copy (UC-GOV-H08), vi and en.
 * Registered as the `workspace-token-policy` catalog.
 */
export const en = {
  title: "API tokens",
  description:
    "Tokens let scripts and tools outside Notrelix act in {{workspace}}. Only the workspace Owner issues them and sets how long they may last.",
  loading: "Loading the API token policy",
  error: "The API token policy couldn't load. Nothing was changed.",
  retry: "Try again",
  cap: {
    title: "Longest life of a new token",
    text: "A new token cannot be issued to last longer than this. Tokens issued before you lower it keep working until they end; they are marked in the token list, not revoked.",
    label: "Longest life of a new token",
    options: {
      none: "No limit of its own (365 days)",
      d30: "30 days",
      d90: "90 days",
      d180: "180 days",
      d365: "365 days",
    },
    current: "Now: {{value}}",
    saving: "Saving…",
    ownerOnly: "Only the workspace Owner can change this",
    saved: "Saved. It applies to tokens issued from now on.",
  },
  failures: {
    conflict:
      "The workspace changed since you opened this page. Reload and try again.",
    forbidden: "Only the workspace Owner can change the token limit.",
    failed: "The limit could not be saved. Nothing was changed.",
  },
  manage: {
    title: "Issue and revoke tokens",
    text: "The list of tokens, issuing a new one and revoking one are on the API tokens page.",
    open: "Open API tokens",
    ownerOnly: "Only the workspace Owner issues and revokes tokens.",
  },
};

export const vi: typeof en = {
  title: "Token API",
  description:
    "Token cho phép script và công cụ ngoài Notrelix làm việc trong {{workspace}}. Chỉ chủ sở hữu workspace cấp token và đặt thời hạn tối đa.",
  loading: "Đang tải chính sách token API",
  error: "Không tải được chính sách token API. Chưa có gì thay đổi.",
  retry: "Thử lại",
  cap: {
    title: "Thời hạn dài nhất của token mới",
    text: "Token mới không thể được cấp với thời hạn dài hơn mức này. Token cấp trước khi bạn hạ mức vẫn chạy đến khi hết hạn; chúng được đánh dấu trong danh sách token chứ không bị thu hồi.",
    label: "Thời hạn dài nhất của token mới",
    options: {
      none: "Không đặt riêng (365 ngày)",
      d30: "30 ngày",
      d90: "90 ngày",
      d180: "180 ngày",
      d365: "365 ngày",
    },
    current: "Hiện tại: {{value}}",
    saving: "Đang lưu…",
    ownerOnly: "Chỉ chủ sở hữu workspace đổi được mục này",
    saved: "Đã lưu. Áp dụng cho token cấp từ bây giờ.",
  },
  failures: {
    conflict:
      "Workspace đã thay đổi từ lúc bạn mở trang này. Hãy tải lại rồi thử lại.",
    forbidden: "Chỉ chủ sở hữu workspace đổi được giới hạn token.",
    failed: "Không lưu được giới hạn. Chưa có gì thay đổi.",
  },
  manage: {
    title: "Cấp và thu hồi token",
    text: "Danh sách token, cấp token mới và thu hồi nằm ở trang Token API.",
    open: "Mở Token API",
    ownerOnly: "Chỉ chủ sở hữu workspace cấp và thu hồi token.",
  },
};

export type WorkspaceTokenPolicyCopy = typeof en;

export function workspaceTokenPolicyCopy(
  locale: "vi" | "en",
): WorkspaceTokenPolicyCopy {
  return locale === "en" ? en : vi;
}
