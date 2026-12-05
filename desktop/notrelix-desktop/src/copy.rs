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

/// Fills `{{name}}` placeholders of a catalog line.
pub fn fill(template: &str, values: &[(&str, &str)]) -> String {
    values
        .iter()
        .fold(template.to_owned(), |text, (name, value)| {
            text.replace(&format!("{{{{{name}}}}}"), value)
        })
}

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
