// GENERATED FILE - do not edit by hand.
// Producer: frontend/packages/features/auth/scripts/generate-rust-copy.ts
// Source: the `vi` auth catalog (frontend/packages/features/auth/src/web/copy/auth.copy.ts).
// Regenerate with: pnpm --filter @notrelix/features-auth generate:rust-copy
//
// `{{name}}` placeholders are filled at run time (see `fill` in copy.rs).

pub const EMAIL_CHECKING: &str = "Đang kiểm tra…";
pub const EMAIL_CONTINUE: &str = "Tiếp tục";
pub const EMAIL_CREATE_WORKSPACE: &str = "Tạo workspace";
pub const EMAIL_GITHUB: &str = "Tiếp tục với GitHub";
pub const EMAIL_GOOGLE: &str = "Tiếp tục với Google";
pub const EMAIL_INVALID: &str = "Nhập email dạng ten@congty.vn.";
pub const EMAIL_LABEL: &str = "Email";
pub const EMAIL_MFA_REQUIRED: &str = "Tài khoản này có xác minh hai bước, nên đăng nhập bằng email và mật khẩu rồi nhập mã từ ứng dụng xác thực.";
pub const EMAIL_NO_ACCOUNT: &str = "Chưa có tài khoản?";
pub const EMAIL_OR: &str = "hoặc";
pub const EMAIL_PLACEHOLDER: &str = "ten@congty.vn";
pub const EMAIL_PROVIDER_DENIED: &str = "Bạn đã dừng việc đăng nhập tại nhà cung cấp. Hãy bắt đầu lại, hoặc dùng email và mật khẩu.";
pub const EMAIL_PROVIDER_EMAIL_IN_USE: &str = "Đã có tài khoản dùng email này. Hãy đăng nhập bằng email và mật khẩu, rồi liên kết nhà cung cấp trong trang Bảo mật của tài khoản.";
pub const EMAIL_PROVIDER_EMAIL_UNVERIFIED: &str = "Nhà cung cấp chưa xác minh email đó nên chưa tạo được tài khoản. Hãy xác minh ở đó, hoặc dùng email và mật khẩu.";
pub const EMAIL_PROVIDER_EXPIRED: &str = "Lần đăng nhập đó đã quá lâu hoặc đã được dùng. Hãy bắt đầu lại, hoặc dùng email và mật khẩu.";
pub const EMAIL_PROVIDER_FAILED: &str = "Đăng nhập bằng nhà cung cấp chưa được. Thử lại, hoặc dùng email và mật khẩu.";
pub const EMAIL_PROVIDER_NOT_LINKED: &str = "Tài khoản Microsoft đó chưa được liên kết với tài khoản Notrelix. Hãy đăng nhập bằng cách khác, rồi liên kết trong trang Bảo mật của tài khoản.";
pub const EMAIL_PROVIDER_UNAVAILABLE: &str = "Hiện chưa đăng nhập được bằng nhà cung cấp này. Hãy dùng email và mật khẩu.";
pub const EMAIL_REDIRECTING: &str = "Đang chuyển đến {{provider}}…";
pub const EMAIL_SESSION_ENDED: &str = "Phiên của bạn đã kết thúc nên bạn đã bị đăng xuất. Hãy đăng nhập lại để tiếp tục.";
pub const EMAIL_SSO_DENIED: &str = "Bạn đã dừng đăng nhập ở nhà cung cấp của công ty. Hãy bắt đầu lại khi sẵn sàng.";
pub const EMAIL_SSO_DOMAIN_MISMATCH: &str = "Email mà nhà cung cấp của công ty trả về không thuộc tên miền công ty đã xác minh trong Notrelix. Hãy hỏi quản trị viên.";
pub const EMAIL_SSO_EMAIL_UNVERIFIED: &str = "Nhà cung cấp của công ty chưa xác minh email của bạn nên Notrelix chưa cho đăng nhập. Hãy hỏi quản trị viên.";
pub const EMAIL_SSO_FAILED: &str = "Đăng nhập qua công ty chưa thành công. Hãy thử lại, hoặc hỏi quản trị viên.";
pub const EMAIL_SSO_IDENTITY_CONFLICT: &str = "Không dùng được lần đăng nhập công ty này cho tài khoản này. Hãy hỏi quản trị viên.";
pub const EMAIL_SSO_NOT_PROVISIONED: &str = "Công ty bạn chưa thiết lập quyền truy cập cho bạn trong Notrelix. Hãy nhờ quản trị viên thêm bạn.";
pub const EMAIL_SSO_REQUIRED_SOCIAL: &str = "Công ty bạn bắt buộc đăng nhập một lần nên không dùng được đăng nhập mạng xã hội. Hãy nhập email công việc và tiếp tục với công ty.";
pub const EMAIL_SSO_STATE: &str = "Lần đăng nhập qua công ty đã quá lâu hoặc đã được dùng rồi. Hãy bắt đầu lại.";
pub const EMAIL_SSO_UNAVAILABLE: &str = "Đăng nhập một lần chưa dùng được cho địa chỉ này. Hãy thử lại, hoặc hỏi quản trị viên.";
pub const EMAIL_UNREACHABLE: &str = "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.";
pub const OTP_BACK: &str = "Quay lại đăng nhập";
pub const OTP_BACKUP: &str = "Dùng mã dự phòng";
pub const OTP_BACKUP_HINT: &str = "Một trong các mã bạn đã lưu khi bật xác minh hai bước.";
pub const OTP_BACKUP_LEGEND: &str = "Mã dự phòng";
pub const OTP_BACKUP_PLACEHOLDER: &str = "XXXX-XXXX-XXXX";
pub const OTP_EXPIRED: &str = "Phiên xác minh đã hết hạn. Hãy đăng nhập lại.";
pub const OTP_INACTIVE: &str = "Tài khoản này tạm thời không đăng nhập được. Hãy liên hệ quản trị viên.";
pub const OTP_LEAD: &str = "Mở ứng dụng xác thực trên điện thoại và nhập mã 6 số cho {{email}}.";
pub const OTP_LEAD_NO_EMAIL: &str = "Mở ứng dụng xác thực trên điện thoại và nhập mã 6 số.";
pub const OTP_LEGEND: &str = "Mã trong ứng dụng xác thực";
pub const OTP_LOCKED: &str = "Nhập sai mã quá nhiều lần. Thử lại sau {{seconds}} giây.";
pub const OTP_TITLE: &str = "Xác minh hai bước";
pub const OTP_USE_APP: &str = "Dùng ứng dụng xác thực";
pub const OTP_VERIFY: &str = "Xác minh";
pub const OTP_VERIFYING: &str = "Đang xác minh…";
pub const OTP_WRONG: &str = "Mã chưa đúng hoặc đã được dùng rồi. Hãy chờ mã tiếp theo rồi thử lại.";
pub const PASSWORD_CHANGE_LABEL: &str = "Dùng email khác";
pub const PASSWORD_FORGOT: &str = "Quên mật khẩu?";
pub const PASSWORD_LABEL: &str = "Mật khẩu";
pub const PASSWORD_LOCK_TITLE: &str = "Thử lại sau {{seconds}} giây";
pub const PASSWORD_SIGN_IN: &str = "Đăng nhập";
pub const PASSWORD_SIGNING_IN: &str = "Đang đăng nhập…";
pub const PASSWORD_TITLE: &str = "Nhập mật khẩu";
pub const PASSWORD_UNREACHABLE: &str = "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.";
pub const PASSWORD_WRONG: &str = "Email hoặc mật khẩu chưa đúng.";
pub const SSO_CONTINUE: &str = "Tiếp tục với {{org}}";
pub const SSO_LEAD: &str = "Bạn sẽ chuyển sang trang đăng nhập của công ty, rồi quay lại Notrelix.";
pub const SSO_OTHER: &str = "Dùng email khác";
pub const SSO_REDIRECTING: &str = "Đang chuyển sang {{provider}}…";
pub const SSO_REFUSED: &str = "{{org}} bắt buộc đăng nhập một lần nên mật khẩu không mở được tài khoản này. Hãy tiếp tục với {{org}}.";
pub const SSO_TITLE: &str = "{{org}} dùng đăng nhập một lần qua {{provider}}";
pub const SSO_UNREACHABLE: &str = "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.";
pub const SSO_USE_PASSWORD: &str = "Dùng mật khẩu";

