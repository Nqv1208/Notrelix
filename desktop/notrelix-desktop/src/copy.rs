//! Copy only the desktop has. Every string the web `vi` catalog also has comes from [`crate::catalog`], generated at
//! `pnpm --filter @notrelix/features-auth generate:rust-copy`; nothing here repeats one of them.
//!
//! What stays here, and why:
//! - the Sign-In board's own wording where it differs from the web page (title, subtitle, the SSO button);
//! - the Microsoft button (the web catalog has Google and GitHub only);
//! - the browser hand-off screen, which the web does not have (it navigates away instead of waiting);
//! - the lines for failures the web does not draw (confirm the email, server error, enrolment is a web job);
//! - the placeholder signed-in screen and the app menu.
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
pub const PROVIDER_NOT_LINKED: &str = "Tài khoản Microsoft này chưa liên kết với tài khoản Notrelix nào. Hãy đăng nhập bằng email và mật khẩu, rồi liên kết trong trang Bảo mật.";

pub const MENU_SIGN_OUT: &str = "Đăng xuất";
pub const MENU_QUIT: &str = "Thoát Notrelix";

pub const LOADING_ACCOUNT: &str = "Đang tải tài khoản";
pub const RETRY: &str = "Thử lại";

/// The backend codes of the native hand-off that the web never sees (`POST /auth/native/exchange`).
pub mod native_codes {
    /// The code is unknown, already used or older than its minute.
    pub const CODE_INVALID: &str = "identity.native.code-invalid";
    /// Microsoft cannot create accounts and this identity is not linked to one.
    pub const OAUTH_NOT_LINKED: &str = "identity.oauth.not-linked";
}

/// Fills `{{name}}` placeholders of a catalog line.
pub fn fill(template: &str, values: &[(&str, &str)]) -> String {
    values
        .iter()
        .fold(template.to_owned(), |text, (name, value)| {
            text.replace(&format!("{{{{{name}}}}}"), value)
        })
}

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
