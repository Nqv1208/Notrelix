//! The Sign-In screen (Desktop board "Đăng nhập"): email, then password. Two parts: [`SignInForm`] is the state
//! machine with no UI in it, and [`SignInView`] draws it from `nx-ui` components and drives the backend.
//!
//! Company SSO and the "sign in with the browser" link the board also draws are not here: the backend gives a native
//! client no way to receive tokens from a provider sign-in (see the PR description).
use crate::copy;
use gpui_kit::{
    AnyElement, AppContext, Context, Entity, FontWeight, InteractiveElement, IntoElement,
    ObjectFit, ParentElement, Render, Role, SharedString, StatefulInteractiveElement, Styled,
    StyledImage, Subscription, Window,
    base::TestSupportExt,
    component::input::{InputEvent, InputState},
    div, img,
    prelude::FluentBuilder,
    px, white,
};
use nx_api::{Api, ApiError, ErrorKind, LoginOutcome, SignInMethod};
use nx_ui::{Button, TextField, Theme};
use std::{future::Future, pin::Pin, rc::Rc};

pub type BoxFuture<T> = Pin<Box<dyn Future<Output = T>>>;

/// What the screen needs from the backend; `Api` in the app, a double in tests.
pub trait SignInBackend: 'static {
    fn identify(&self, email: String) -> BoxFuture<Result<SignInMethod, ApiError>>;
    fn login(&self, email: String, password: String) -> BoxFuture<Result<LoginOutcome, ApiError>>;
}

impl SignInBackend for Api {
    fn identify(&self, email: String) -> BoxFuture<Result<SignInMethod, ApiError>> {
        let api = self.clone();
        Box::pin(async move { api.identify(&email).await })
    }

    fn login(&self, email: String, password: String) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        let api = self.clone();
        Box::pin(async move { api.login(&email, &password).await })
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Step {
    Email,
    Password,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Failure {
    InvalidEmail,
    MissingPassword,
    InvalidCredentials,
    /// Too many attempts: the account is locked for a while.
    Locked,
    EmailUnconfirmed,
    /// The company signs in through its identity provider, which the desktop cannot do yet.
    SsoRequired,
    /// A second step is due; the desktop has no screen for it yet.
    MfaRequired,
    /// The Account requires two-step verification the person has not set up (done on the web).
    EnrollRequired,
    Network,
    Server,
}

impl Failure {
    pub fn message(self) -> &'static str {
        match self {
            Self::InvalidEmail => "Nhập một địa chỉ email hợp lệ.",
            Self::MissingPassword => "Nhập mật khẩu.",
            Self::InvalidCredentials => "Email hoặc mật khẩu chưa đúng.",
            Self::Locked => "Quá nhiều lần thử. Thử lại sau ít phút.",
            Self::EmailUnconfirmed => "Hãy xác nhận email trước, rồi đăng nhập lại.",
            Self::SsoRequired => {
                "Email này đăng nhập bằng SSO công ty. Ứng dụng máy tính chưa hỗ trợ; hãy đăng nhập trên web."
            }
            Self::MfaRequired => {
                "Tài khoản bật xác minh hai bước. Ứng dụng máy tính chưa hỗ trợ bước này; hãy đăng nhập trên web."
            }
            Self::EnrollRequired => {
                "Tài khoản yêu cầu xác minh hai bước. Hãy thiết lập trên web, rồi quay lại."
            }
            Self::Network => "Không kết nối được. Kiểm tra mạng rồi thử lại.",
            Self::Server => "Có lỗi ở máy chủ. Thử lại sau ít phút.",
        }
    }

    fn from_api(error: &ApiError, during: Step) -> Self {
        match error.kind {
            ErrorKind::Network => Self::Network,
            ErrorKind::InvalidCredentials | ErrorKind::Unauthorized => Self::InvalidCredentials,
            ErrorKind::TooManyAttempts | ErrorKind::RateLimited => Self::Locked,
            ErrorKind::EmailNotConfirmed => Self::EmailUnconfirmed,
            ErrorKind::SsoRequired => Self::SsoRequired,
            ErrorKind::Validation if during == Step::Email => Self::InvalidEmail,
            ErrorKind::Validation => Self::InvalidCredentials,
            _ => Self::Server,
        }
    }
}

/// Same address check the web and mobile sign-in forms start with.
pub fn is_plausible_email(value: &str) -> bool {
    let value = value.trim();
    let Some((local, domain)) = value.split_once('@') else {
        return false;
    };
    let no_space = |s: &str| !s.is_empty() && !s.chars().any(char::is_whitespace);
    no_space(local)
        && !domain.contains('@')
        && domain
            .split_once('.')
            .is_some_and(|(host, tld)| no_space(host) && no_space(tld))
}

/// The state of the form, with no UI in it.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SignInForm {
    pub step: Step,
    pub loading: bool,
    pub failure: Option<Failure>,
    /// A line that is not an error, shown above the field (the session ran out).
    pub notice: Option<&'static str>,
}