/// Identity error codes the screens tell apart, as the web names them.
pub mod codes {
    pub const INVALID_CREDENTIALS: &str = "identity.auth.invalid-credentials";
    pub const TOO_MANY_ATTEMPTS: &str = "identity.auth.too-many-attempts";
    pub const INVALID_CODE: &str = "identity.mfa.invalid-code";
    pub const CHALLENGE_INVALID: &str = "identity.mfa.challenge-invalid";
    pub const ACCOUNT_INACTIVE: &str = "identity.mfa.account-inactive";
    pub const AUTH_SSO_REQUIRED: &str = "identity.auth.sso-required";
    pub const SSO_UNAVAILABLE: &str = "identity.sso.unavailable";
}

/// What the sign-in page says for each code a provider or company sign-in ends with. `None` reads as a plain failure.
pub fn provider_error(code: &str) -> Option<&'static str> {
    Some(match code {
        "identity.oauth.mfa-required" => EMAIL_MFA_REQUIRED,
        "identity.oauth.provider-unavailable" => EMAIL_PROVIDER_UNAVAILABLE,
        "identity.oauth.state-invalid" => EMAIL_PROVIDER_EXPIRED,
        "identity.oauth.denied" => EMAIL_PROVIDER_DENIED,
        "identity.oauth.email-in-use" => EMAIL_PROVIDER_EMAIL_IN_USE,
        "identity.oauth.email-unverified" => EMAIL_PROVIDER_EMAIL_UNVERIFIED,
        "identity.oauth.not-linked" => EMAIL_PROVIDER_NOT_LINKED,
        "identity.oauth.sso-required" => EMAIL_SSO_REQUIRED_SOCIAL,
        "identity.sso.state-invalid" => EMAIL_SSO_STATE,
        "identity.sso.denied" => EMAIL_SSO_DENIED,
        "identity.sso.failed" => EMAIL_SSO_FAILED,
        "identity.sso.email-unverified" => EMAIL_SSO_EMAIL_UNVERIFIED,
        "identity.sso.domain-mismatch" => EMAIL_SSO_DOMAIN_MISMATCH,
        "identity.sso.identity-conflict" => EMAIL_SSO_IDENTITY_CONFLICT,
        "identity.sso.not-provisioned" => EMAIL_SSO_NOT_PROVISIONED,
        "identity.sso.unavailable" => EMAIL_SSO_UNAVAILABLE,
        _ => return None,
    })
}
