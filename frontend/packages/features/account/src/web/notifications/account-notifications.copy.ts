/**
 * Account notification preferences copy, vi and en, registered as the
 * `account-notifications` catalog (`account-notifications.catalog.ts`). The
 * pure surface takes a `copy` prop; `useAccountNotificationsCopy` resolves
 * it for the active locale in the container.
 */
export const en = {
  title: "Notifications",
  description: "Choose where you receive each kind of notification.",
  loading: "Loading your notification preferences…",
  loadError: "We couldn't load your notification preferences.",
  retry: "Try again",
  matrixLabel: "Notifications by event and channel",
  when: "When",
  channels: {
    inApp: "In the app",
    email: "Email",
  },
  workspaceScope: "Applies in every workspace you belong to.",
  cellLabel: "{{event}}: {{channel}}",
  events: {
    assigned: "Assigned to you",
    mention: "Mentions",
    approval: "Needs your approval",
    overdue: "Overdue items",
    watching: "Items you follow change",
    invitation: "Invitations",
    digest: "Daily digest",
  },
  eventNotes: {
    mention: "Someone mentions @{{name}} in a comment or page",
    overdue: "Items assigned to you or that you follow",
    watching: "Status, due date or assignee changed",
    invitation: "To a workspace, space, board or page",
    digest:
      "Once a day · items due, items that need you and chat messages you missed",
  },
  quietHours: {
    title: "Quiet hours",
    description:
      "No email is sent during these hours. Every notification still reaches your Inbox.",
    from: "From",
    to: "To",
    days: "Days",
    weekdays: "Monday–Friday",
    everyDay: "Every day",
    zone: "In your time zone ({{zone}})",
    on: "On",
    off: "Off",
  },
  pause: {
    title: "Pause email",
    description:
      "No email is sent until the pause ends. Every notification still reaches your Inbox.",
    length: "Pause for",
    until: "Until {{time}}",
    presets: {
      "60": "1 hour",
      "240": "4 hours",
      "1440": "1 day",
      "10080": "1 week",
    },
  },
  mentionRule:
    "Someone you mention who can't see the item doesn't get a notification (COL-030).",
  save: "Save preferences",
  saving: "Saving…",
  saved: "Notification preferences saved.",
  saveError: "We couldn't save your notification preferences. Try again.",
  saveConflict:
    "Your preferences changed on another device. We reloaded what is saved now; review it and save again.",
};

export type AccountNotificationsCopy = typeof en;

export const vi: AccountNotificationsCopy = {
  title: "Thông báo",
  description: "Chọn nơi nhận từng loại thông báo.",
  loading: "Đang tải tùy chọn thông báo của bạn…",
  loadError: "Không thể tải tùy chọn thông báo của bạn.",
  retry: "Thử lại",
  matrixLabel: "Thông báo theo sự kiện và kênh",
  when: "Khi nào",
  channels: {
    inApp: "Trong ứng dụng",
    email: "Email",
  },
  workspaceScope: "Áp dụng cho mọi workspace của bạn.",
  cellLabel: "{{event}}: {{channel}}",
  events: {
    assigned: "Được giao việc",
    mention: "Nhắc tên",
    approval: "Cần bạn duyệt",
    overdue: "Việc quá hạn",
    watching: "Việc bạn theo dõi thay đổi",
    invitation: "Lời mời",
    digest: "Tóm tắt hằng ngày",
  },
  eventNotes: {
    mention: "Ai đó nhắc @{{name}} trong bình luận hoặc trang",
    overdue: "Việc giao cho bạn hoặc bạn theo dõi",
    watching: "Trạng thái, hạn hoặc người phụ trách đổi",
    invitation: "Vào workspace, không gian, board hoặc trang",
    digest:
      "Mỗi ngày một lần · việc đến hạn, việc cần bạn và tin nhắn trò chuyện bạn đã bỏ lỡ",
  },
  quietHours: {
    title: "Giờ yên lặng",
    description:
      "Không gửi email trong khung giờ này. Mọi thông báo vẫn vào Hộp thư.",
    from: "Từ",
    to: "Đến",
    days: "Ngày áp dụng",
    weekdays: "Thứ Hai–Thứ Sáu",
    everyDay: "Mọi ngày",
    zone: "Theo múi giờ của bạn ({{zone}})",
    on: "Bật",
    off: "Tắt",
  },
  pause: {
    title: "Tạm dừng email",
    description:
      "Không gửi email cho đến khi hết thời gian tạm dừng. Mọi thông báo vẫn vào Hộp thư.",
    length: "Tạm dừng trong",
    until: "Đến {{time}}",
    presets: {
      "60": "1 giờ",
      "240": "4 giờ",
      "1440": "1 ngày",
      "10080": "1 tuần",
    },
  },
  mentionRule:
    "Nhắc tên người không xem được việc thì họ không nhận thông báo (COL-030).",
  save: "Lưu tùy chọn",
  saving: "Đang lưu…",
  saved: "Đã lưu tùy chọn thông báo.",
  saveError: "Không thể lưu tùy chọn thông báo của bạn. Hãy thử lại.",
  saveConflict:
    "Tùy chọn của bạn đã đổi trên thiết bị khác. Chúng tôi đã tải lại bản đang lưu; hãy xem rồi lưu lại.",
};

export function accountNotificationsCopy(
  locale: "vi" | "en",
): AccountNotificationsCopy {
  return locale === "vi" ? vi : en;
}