impl Default for SignInForm {
    fn default() -> Self {
        Self {
            step: Step::Email,
            loading: false,
            failure: None,
            notice: None,
        }
    }
}

impl SignInForm {
    pub fn with_notice(notice: Option<&'static str>) -> Self {
        Self {
            notice,
            ..Self::default()
        }
    }

    /// Typing clears the message under the field.
    pub fn edited(&mut self) {
        self.failure = None;
    }

    /// Enter or the button on the email step. `false` when nothing should be sent.
    pub fn begin_email(&mut self, email: &str) -> bool {
        if self.loading || self.step != Step::Email {
            return false;
        }
        if !is_plausible_email(email) {
            self.failure = Some(Failure::InvalidEmail);
            return false;
        }
        self.loading = true;
        self.failure = None;
        self.notice = None;
        true
    }

    pub fn identified(&mut self, answer: Result<SignInMethod, ApiError>) {
        self.loading = false;
        match answer {
            Ok(SignInMethod::Password) => self.step = Step::Password,
            Ok(SignInMethod::Sso { .. }) => self.failure = Some(Failure::SsoRequired),
            Err(error) => self.failure = Some(Failure::from_api(&error, Step::Email)),
        }
    }

    /// Enter or the button on the password step. `false` when nothing should be sent.
    pub fn begin_login(&mut self, password: &str) -> bool {
        if self.loading || self.step != Step::Password {
            return false;
        }
        if password.is_empty() {
            self.failure = Some(Failure::MissingPassword);
            return false;
        }
        self.loading = true;
        self.failure = None;
        true
    }

    /// `true` when the session opened: the screen is done.
    pub fn logged_in(&mut self, answer: Result<LoginOutcome, ApiError>) -> bool {
        self.loading = false;
        match answer {
            Ok(LoginOutcome::SignedIn) => return true,
            Ok(LoginOutcome::MfaRequired) => self.failure = Some(Failure::MfaRequired),
            Ok(LoginOutcome::MfaEnrollmentRequired) => self.failure = Some(Failure::EnrollRequired),
            Err(error) => self.failure = Some(Failure::from_api(&error, Step::Password)),
        }
        false
    }

    pub fn back(&mut self) {
        if !self.loading {
            self.step = Step::Email;
            self.failure = None;
        }
    }
}

pub struct SignInView {
    backend: Rc<dyn SignInBackend>,
    pub form: SignInForm,
    email: Entity<InputState>,
    password: Entity<InputState>,
    _subscriptions: Vec<Subscription>,
}

impl SignInView {
    pub fn new(
        backend: Rc<dyn SignInBackend>,
        notice: Option<&'static str>,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Self {
        let email = cx.new(|cx| InputState::new(window, cx).placeholder(copy::EMAIL_PLACEHOLDER));
        let password = cx.new(|cx| InputState::new(window, cx).masked(true));
        let mut subscriptions = Vec::new();
        for field in [&email, &password] {
            subscriptions.push(cx.subscribe_in(
                field,
                window,
                |this, _, event: &InputEvent, window, cx| match event {
                    InputEvent::PressEnter { .. } => this.submit(window, cx),
                    InputEvent::Change => {
                        this.form.edited();
                        cx.notify();
                    }
                    // The accent ring follows focus, so the form redraws.
                    InputEvent::Focus | InputEvent::Blur => cx.notify(),
                },
            ));
        }
        email.update(cx, |field, cx| field.focus(window, cx));
        Self {
            backend,
            form: SignInForm::with_notice(notice),
            email,
            password,
            _subscriptions: subscriptions,
        }
    }

