//! Copy only the desktop has. Every string the web `vi` catalog also has comes from [`crate::catalog`], generated at
//! `pnpm --filter @notrelix/features-auth generate:rust-copy`; nothing here repeats one of them.
//!
//! What stays here, and why:
//! - the Sign-In board's own wording where it differs from the web page (title, subtitle, the SSO button);
//! - the Microsoft button (the web catalog has Google and GitHub only);
//! - the browser hand-off screen, which the web does not have (it navigates away instead of waiting);
//! - the lines for failures the web does not draw (confirm the email, server error, enrolment is a web job, the
//!   person cancelling on the confirmation page);
//! - the shell and Home lines the boards word differently from the web ("Chat", "Space", the search field) or that the
//!   web does not have (the relative times, the offline banner, the screens that come later);
//! - the app menu.
//!
//! The API answers errors in English (`detail`) with a stable `errorCode`, so the wording shown to people is keyed by
//! what went wrong, never by the API's text.

pub const WORDMARK: &str = "Notrelix";
pub const TAGLINE: &str = "Công việc, tài liệu và trao đổi của cả công ty ở một nơi.";

pub const TITLE: &str = "Đăng nhập vào Notrelix";
pub const SUBTITLE: &str = "Dùng email công việc của bạn để tiếp tục.";
pub const PROVIDER_MICROSOFT: &str = "Tiếp tục với Microsoft";
pub const SSO_BUTTON: &str = "Đăng nhập một lần (SSO)";
pub const SSO_TITLE_NO_PROVIDER: &str = "{{org}} dùng đăng nhập một lần";

pub const WAITING_TITLE: &str = "Hoàn tất trong trình duyệt";
pub const WAITING_LEAD: &str = "Đăng nhập xong, Notrelix sẽ tự mở lại ở đây.";
pub const CANCEL: &str = "Huỷ";
pub const TIMED_OUT: &str = "Chưa nhận được kết quả từ trình duyệt. Hãy bắt đầu lại.";

pub const MISSING_PASSWORD: &str = "Nhập mật khẩu.";
pub const LOCKED: &str = "Quá nhiều lần thử. Thử lại sau ít phút.";
pub const CODE_LOCKED: &str = "Nhập sai mã quá nhiều lần. Thử lại sau ít phút.";
pub const EMAIL_UNCONFIRMED: &str = "Hãy xác nhận email trước, rồi đăng nhập lại.";
pub const ENROLL_REQUIRED: &str =
    "Tài khoản yêu cầu xác minh hai bước. Hãy thiết lập trên web, rồi quay lại.";
pub const SERVER: &str = "Có lỗi ở máy chủ. Thử lại sau ít phút.";
pub const CANCELLED: &str = "Bạn đã huỷ đăng nhập. Hãy bắt đầu lại khi sẵn sàng.";

pub const MENU_SIGN_OUT: &str = "Đăng xuất";
pub const MENU_QUIT: &str = "Thoát Notrelix";

pub const LOADING_ACCOUNT: &str = "Đang tải tài khoản";
pub const RETRY: &str = "Thử lại";

// The shell, as the Main board words it.
pub const NAV_CHAT: &str = "Chat";
pub const SPACE: &str = "Space";
pub const ADD_SPACE: &str = "Thêm space";
pub const SEARCH_PLACEHOLDER: &str = "Tìm kiếm hoặc nhập lệnh";
pub const SEARCH_LABEL: &str = "Tìm kiếm";
pub const BACK: &str = "Quay lại";
pub const FORWARD: &str = "Tiến tới";
pub const QUICK_ADD: &str = "Thêm việc nhanh";
pub const ALL_WORKSPACES: &str = "Tất cả workspace";
pub const SWITCH_WORKSPACE: &str = "Đổi workspace";
pub const ADD_WORKSPACE: &str = "Thêm workspace";
pub const RAIL_LABEL: &str = "Workspace";
pub const SIDEBAR_LABEL: &str = "Thanh bên";
pub const NAV_LABEL: &str = "Điều hướng chính";
pub const UNREAD: &str = "{{count}} chưa đọc";
pub const HAS_MENTION: &str = "có nhắc tên";
pub const MY_WORK_COUNT: &str = "{{count}} việc đang mở";
pub const SPACE_EXPAND: &str = "Mở {{name}}";
pub const SPACE_COLLAPSE: &str = "Thu gọn {{name}}";

