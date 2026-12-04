//! Vietnamese product copy of the sign-in flow and its placeholder. Wording follows the Sign-In board; the error
//! lines and the password step follow the web and mobile sign-in copy.
//!
//! The API answers errors in English (`detail`) with a stable `errorCode`, so the wording shown to people lives here,
//! keyed by what went wrong, never by the API's text. The shared `vi` catalog is not generated for Rust yet, so
//! these strings are kept by hand next to the web ones.

pub const WORDMARK: &str = "Notrelix";
pub const TAGLINE: &str = "Công việc, tài liệu và trao đổi của cả công ty ở một nơi.";

pub const TITLE: &str = "Đăng nhập vào Notrelix";
pub const SUBTITLE: &str = "Dùng email công việc của bạn để tiếp tục.";
pub const EMAIL_LABEL: &str = "Email";
pub const EMAIL_PLACEHOLDER: &str = "ten@congty.vn";
pub const CONTINUE: &str = "Tiếp tục";
pub const CHECKING: &str = "Đang kiểm tra";

pub const PASSWORD_TITLE: &str = "Nhập mật khẩu";
pub const PASSWORD_LABEL: &str = "Mật khẩu";
pub const SIGN_IN: &str = "Đăng nhập";
pub const SIGNING_IN: &str = "Đang đăng nhập";
pub const CHANGE_EMAIL: &str = "Đổi email";

pub const SESSION_EXPIRED: &str = "Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.";

pub const MENU_SIGN_OUT: &str = "Đăng xuất";
pub const MENU_QUIT: &str = "Thoát Notrelix";

pub const LOADING_ACCOUNT: &str = "Đang tải tài khoản";
pub const RETRY: &str = "Thử lại";

pub fn greeting(name: &str) -> String {
    format!("Xin chào, {name}")
}

pub fn workspace_count(count: usize) -> String {
    match count {
        0 => "Bạn chưa thuộc workspace nào.".to_owned(),
        n => format!("Bạn thuộc {n} workspace."),
    }
}

pub fn more_workspaces(count: usize) -> String {
    format!("và {count} workspace khác")
}