    /// Whether the password field holds nothing (a typed password must not outlive its use).
    pub fn password_is_empty(&self, cx: &gpui_kit::App) -> bool {
        self.password.read(cx).value().is_empty()
    }

    /// Puts text in the fields, as typing would (tests and screenshots).
    pub fn fill(
        &mut self,
        email: &str,
        password: &str,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) {
        self.email
            .update(cx, |field, cx| field.set_value(email, window, cx));
        self.password
            .update(cx, |field, cx| field.set_value(password, window, cx));
    }

    /// Enter, or the primary button.
    pub fn submit(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        match self.form.step {
            Step::Email => {
                let email = self.email.read(cx).value().trim().to_owned();
                if self.form.begin_email(&email) {
                    let answer = self.backend.identify(email);
                    cx.spawn_in(window, async move |this, cx| {
                        let answer = answer.await;
                        this.update_in(cx, |this, window, cx| {
                            this.form.identified(answer);
                            if this.form.step == Step::Password {
                                this.password
                                    .update(cx, |field, cx| field.focus(window, cx));
                            }
                            cx.notify();
                        })
                        .ok();
                    })
                    .detach();
                }
            }
            Step::Password => {
                let email = self.email.read(cx).value().trim().to_owned();
                let password = self.password.read(cx).value().to_string();
                if self.form.begin_login(&password) {
                    let answer = self.backend.login(email, password);
                    cx.spawn_in(window, async move |this, cx| {
                        let answer = answer.await;
                        this.update_in(cx, |this, window, cx| {
                            // Whatever the answer, the typed password does not stay in the field.
                            let done = this.form.logged_in(answer);
                            if done || this.form.failure == Some(Failure::MfaRequired) {
                                this.password
                                    .update(cx, |field, cx| field.set_value("", window, cx));
                            }
                            cx.notify();
                        })
                        .ok();
                    })
                    .detach();
                }
            }
        }
        cx.notify();
    }

    fn change_email(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        self.form.back();
        self.password
            .update(cx, |field, cx| field.set_value("", window, cx));
        self.email.update(cx, |field, cx| field.focus(window, cx));
        cx.notify();
    }
}

/// The Sign-In window layout: the brand panel on the left, `content` in the column on the right.
pub fn shell(t: Theme, content: Option<AnyElement>) -> impl IntoElement {
    let panel = div()
        .relative()
        .flex_none()
        .w(px(420.))
        .h_full()
        .overflow_hidden()
        .child(
            img("brand/signin-panel.png")
                .absolute()
                .top_0()
                .left_0()
                .size_full()
                .object_fit(ObjectFit::Cover),
        )
        .child(
            div()
                .absolute()
                .top_0()
                .left_0()
                .size_full()
                .pt(px(29.))
                .flex()
                .flex_col()
                .items_center()
                .justify_center()
                .child(
                    div()
                        .id("sign-in-mark")
                        .role(Role::Image)
                        .aria_label(copy::WORDMARK)
                        .w(px(132.))
                        .h(px(111.))
                        .child(img("brand/notrelix-mark.png").size_full())
                        .test_support(),
                )
                .child(
                    div()
                        .mt(px(34.))
                        .text_size(px(30.))
                        .line_height(px(36.))
                        .font_weight(FontWeight::BOLD)
                        .text_color(white())
                        .child(copy::WORDMARK),
                )
                .child(
                    div()
                        .mt(px(8.))
                        .w(px(260.))
                        .text_size(px(14.))
                        .line_height(px(22.))
                        .text_center()
                        .text_color(white().opacity(0.86))
                        .child(copy::TAGLINE),
                ),
        );
    div()
        .size_full()
        .flex()
        .bg(t.surface())
        .text_color(t.text())
        .font_family(nx_ui::FONT_SANS)
        .text_size(px(13.))
        .line_height(px(18.))
        .child(panel)
        .child(
            div()
                .flex_1()
                .min_w_0()
                .h_full()
                .flex()
                .justify_center()
                .child(
                    div()
                        .w_full()
                        .max_w(px(412.))
                        .px(px(0.))
                        .pt(px(92.))
                        .children(content),
                ),
        )
}