// Home, as the Main board words it.
pub const ADD_ITEM: &str = "Thêm việc";
pub const CARD_REPLIES: &str = "Cần phản hồi";
pub const TODAY_LIST_LABEL: &str = "Việc hôm nay";
pub const VIEW_ALL: &str = "Xem tất cả";
pub const REPLIES_SECTION: &str = "Cần bạn phản hồi";
pub const RECENT_BOARDS: &str = "Board gần đây";
pub const BOARD_PROGRESS: &str = "{{done}}/{{total}} việc xong";
pub const COMPLETE_ITEM: &str = "Hoàn thành {{key}}";
pub const REPLY_APPROVAL: &str = "gửi bạn duyệt “{{title}}”";
pub const REPLIES_EMPTY: &str = "Không có gì đang chờ bạn.";
pub const BOARDS_EMPTY: &str = "Chưa mở board nào gần đây.";
pub const LIST_EMPTY_TITLE: &str = "Không có việc nào đến hạn hôm nay";
pub const DECISION_FAILED: &str = "Chưa gửi được quyết định. Chưa có gì thay đổi, hãy thử lại.";
pub const DECISION_CONFLICT: &str = "Yêu cầu này đã được quyết định hoặc không còn nữa.";
pub const DECISION_FORBIDDEN: &str = "Bạn không có quyền quyết định yêu cầu này.";

// Relative times: the web words these with the browser's own formatter, which the desktop does not have.
pub const AGO_NOW: &str = "vừa xong";
pub const AGO_MINUTES: &str = "{{count}} phút trước";
pub const AGO_HOURS: &str = "{{count}} giờ trước";
pub const AGO_DAYS: &str = "{{count}} ngày trước";

// The offline banner, as the Update-Offline board words it, minus the queued changes the desktop does not keep.
pub const OFFLINE_TITLE: &str = "Bạn đang ngoại tuyến.";
pub const OFFLINE_BODY: &str = "Bạn đang xem dữ liệu đã lưu, chưa thay đổi được gì.";

// A screen that is not in the desktop app yet.
pub const SOON_BODY: &str =
    "Màn hình này chưa có trong ứng dụng desktop. Bạn vẫn dùng được nó trên web.";
pub const OPEN_ON_WEB: &str = "Mở trên web";
pub const SOON_ITEM: &str = "Chi tiết việc";
pub const SOON_BOARD: &str = "Board";
pub const SOON_DOC: &str = "Tài liệu";
pub const SOON_ALL_WORKSPACES: &str = "Tất cả workspace";
pub const SOON_SPACE: &str = "Space";

/// The backend codes of the native hand-off that the web never sees (`POST /auth/native/exchange`).
pub mod native_codes {
    /// The code is unknown, already used or older than its minute.
    pub const CODE_INVALID: &str = "identity.native.code-invalid";
    /// The person chose "Huỷ" on the Notrelix confirmation page.
    pub const CANCELLED: &str = "identity.native.cancelled";
}

// The Command Palette, as its board words it. The kinds' names ("Board", "Tài liệu", "Người", "Việc") are the
// catalog's filter names.
pub const PALETTE_LABEL: &str = "Bảng lệnh";
pub const PALETTE_PLACEHOLDER: &str = "Tìm việc, board, tài liệu hoặc nhập lệnh";
pub const GROUP_RECENT: &str = "Gần đây";
pub const GROUP_ACTIONS: &str = "Hành động";
pub const ACTION_CREATE: &str = "Tạo việc mới";
pub const ACTION_CREATE_IN: &str = "Tạo việc mới trong {{board}}";
pub const ACTION_OPEN_HOME: &str = "Mở Trang chủ";
pub const ACTION_OPEN_MY_WORK: &str = "Mở Việc của tôi";
pub const ACTION_OPEN_INBOX: &str = "Mở Hộp thư";
pub const ACTION_OPEN_CHAT: &str = "Mở Chat";
pub const META_CREATE: &str = "Tạo mới";
pub const META_GO: &str = "Chuyển đến";
pub const PALETTE_TYPE_HINT: &str = "Gõ để tìm.";

