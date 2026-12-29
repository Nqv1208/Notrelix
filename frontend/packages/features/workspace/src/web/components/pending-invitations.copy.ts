/**
 * Pending invitations copy, vi and en, registered as the `workspace-pending-invitations` catalog
 * (`pending-invitations.catalog.ts`). Counts use the `_one`/`_other` forms (Vietnamese keeps both
 * complete); placeholders use `{{name}}`.
 */
export const en = {
  trigger: "Pending workspace invitations",
  label: "Invites",
  waiting_one: "{{count}} invitation is waiting",
  waiting_other: "{{count}} invitations are waiting",
  title: "Invitations",
  close: "Close",
  loading: "Loading invitations…",
  loadError: "We couldn't load your invitations.",
  retry: "Try again",
  emptyTitle: "No pending invitations",
  emptyText: "When someone invites you to a workspace, it will appear here.",
  invitedBy: "{{inviter}} invited you as {{role}}",
  invited: "You were invited as {{role}}",
  expires: "Expires {{date}}",
  roles: {
    owner: "Owner",
    admin: "Admin",
    member: "Member",
    guest: "Guest",
  },
  accept: "Accept",
  decline: "Decline",
  acceptLabel: "Accept the invitation to {{workspace}}",
  declineLabel: "Decline the invitation to {{workspace}}",
  working: "Working…",
  errors: {
    gone: "That invitation is no longer available.",
    refused: "We couldn't accept that invitation: {{reason}}",
    /** What the workspace's plan answers, by its stable reason. The person cannot change it; an account owner can. */
    plan: {
      limit_reached:
        "This workspace has no free place in its plan. Your invitation stays here: ask an account owner to upgrade the plan or free a place, then accept it again.",
      not_included:
        "This workspace's plan has no place for this role. Ask an account owner to upgrade the plan.",
      on_hold:
        "This workspace is not taking new people right now. Your invitation stays here until it expires: ask the person who invited you when to try again.",
      unavailable:
        "We couldn't check whether the workspace has a free place, so nothing changed. Try again shortly.",
    },
    failed: "We couldn't do that. Try again.",
  },
};

export type PendingInvitationsCopy = typeof en;

export const vi: PendingInvitationsCopy = {
  trigger: "Lời mời vào workspace đang chờ",
  label: "Lời mời",
  // Vietnamese has no singular/plural distinction; both forms stay complete.
  waiting_one: "Có {{count}} lời mời đang chờ",
  waiting_other: "Có {{count}} lời mời đang chờ",
  title: "Lời mời",
  close: "Đóng",
  loading: "Đang tải lời mời…",
  loadError: "Không thể tải lời mời của bạn.",
  retry: "Thử lại",
  emptyTitle: "Chưa có lời mời nào",
  emptyText: "Khi có người mời bạn vào một workspace, lời mời sẽ hiện ở đây.",
  invitedBy: "{{inviter}} mời bạn với vai trò {{role}}",
  invited: "Bạn được mời với vai trò {{role}}",
  expires: "Hết hạn {{date}}",
  roles: {
    owner: "Chủ sở hữu",
    admin: "Quản trị viên",
    member: "Thành viên",
    guest: "Khách",
  },
  accept: "Chấp nhận",
  decline: "Từ chối",
  acceptLabel: "Chấp nhận lời mời vào {{workspace}}",
  declineLabel: "Từ chối lời mời vào {{workspace}}",
  working: "Đang xử lý…",
  errors: {
    gone: "Lời mời này không còn nữa.",
    refused: "Chưa chấp nhận được lời mời: {{reason}}",
    plan: {
      limit_reached:
        "Gói của không gian làm việc này không còn chỗ trống. Lời mời vẫn ở đây: hãy nhờ chủ tài khoản nâng cấp gói hoặc nhường chỗ, rồi chấp nhận lại.",
      not_included:
        "Gói của không gian làm việc này không có chỗ cho vai trò này. Hãy nhờ chủ tài khoản nâng cấp gói.",
      on_hold:
        "Không gian làm việc này hiện chưa nhận thêm người. Lời mời vẫn ở đây đến khi hết hạn: hãy hỏi người đã mời bạn khi nào thử lại được.",
      unavailable:
        "Chưa kiểm tra được không gian làm việc còn chỗ trống hay không, nên chưa có gì thay đổi. Hãy thử lại sau ít phút.",
    },
    failed: "Chưa làm được việc này. Hãy thử lại.",
  },
};

export function pendingInvitationsCopy(
  locale: "vi" | "en",
): PendingInvitationsCopy {
  return locale === "vi" ? vi : en;
}