fn line(t: Theme, id: &'static str, text: &'static str, danger: bool) -> impl IntoElement {
    div()
        .id(id)
        .mt(px(8.))
        .text_size(px(13.))
        .line_height(px(18.))
        .text_color(if danger { t.danger() } else { t.muted() })
        .role(Role::Alert)
        .aria_label(SharedString::from(text))
        .child(text)
        .test_support()
}

impl Render for SignInView {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let view = cx.entity();
        let form = &self.form;
        let on_password = form.step == Step::Password;
        let failure = form.failure;
        let (title, label, field, field_label, cta) = if on_password {
            (
                copy::PASSWORD_TITLE,
                copy::PASSWORD_LABEL,
                &self.password,
                copy::PASSWORD_LABEL,
                if form.loading {
                    copy::SIGNING_IN
                } else {
                    copy::SIGN_IN
                },
            )
        } else {
            (
                copy::TITLE,
                copy::EMAIL_LABEL,
                &self.email,
                copy::EMAIL_LABEL,
                if form.loading {
                    copy::CHECKING
                } else {
                    copy::CONTINUE
                },
            )
        };
        let subtitle: SharedString = if on_password {
            self.email.read(cx).value()
        } else {
            copy::SUBTITLE.into()
        };
        let invalid = failure.is_some();

        let content = div()
            .flex()
            .flex_col()
            .child(
                div()
                    .id("sign-in-title")
                    .text_size(px(24.))
                    .line_height(px(32.))
                    .font_weight(FontWeight::BOLD)
                    .child(title),
            )
            .child(
                div()
                    .mt(px(4.))
                    .text_size(px(14.))
                    .line_height(px(22.))
                    .text_color(t.muted())
                    .child(subtitle),
            )
            .when_some(form.notice, |d, notice| {
                d.child(line(t, "sign-in-notice", notice, false))
            })
            .child(
                div()
                    .mt(px(26.))
                    .child(
                        div()
                            .mb(px(6.))
                            .font_weight(FontWeight::SEMIBOLD)
                            .child(label),
                    )
                    .child(
                        TextField::new(
                            if on_password {
                                "sign-in-password"
                            } else {
                                "sign-in-email"
                            },
                            field,
                            field_label,
                        )
                        .form()
                        .invalid(invalid),
                    ),
            )
            .when_some(failure, |d, failure| {
                d.child(line(t, "sign-in-error", failure.message(), true))
            })
            .child(
                div().mt(px(14.)).child(
                    Button::new("sign-in-submit", cta)
                        .primary()
                        .large()
                        .full_width()
                        .disabled(form.loading)
                        .on_click({
                            let view = view.clone();
                            move |_, window, cx| view.update(cx, |this, cx| this.submit(window, cx))
                        }),
                ),
            )
            // A failure from the other step cannot show under the field it is not about; the password step's
            // errors all belong to its own field, and the email step is gone by then.
            .when(on_password, |d| {
                d.child(
                    div().mt(px(10.)).child(
                        Button::new("sign-in-back", copy::CHANGE_EMAIL)
                            .ghost()
                            .small()
                            .on_click(move |_, window, cx| {
                                view.update(cx, |this, cx| this.change_email(window, cx))
                            }),
                    ),
                )
            });
        shell(t, Some(content.into_any_element()))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn api_error(kind: ErrorKind) -> ApiError {
        ApiError::new(kind)
    }

    #[test]
    fn plausible_emails_follow_the_web_form() {
        for good in [
            "a@b.vn",
            "nguyenthuha@minhan.vn",
            "  an@minhan.vn  ",
            "a.b+c@x.co.uk",
        ] {
            assert!(is_plausible_email(good), "{good}");
        }
        for bad in [
            "",
            "an",
            "an@",
            "@minhan.vn",
            "an@minhan",
            "an@.vn",
            "a n@minhan.vn",
            "a@@b.vn",
            "an@minhan.",
        ] {
            assert!(!is_plausible_email(bad), "{bad}");
        }
    }

    #[test]
    fn an_invalid_email_is_refused_before_any_call() {
        let mut form = SignInForm::default();
        assert!(!form.begin_email("nguyenthuha@"));
        assert_eq!(form.failure, Some(Failure::InvalidEmail));
        assert!(!form.loading);
        assert_eq!(form.step, Step::Email);
    }