// Quick-Add, as its board words it. "Huỷ" and "Tạo việc" are the catalog's.
pub const QA_TITLE: &str = "Thêm việc nhanh";
pub const QA_CLOSE: &str = "Đóng";
pub const QA_NAME_LABEL: &str = "Tên việc";
pub const QA_NAME_PLACEHOLDER: &str = "Việc cần làm…";
pub const QA_DESC_LABEL: &str = "Mô tả";
pub const QA_DESC_PLACEHOLDER: &str = "Thêm mô tả…";
pub const QA_BOARD_LABEL: &str = "Board";
pub const QA_STATUS_LABEL: &str = "Trạng thái";
pub const QA_ASSIGNEE_LABEL: &str = "Người phụ trách";
pub const QA_DUE_LABEL: &str = "Hạn chót";
pub const QA_DUE_NONE: &str = "Không có hạn";
pub const QA_DUE_TODAY: &str = "Hôm nay";
pub const QA_DUE_TOMORROW: &str = "Ngày mai";
pub const QA_DUE_END_OF_WEEK: &str = "Cuối tuần";
pub const QA_DUE_NEXT_WEEK: &str = "Tuần sau";
pub const QA_LOADING_BOARD: &str = "Đang tải board…";
pub const QA_LOAD_FAILED: &str = "Không tải được board. Chưa có gì thay đổi, hãy thử lại.";
pub const QA_NAME_MISSING: &str = "Nhập tên việc để tạo.";
pub const QA_NO_BOARD: &str = "Chọn board để tạo việc.";
pub const QA_NO_LIST: &str = "Board này chưa có danh sách nào để thêm việc.";
pub const QA_FAILED: &str = "Chưa tạo được việc. Chưa có gì thay đổi, hãy thử lại.";
pub const QA_NETWORK: &str = "Không kết nối được máy chủ. Chưa có gì thay đổi, hãy thử lại.";
pub const QA_FORBIDDEN: &str = "Bạn không có quyền thêm việc vào board này.";
pub const QA_PARTIAL: &str = "Đã tạo việc, nhưng chưa đặt được trạng thái hoặc người phụ trách. Hãy mở việc trên web để chỉnh.";
pub const QA_DONE: &str = "Đóng";

// The app menu, as the App-Menu board words it.
pub const MENU_FILE: &str = "Tệp";
pub const MENU_EDIT: &str = "Sửa";
pub const MENU_VIEW: &str = "Xem";
pub const MENU_WINDOW: &str = "Cửa sổ";
pub const MENU_HELP: &str = "Trợ giúp";
pub const MENU_PREFERENCES: &str = "Tuỳ chọn…";
pub const MENU_SERVICES: &str = "Dịch vụ";
pub const MENU_HIDE: &str = "Ẩn Notrelix";
pub const MENU_NEW_ITEM: &str = "Thêm việc mới";
pub const MENU_NEW_BOARD: &str = "Thêm board mới";
pub const MENU_NEW_WINDOW: &str = "Mở cửa sổ mới";
pub const MENU_SWITCH_WORKSPACE: &str = "Chuyển workspace";
pub const MENU_ADD_WORKSPACE: &str = "Thêm workspace…";
pub const MENU_IMPORT: &str = "Nhập dữ liệu…";
pub const MENU_EXPORT_CSV: &str = "Xuất board ra CSV…";
pub const MENU_CLOSE_WINDOW: &str = "Đóng cửa sổ";
pub const MENU_UNDO: &str = "Hoàn tác";
pub const MENU_REDO: &str = "Làm lại";
pub const MENU_CUT: &str = "Cắt";
pub const MENU_COPY: &str = "Sao chép";
pub const MENU_PASTE: &str = "Dán";
pub const MENU_SELECT_ALL: &str = "Chọn tất cả";
pub const MENU_MINIMIZE: &str = "Thu nhỏ";
pub const MENU_ZOOM: &str = "Phóng to";
pub const MENU_SHORTCUTS_HELP: &str = "Phím tắt";
pub const MENU_OPEN_WEB: &str = "Mở Notrelix trên web";

// Preferences and its Shortcuts pane, as the Preferences-Shortcuts board words them.
pub const PREFS_NAV_LABEL: &str = "Tuỳ chọn";
pub const PREFS_GENERAL: &str = "Chung";
pub const PREFS_NOTIFICATIONS: &str = "Thông báo";
pub const PREFS_SHORTCUTS: &str = "Phím tắt";
pub const PREFS_UPDATES: &str = "Cập nhật";
pub const PREFS_ACCOUNT: &str = "Tài khoản";
pub const PREFS_LATER: &str = "Phần này chưa có trong ứng dụng desktop.";
pub const SC_SECTION_GLOBAL: &str = "Toàn hệ thống";
pub const SC_SECTION_APP: &str = "Trong ứng dụng";
pub const SC_QUICK_ADD: &str = "Thêm việc nhanh";
pub const SC_QUICK_ADD_HELP: &str = "Mở cửa sổ thêm việc từ bất kỳ ứng dụng nào.";
pub const SC_OPEN_APP: &str = "Mở Notrelix";
pub const SC_RESET: &str = "Đặt lại";
pub const SC_RECORDING: &str = "Nhấn tổ hợp phím…";
pub const SC_OPEN_PALETTE: &str = "Mở bảng lệnh";
pub const SC_NEW_ITEM: &str = "Thêm việc mới";
pub const SC_NEW_WINDOW: &str = "Mở cửa sổ mới";
pub const SC_NEW_BOARD: &str = "Thêm board mới";
pub const SC_GO_INBOX: &str = "Chuyển sang Hộp thư";
pub const SC_ALL_WORKSPACES: &str = "Tất cả workspace";
pub const SC_SWITCH_WORKSPACE: &str = "Chuyển workspace";
pub const SC_SWITCH_RANGE: &str = "⌘1 – ⌘9";
pub const SC_NEEDS_MODIFIER: &str = "Dùng ít nhất một phím ⌃, ⌥ hoặc ⌘.";
pub const SC_TAKEN: &str = "Tổ hợp này đang dùng cho “{{name}}”.";
pub const SC_SYSTEM: &str = "macOS đang giữ tổ hợp này cho “{{name}}”.";
pub const SC_UNSUPPORTED: &str = "Phím này chưa dùng được cho phím tắt toàn hệ thống.";
pub const SC_REFUSED: &str = "Không đăng ký được: ứng dụng khác đang dùng tổ hợp này.";
pub const SC_SAVE_FAILED: &str = "Chưa lưu được phím tắt vào máy. Hãy thử lại.";