    #[test]
    fn a_second_submit_while_loading_sends_nothing() {
        let mut form = SignInForm::default();
        assert!(form.begin_email("an@minhan.vn"));
        assert!(form.loading);
        assert!(!form.begin_email("an@minhan.vn"), "Enter pressed twice");
    }

    #[test]
    fn identify_moves_to_the_password_or_stops_at_company_sso() {
        let mut form = SignInForm::default();
        form.begin_email("an@minhan.vn");
        form.identified(Ok(SignInMethod::Password));
        assert_eq!(
            (form.step, form.loading, form.failure),
            (Step::Password, false, None)
        );

        let mut form = SignInForm::default();
        form.begin_email("an@minhan.vn");
        form.identified(Ok(SignInMethod::Sso { org_name: None }));
        assert_eq!(
            (form.step, form.failure),
            (Step::Email, Some(Failure::SsoRequired))
        );
    }

    #[test]
    fn api_errors_become_the_failure_the_screen_shows() {
        let cases = [
            (ErrorKind::Network, Failure::Network),
            (ErrorKind::InvalidCredentials, Failure::InvalidCredentials),
            (ErrorKind::Unauthorized, Failure::InvalidCredentials),
            (ErrorKind::TooManyAttempts, Failure::Locked),
            (ErrorKind::RateLimited, Failure::Locked),
            (ErrorKind::EmailNotConfirmed, Failure::EmailUnconfirmed),
            (ErrorKind::SsoRequired, Failure::SsoRequired),
            (ErrorKind::Server, Failure::Server),
            (ErrorKind::Unexpected, Failure::Server),
        ];
        for (kind, failure) in cases {
            assert_eq!(
                Failure::from_api(&api_error(kind), Step::Password),
                failure,
                "{kind:?}"
            );
        }
        assert_eq!(
            Failure::from_api(&api_error(ErrorKind::Validation), Step::Email),
            Failure::InvalidEmail
        );
    }

    #[test]
    fn an_empty_password_is_refused_before_any_call() {
        let mut form = SignInForm {
            step: Step::Password,
            ..SignInForm::default()
        };
        assert!(!form.begin_login(""));
        assert_eq!(form.failure, Some(Failure::MissingPassword));
        assert!(form.begin_login("pw"));
        assert!(form.loading && form.failure.is_none());
    }

    #[test]
    fn a_login_answer_is_done_only_when_the_session_opened() {
        let mut form = SignInForm {
            step: Step::Password,
            loading: true,
            ..SignInForm::default()
        };
        assert!(form.logged_in(Ok(LoginOutcome::SignedIn)));
        for (outcome, failure) in [
            (LoginOutcome::MfaRequired, Failure::MfaRequired),
            (LoginOutcome::MfaEnrollmentRequired, Failure::EnrollRequired),
        ] {
            form.loading = true;
            assert!(!form.logged_in(Ok(outcome)));
            assert_eq!((form.failure, form.loading), (Some(failure), false));
        }
        form.loading = true;
        assert!(!form.logged_in(Err(api_error(ErrorKind::InvalidCredentials))));
        assert_eq!(form.failure, Some(Failure::InvalidCredentials));
        assert_eq!(form.step, Step::Password, "stays on the password step");
    }

    #[test]
    fn typing_clears_the_message_and_back_returns_to_the_email() {
        let mut form = SignInForm {
            step: Step::Password,
            failure: Some(Failure::InvalidCredentials),
            ..SignInForm::default()
        };
        form.edited();
        assert_eq!(form.failure, None);
        form.back();
        assert_eq!(form.step, Step::Email);
        form.step = Step::Password;
        form.loading = true;
        form.back();
        assert_eq!(form.step, Step::Password, "not while a call is out");
    }

    #[test]
    fn every_failure_has_a_vietnamese_line() {
        use Failure::*;
        for f in [
            InvalidEmail,
            MissingPassword,
            InvalidCredentials,
            Locked,
            EmailUnconfirmed,
            SsoRequired,
            MfaRequired,
            EnrollRequired,
            Network,
            Server,
        ] {
            assert!(f.message().ends_with('.'), "{f:?}");
        }
    }
}