// The board and the item popup, as the boards word them (the web catalogs word some of it differently).
pub const YESTERDAY: &str = "Hôm qua";
pub const BOARD_VIEWS: &str = "Chế độ xem";
pub const VIEW_LIST: &str = "Danh sách";
pub const VIEW_KANBAN: &str = "Kanban";
pub const VIEW_CALENDAR: &str = "Lịch";
pub const VIEW_TIMELINE: &str = "Timeline";
pub const BOARD_FILTER: &str = "Bộ lọc";
pub const BOARD_ADD_ITEM: &str = "Thêm việc";
pub const BOARD_SHARE: &str = "Chia sẻ";
pub const BOARD_ITEMS: &str = "{{count}} việc";
pub const BOARD_MEMBERS: &str = "Thành viên của board";
pub const BOARD_LOADING: &str = "Đang tải board";
pub const BOARD_ERROR_TITLE: &str = "Không tải được board";
pub const BOARD_ERROR_BODY: &str = "Dữ liệu của bạn không thay đổi. Kiểm tra kết nối rồi thử lại.";
pub const BOARD_EMPTY_TITLE: &str = "Board này chưa có việc";
pub const BOARD_EMPTY_BODY: &str = "Dùng Thêm việc ở góc trên bên phải, hoặc dấu + ở mỗi cột.";
pub const LANE_ADD_LABEL: &str = "Thêm việc vào {{lane}}";
pub const CARD_LABEL: &str = "{{key}}, {{title}}";
pub const CARD_MOVING: &str = "Đang chuyển";
pub const MOVE_RELOADED: &str = "Board đã được tải lại theo bản mới nhất.";
pub const DRAG_HINT: &str = "Kéo để chuyển cột hoặc đổi chỗ";
pub const POPUP_STATUS: &str = "Trạng thái";
pub const POPUP_ASSIGNEE: &str = "Phụ trách";
pub const POPUP_DUE: &str = "Hạn";
pub const POPUP_PRIORITY: &str = "Ưu tiên";
pub const POPUP_BOARD: &str = "Board";
pub const POPUP_OVERDUE: &str = "Quá hạn";
pub const POPUP_SUBITEMS: &str = "Việc con";
pub const POPUP_ACTIVITY: &str = "Hoạt động";
pub const POPUP_SEND: &str = "Gửi";
pub const POPUP_NO_ASSIGNEE: &str = "Chưa giao";
pub const POPUP_NO_DUE: &str = "Chưa đặt hạn";
pub const POPUP_BREADCRUMB: &str = "Vị trí của việc";
pub const POPUP_PREVIOUS: &str = "Việc trước trong cột";
pub const POPUP_NEXT: &str = "Việc sau trong cột";
pub const POPUP_STATUS_MENU: &str = "Đổi trạng thái";
pub const POPUP_TITLE_LABEL: &str = "Tên việc";
pub const POPUP_DESCRIPTION_LABEL: &str = "Mô tả";
pub const POPUP_SUBITEMS_PROGRESS: &str = "{{done}}/{{total}}";
pub const POPUP_COMMENT_FAILED: &str = "Chưa gửi được bình luận";
pub const POPUP_COMMENT_SENDING: &str = "Đang gửi";

/// Fills `{{name}}` placeholders of a catalog line.
pub fn fill(template: &str, values: &[(&str, &str)]) -> String {
    values
        .iter()
        .fold(template.to_owned(), |text, (name, value)| {
            text.replace(&format!("{{{{{name}}}}}"), value)
        })
}

// Inbox and Chat: the lines the boards word differently from the web catalogs, or that only the desktop has.
pub const INBOX_TAB_UNREAD: &str = "Chưa đọc";
pub const INBOX_TAB_APPROVAL: &str = "Chờ duyệt";
pub const INBOX_PREVIEW_LABEL: &str = "Xem trước";
pub const INBOX_SELECT_PROMPT: &str = "Chọn một thông báo để xem";
pub const CHAT_NEW_MESSAGE: &str = "Tin nhắn mới";
pub const CHAT_MEMBERS: &str = "{{count}} thành viên";
pub const CHAT_CHANNEL_PLACEHOLDER: &str = "Nhắn tới #{{channel}}";
pub const CHAT_THREAD_PLACEHOLDER: &str = "Trả lời…";
pub const CHAT_PICK_PROMPT: &str = "Chọn một kênh hoặc cuộc trò chuyện";
pub const CHAT_SENDING_STATE: &str = "Đang gửi…";
pub const CHAT_SPACES_LABEL: &str = "Kênh và tin nhắn";
pub const CHAT_CONVERSATION_LABEL: &str = "Kênh {{name}}";
pub const CHAT_REPLIES_LINE: &str = "{{count}} trả lời";
pub const CHAT_LATEST_REPLY: &str = "Mới nhất {{time}}";

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn fill_replaces_every_named_placeholder() {
        assert_eq!(
            fill(
                "{{org}} dùng {{provider}}, {{org}}",
                &[("org", "A"), ("provider", "Okta")]
            ),
            "A dùng Okta, A"
        );
        assert_eq!(fill("không có", &[("x", "y")]), "không có");
    }
}
