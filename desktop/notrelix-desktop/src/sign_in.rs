//! The Sign-In screen (Desktop board "Đăng nhập"): the email, then a password, a company's single sign-on, or the
//! browser hand-off of a provider sign-in, then the second step when the account has one. Two parts: [`SignInForm`]
//! is the state machine with no UI in it, and [`SignInView`] draws it from `nx-ui` components and drives the backend.
//!
//! A provider or company sign-in runs in the system browser and comes back as `notrelix://auth/callback`. The rules
//! for that hand-off (one pending flow, accepted once, a deep link does nothing without it) are
//! `nx_api::native_flow::Handoff`; the view owns one and feeds it every deep link.
use crate::{catalog, config, copy};
use gpui_kit::{
    AnyElement, App, AppContext, Context, Entity, FontWeight, InteractiveElement, IntoElement,
    ObjectFit, ParentElement, Render, Role, SharedString, StatefulInteractiveElement, Styled,
    StyledImage, Subscription, Task, Window,
    base::TestSupportExt,
    component::input::{InputEvent, InputState},
    div, img,
    prelude::FluentBuilder,
    px, white,
};
use nx_api::{
    Api, ApiError, ErrorKind, LoginOutcome, NativeStart, Provider, Secret, SignInMethod,
    native_flow::{Accepted, FLOW_TIMEOUT, Handoff, Pkce},
};
use nx_ui::{Button, TextField, Theme};
use std::{future::Future, pin::Pin, rc::Rc};

pub type BoxFuture<T> = Pin<Box<dyn Future<Output = T>>>;

/// What the screen needs from the backend and the system; `Api` in the app, a double in tests.
pub trait SignInBackend: 'static {
    fn identify(&self, email: String) -> BoxFuture<Result<SignInMethod, ApiError>>;
    fn login(&self, email: String, password: String) -> BoxFuture<Result<LoginOutcome, ApiError>>;
    /// Starts a provider sign-in and answers the address the system browser opens.
    fn start_provider(
        &self,
        provider: Provider,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>>;
    /// Starts the company sign-in and answers the address the system browser opens.
    fn start_sso(
        &self,
        email: String,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>>;
    /// Trades the browser's one-time code for the session (or a second step).
    fn exchange(&self, code: Secret, verifier: Secret)
    -> BoxFuture<Result<LoginOutcome, ApiError>>;
    /// The second step.
    fn verify_mfa(
        &self,
        challenge: Secret,
        code: String,
    ) -> BoxFuture<Result<LoginOutcome, ApiError>>;
    /// Opens a page in the system browser.
    fn open_url(&self, url: &str, cx: &mut App);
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

    fn start_provider(
        &self,
        provider: Provider,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>> {
        let api = self.clone();
        Box::pin(async move { api.start_provider(provider, &challenge).await })
    }

    fn start_sso(
        &self,
        email: String,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>> {
        let api = self.clone();
        Box::pin(async move { api.start_sso(&email, &challenge).await })
    }

    fn exchange(
        &self,
        code: Secret,
        verifier: Secret,
    ) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        let api = self.clone();
        Box::pin(async move { api.exchange(&code, &verifier).await })
    }

    fn verify_mfa(
        &self,
        challenge: Secret,
        code: String,
    ) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        let api = self.clone();
        Box::pin(async move { api.verify_mfa(&challenge, &code).await })
    }

    fn open_url(&self, url: &str, cx: &mut App) {
        cx.open_url(url);
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Step {
    Email,
    Password,
    /// The company signs in through its identity provider.
    Sso,
    /// The browser has the sign-in; the app waits for `notrelix://auth/callback`.
    Waiting,
    /// A code from the authenticator app, or a recovery code.
    Mfa,
}

/// Where the browser hand-off is going.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Via {
    Provider(Provider),
    Company,
}

/// What the identity provider of a company address is called, as the backend names it.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SsoOrg {
    pub org: String,
    pub provider: Option<String>,
    pub enforced: bool,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Failure {
    InvalidEmail,
    MissingPassword,
    InvalidCredentials,
    /// Too many attempts: the account is locked for a while (seconds, when the API said).
    Locked(Option<u64>),
    EmailUnconfirmed,
    /// A password was refused because the company requires single sign-on.
    SsoRefused,
    /// The Account requires two-step verification the person has not set up (done on the web).
    EnrollRequired,
    Network,
    Server,
    /// A provider or company sign-in ended without a session; this is the sentence for why.
    Browser(&'static str),
    /// The browser did not come back within the wait.
    TimedOut,
    /// The second step: the code is wrong or already used.
    CodeWrong,
    /// The challenge ran out: the person signs in again.
    CodeExpired,
    CodeInactive,
    CodeLocked(Option<u64>),
}

impl Failure {
    pub fn message(&self) -> String {
        let seconds = |s: &Option<u64>| s.map(|s| s.to_string());
        match self {
            Self::InvalidEmail => catalog::EMAIL_INVALID.to_owned(),
            Self::MissingPassword => copy::MISSING_PASSWORD.to_owned(),
            Self::InvalidCredentials => catalog::PASSWORD_WRONG.to_owned(),
            Self::Locked(s) => match seconds(s) {
                Some(s) => copy::fill(catalog::PASSWORD_LOCK_TITLE, &[("seconds", &s)]),
                None => copy::LOCKED.to_owned(),
            },
            Self::EmailUnconfirmed => copy::EMAIL_UNCONFIRMED.to_owned(),
            Self::SsoRefused => copy::fill(catalog::SSO_REFUSED, &[("org", "công ty")]),
            Self::EnrollRequired => copy::ENROLL_REQUIRED.to_owned(),
            Self::Network => catalog::EMAIL_UNREACHABLE.to_owned(),
            Self::Server => copy::SERVER.to_owned(),
            Self::Browser(line) => (*line).to_owned(),
            Self::TimedOut => copy::TIMED_OUT.to_owned(),
            Self::CodeWrong => catalog::OTP_WRONG.to_owned(),
            Self::CodeExpired => catalog::OTP_EXPIRED.to_owned(),
            Self::CodeInactive => catalog::OTP_INACTIVE.to_owned(),
            Self::CodeLocked(s) => match seconds(s) {
                Some(s) => copy::fill(catalog::OTP_LOCKED, &[("seconds", &s)]),
                None => copy::CODE_LOCKED.to_owned(),
            },
        }
    }

    /// The way the web sign-in page reads a refusal, for the step the call belonged to.
    fn from_api(error: &ApiError, during: Step) -> Self {
        let code = error.code.as_deref().unwrap_or_default();
        if error.kind == ErrorKind::Network {
            return Self::Network;
        }
        let throttled = matches!(
            error.kind,
            ErrorKind::TooManyAttempts | ErrorKind::RateLimited
        );
        // A start the backend refused with a code the web page also words (provider or company unavailable).
        if matches!(during, Step::Sso | Step::Email)
            && let Some(line) = catalog::provider_error(code)
        {
            return Self::Browser(line);
        }
        // The app's own start was refused (`identity.native.invalid-request`): a bug, not something to retry.
        if matches!(during, Step::Sso | Step::Email) && code.starts_with("identity.native.") {
            return Self::Server;
        }
        match during {
            Step::Mfa if throttled => Self::CodeLocked(error.retry_after),
            Step::Mfa if code == catalog::codes::ACCOUNT_INACTIVE => Self::CodeInactive,
            Step::Mfa if code == catalog::codes::CHALLENGE_INVALID => Self::CodeExpired,
            Step::Mfa if error.kind == ErrorKind::Server => Self::Server,
            Step::Mfa => Self::CodeWrong,
            // The exchange: what the browser flow came back with was refused.
            Step::Waiting if throttled => Self::Locked(error.retry_after),
            Step::Waiting if error.kind == ErrorKind::Server => Self::Server,
            Step::Waiting => Self::Browser(if code == copy::native_codes::CODE_INVALID {
                catalog::EMAIL_PROVIDER_EXPIRED
            } else {
                catalog::EMAIL_PROVIDER_FAILED
            }),
            Step::Sso if throttled => Self::Locked(error.retry_after),
            _ => match error.kind {
                ErrorKind::InvalidCredentials | ErrorKind::Unauthorized => Self::InvalidCredentials,
                ErrorKind::TooManyAttempts | ErrorKind::RateLimited => {
                    Self::Locked(error.retry_after)
                }
                ErrorKind::EmailNotConfirmed => Self::EmailUnconfirmed,
                ErrorKind::SsoRequired => Self::SsoRefused,
                ErrorKind::Validation if during == Step::Email => Self::InvalidEmail,
                ErrorKind::Validation => Self::InvalidCredentials,
                _ => Self::Server,
            },
        }
    }
}

/// The sentence for the `error` a browser flow came back with: the web's table first, then the desktop's own, then a
/// plain failure of the kind of sign-in that was running.
fn callback_line(code: &str, via: Option<Via>) -> &'static str {
    if let Some(line) = catalog::provider_error(code) {
        return line;
    }
    if code == copy::native_codes::CANCELLED {
        return copy::CANCELLED;
    }
    match via {
        Some(Via::Company) => catalog::EMAIL_SSO_FAILED,
        _ => catalog::EMAIL_PROVIDER_FAILED,
    }
}

/// What a sign-in answer did to the screen.
#[derive(Debug, PartialEq, Eq)]
pub enum Outcome {
    /// The session opened: the screen is done.
    SignedIn,
    /// The second step is due; the secret is the challenge to answer it with.
    Mfa(Secret),
    Stay,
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

/// A 6-digit authenticator code: digits only, at most six.
pub fn code_digits(value: &str) -> String {
    value.chars().filter(char::is_ascii_digit).take(6).collect()
}

/// The state of the form, with no UI in it.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SignInForm {
    pub step: Step,
    pub loading: bool,
    pub failure: Option<Failure>,
    /// A line that is not an error, shown above the field (the session ran out).
    pub notice: Option<&'static str>,
    /// The company the typed address belongs to, on the single sign-on step.
    pub sso: Option<SsoOrg>,
    /// What the browser is signing in with, while waiting for it.
    pub via: Option<Via>,
    /// The second step takes a recovery code instead of the authenticator's.
    pub recovery: bool,
}

impl Default for SignInForm {
    fn default() -> Self {
        Self {
            step: Step::Email,
            loading: false,
            failure: None,
            notice: None,
            sso: None,
            via: None,
            recovery: false,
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

    pub fn identified(&mut self, email: &str, answer: Result<SignInMethod, ApiError>) {
        self.loading = false;
        match answer {
            Ok(SignInMethod::Password) => self.step = Step::Password,
            Ok(SignInMethod::Sso {
                org_name,
                provider_label,
                enforced,
            }) => {
                self.sso = Some(SsoOrg {
                    org: org_name
                        .filter(|n| !n.trim().is_empty())
                        .unwrap_or_else(|| email_domain(email)),
                    provider: provider_label.filter(|n| !n.trim().is_empty()),
                    enforced,
                });
                self.step = Step::Sso;
            }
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

    /// A provider button. `false` when nothing should be started.
    pub fn begin_provider(&mut self) -> bool {
        if self.loading || self.step != Step::Email {
            return false;
        }
        self.loading = true;
        self.failure = None;
        self.notice = None;
        true
    }

    /// The company button, on the email step (the typed address) or on the single sign-on step.
    /// `false` when nothing should be sent.
    pub fn begin_company(&mut self, email: &str) -> bool {
        if self.loading || !matches!(self.step, Step::Email | Step::Sso) {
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

    /// A provider's or the company's start answered: the browser is opening, or the start was refused.
    pub fn started(&mut self, via: Via, answer: Result<(), ApiError>) {
        self.loading = false;
        match answer {
            Ok(()) => self.waiting(via),
            Err(error) => self.failure = Some(Failure::from_api(&error, self.step)),
        }
    }

    /// The browser has the sign-in; the screen waits for it.
    pub fn waiting(&mut self, via: Via) {
        self.step = Step::Waiting;
        self.via = Some(via);
        self.loading = false;
        self.failure = None;
    }

    /// Back to the email: "Huỷ", or the wait ran out.
    fn reset_to_email(&mut self) {
        self.step = Step::Email;
        self.via = None;
        self.sso = None;
        self.loading = false;
        self.recovery = false;
    }

    /// "Huỷ". Not while the code is being traded for the session.
    pub fn cancel(&mut self) -> bool {
        if self.step != Step::Waiting || self.loading {
            return false;
        }
        self.reset_to_email();
        self.failure = None;
        true
    }

    /// The wait for the browser ran out.
    pub fn timed_out(&mut self) {
        if self.step == Step::Waiting {
            self.reset_to_email();
            self.failure = Some(Failure::TimedOut);
        }
    }

    /// The browser came back with an error instead of a code.
    pub fn callback_failed(&mut self, code: &str) {
        let line = callback_line(code, self.via);
        self.reset_to_email();
        self.failure = Some(Failure::Browser(line));
    }

    /// The browser came back with a code that is now being traded for the session.
    pub fn begin_exchange(&mut self) {
        self.loading = true;
        self.failure = None;
    }

    /// Enter or the button on the second step. `false` when nothing should be sent.
    pub fn begin_code(&mut self, code: &str) -> bool {
        if self.loading || self.step != Step::Mfa {
            return false;
        }
        let ready = if self.recovery {
            !code.trim().is_empty()
        } else {
            code.len() == 6 && code.chars().all(|c| c.is_ascii_digit())
        };
        if !ready {
            return false;
        }
        self.loading = true;
        self.failure = None;
        true
    }

    /// Switches the second step between the authenticator's code and a recovery code.
    pub fn toggle_recovery(&mut self) {
        if self.step == Step::Mfa && !self.loading {
            self.recovery = !self.recovery;
            self.failure = None;
        }
    }

    /// The answer of a password sign-in, the browser hand-off's exchange or the second step. `during` is the step
    /// the call belonged to.
    pub fn finished(&mut self, answer: Result<LoginOutcome, ApiError>, during: Step) -> Outcome {
        self.loading = false;
        match answer {
            Ok(LoginOutcome::SignedIn) => return Outcome::SignedIn,
            Ok(LoginOutcome::MfaRequired { challenge }) => {
                self.step = Step::Mfa;
                self.via = None;
                self.recovery = false;
                self.failure = None;
                return Outcome::Mfa(challenge);
            }
            Ok(LoginOutcome::MfaEnrollmentRequired) => {
                if during == Step::Waiting {
                    self.reset_to_email();
                }
                self.failure = Some(Failure::EnrollRequired);
            }
            Err(error) => {
                let failure = Failure::from_api(&error, during);
                // An exchange the server refused leaves nothing to wait for: the person starts again.
                if during == Step::Waiting {
                    self.reset_to_email();
                }
                self.failure = Some(failure);
            }
        }
        Outcome::Stay
    }

    pub fn back(&mut self) {
        if !self.loading {
            self.step = Step::Email;
            self.failure = None;
            self.sso = None;
            self.recovery = false;
        }
    }

    /// "Dùng mật khẩu" on the single sign-on step.
    pub fn use_password(&mut self) {
        if self.step == Step::Sso && !self.loading {
            self.step = Step::Password;
            self.failure = None;
        }
    }
}

fn email_domain(email: &str) -> String {
    email
        .rsplit_once('@')
        .map_or_else(String::new, |(_, domain)| domain.trim().to_owned())
}

pub struct SignInView {
    backend: Rc<dyn SignInBackend>,
    pub form: SignInForm,
    email: Entity<InputState>,
    password: Entity<InputState>,
    code: Entity<InputState>,
    /// The browser hand-off this process started and is waiting on.
    handoff: Handoff,
    /// What the second step answers; held only between the sign-in answer and the code.
    challenge: Option<Secret>,
    /// Ends the wait for the browser. Dropped (and so cancelled) with the flow it belongs to.
    timeout: Option<Task<()>>,
    _subscriptions: Vec<Subscription>,
}

impl SignInView {
    pub fn new(
        backend: Rc<dyn SignInBackend>,
        notice: Option<&'static str>,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Self {
        let email =
            cx.new(|cx| InputState::new(window, cx).placeholder(catalog::EMAIL_PLACEHOLDER));
        let password = cx.new(|cx| InputState::new(window, cx).masked(true));
        let code = cx.new(|cx| InputState::new(window, cx));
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
        subscriptions.push(cx.subscribe_in(
            &code,
            window,
            |this, field, event: &InputEvent, window, cx| match event {
                InputEvent::PressEnter { .. } => this.submit(window, cx),
                InputEvent::Change => {
                    this.form.edited();
                    // The authenticator's code is digits: a paste of "123 456" or "123-456" lands as 123456.
                    if !this.form.recovery {
                        let typed = field.read(cx).value();
                        let digits = code_digits(&typed);
                        if digits != typed.as_ref() {
                            field.update(cx, |field, cx| field.set_value(&digits, window, cx));
                        }
                        if digits.len() == 6 {
                            this.submit(window, cx);
                        }
                    }
                    cx.notify();
                }
                InputEvent::Focus | InputEvent::Blur => cx.notify(),
            },
        ));
        email.update(cx, |field, cx| field.focus(window, cx));
        Self {
            backend,
            form: SignInForm::with_notice(notice),
            email,
            password,
            code,
            handoff: Handoff::default(),
            challenge: None,
            timeout: None,
            _subscriptions: subscriptions,
        }
    }

    /// Whether the password field holds nothing (a typed password must not outlive its use).
    pub fn password_is_empty(&self, cx: &App) -> bool {
        self.password.read(cx).value().is_empty()
    }

    /// Whether the second step's field holds nothing (a code must not outlive its use).
    pub fn code_is_empty(&self, cx: &App) -> bool {
        self.code.read(cx).value().is_empty()
    }

    /// Whether a browser hand-off is waiting for its callback.
    pub fn is_waiting_for_browser(&self) -> bool {
        self.handoff.is_pending()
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

    /// Puts text in the second step's field, as typing or pasting would (tests and screenshots).
    pub fn fill_code(&mut self, code: &str, window: &mut Window, cx: &mut Context<Self>) {
        self.code
            .update(cx, |field, cx| field.set_value(code, window, cx));
    }

    /// Enter, or the primary button.
    pub fn submit(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        match self.form.step {
            Step::Email => {
                let email = self.email.read(cx).value().trim().to_owned();
                if self.form.begin_email(&email) {
                    let answer = self.backend.identify(email.clone());
                    cx.spawn_in(window, async move |this, cx| {
                        let answer = answer.await;
                        this.update_in(cx, |this, window, cx| {
                            this.form.identified(&email, answer);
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
                            this.answered(answer, Step::Password, window, cx)
                        })
                        .ok();
                    })
                    .detach();
                }
            }
            Step::Sso => self.start_company(window, cx),
            Step::Mfa => self.submit_code(window, cx),
            Step::Waiting => {}
        }
        cx.notify();
    }

    /// What a sign-in answer did: the typed secrets do not outlive it, and a second step takes the focus.
    fn answered(
        &mut self,
        answer: Result<LoginOutcome, ApiError>,
        during: Step,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) {
        let secret_was_used = !matches!(&answer, Err(e) if e.kind == ErrorKind::Network);
        match self.form.finished(answer, during) {
            Outcome::Mfa(challenge) => {
                self.challenge = Some(challenge);
                self.password
                    .update(cx, |field, cx| field.set_value("", window, cx));
                self.code.update(cx, |field, cx| {
                    field.set_value("", window, cx);
                    field.focus(window, cx);
                });
            }
            Outcome::SignedIn => {
                self.challenge = None;
                self.password
                    .update(cx, |field, cx| field.set_value("", window, cx));
                self.code
                    .update(cx, |field, cx| field.set_value("", window, cx));
            }
            Outcome::Stay => {
                // A wrong code is typed again from nothing; a dropped connection keeps what was typed.
                if during == Step::Mfa && secret_was_used {
                    self.code.update(cx, |field, cx| {
                        field.set_value("", window, cx);
                        field.focus(window, cx);
                    });
                }
            }
        }
        cx.notify();
    }

    fn submit_code(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let typed = self.code.read(cx).value().to_string();
        let code = if self.form.recovery {
            typed.trim().to_owned()
        } else {
            code_digits(&typed)
        };
        let Some(challenge) = self.challenge.clone() else {
            return;
        };
        if self.form.begin_code(&code) {
            let answer = self.backend.verify_mfa(challenge, code);
            cx.spawn_in(window, async move |this, cx| {
                let answer = answer.await;
                this.update_in(cx, |this, window, cx| {
                    this.answered(answer, Step::Mfa, window, cx)
                })
                .ok();
            })
            .detach();
        }
        cx.notify();
    }

    fn change_email(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        self.form.back();
        self.challenge = None;
        self.password
            .update(cx, |field, cx| field.set_value("", window, cx));
        self.code
            .update(cx, |field, cx| field.set_value("", window, cx));
        self.email.update(cx, |field, cx| field.focus(window, cx));
        cx.notify();
    }

    /// A provider button: the system browser takes over, and the screen waits for it.
    pub fn start_provider(
        &mut self,
        provider: Provider,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) {
        if !self.form.begin_provider() {
            return;
        }
        self.start_flow(Via::Provider(provider), None, window, cx);
    }

    /// The company button, or the continue button of the single sign-on step.
    pub fn start_company(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let email = self.email.read(cx).value().trim().to_owned();
        if !self.form.begin_company(&email) {
            cx.notify();
            return;
        }
        self.start_flow(Via::Company, Some(email), window, cx);
    }

    /// Asks the backend to start the sign-in (the app asks; a link cannot) with a fresh PKCE challenge, then opens
    /// the address it answers in the system browser. The flow is pending only once the browser opens.
    fn start_flow(
        &mut self,
        via: Via,
        email: Option<String>,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) {
        let pkce = match Pkce::generate() {
            Ok(pkce) => pkce,
            Err(_) => {
                self.form
                    .started(via, Err(ApiError::new(ErrorKind::Server)));
                cx.notify();
                return;
            }
        };
        let challenge = pkce.challenge().to_owned();
        let answer = match (via, email) {
            (Via::Provider(provider), _) => self.backend.start_provider(provider, challenge),
            (Via::Company, email) => self.backend.start_sso(email.unwrap_or_default(), challenge),
        };
        cx.spawn_in(window, async move |this, cx| {
            let answer = answer.await;
            this.update_in(cx, |this, window, cx| {
                match answer {
                    Ok(NativeStart { url, flow_id }) => {
                        let flow = this.handoff.begin_with(pkce, flow_id);
                        this.backend.open_url(&url, cx);
                        this.form.started(via, Ok(()));
                        this.arm_timeout(flow.id, window, cx);
                    }
                    Err(error) => this.form.started(via, Err(error)),
                }
                cx.notify();
            })
            .ok();
        })
        .detach();
        cx.notify();
    }

    /// Ends the wait for flow `id` after [`FLOW_TIMEOUT`]. A later flow is not touched by an older flow's timer.
    fn arm_timeout(&mut self, id: u64, window: &mut Window, cx: &mut Context<Self>) {
        self.timeout = Some(cx.spawn_in(window, async move |this, cx| {
            cx.background_executor().timer(FLOW_TIMEOUT).await;
            this.update_in(cx, |this, _, cx| {
                if this.handoff.expire(id) {
                    this.timeout = None;
                    this.form.timed_out();
                    cx.notify();
                }
            })
            .ok();
        }));
    }

    /// "Huỷ" on the waiting screen: the flow is dropped, so a callback that still arrives is ignored.
    pub fn cancel(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        if self.form.cancel() {
            self.handoff.cancel();
            self.timeout = None;
            self.email.update(cx, |field, cx| field.focus(window, cx));
            cx.notify();
        }
    }

    /// A `notrelix://` link arrived. It does something only while this screen waits for the browser, and only once.
    pub fn open_url(&mut self, url: &str, window: &mut Window, cx: &mut Context<Self>) {
        match self.handoff.accept(url) {
            None => {}
            Some(Accepted::Failed(code)) => {
                self.timeout = None;
                self.form.callback_failed(&code);
                cx.notify();
            }
            Some(Accepted::Exchange { code, verifier }) => {
                self.timeout = None;
                self.form.begin_exchange();
                let answer = self.backend.exchange(code, verifier);
                cx.spawn_in(window, async move |this, cx| {
                    let answer = answer.await;
                    this.update_in(cx, |this, window, cx| {
                        this.answered(answer, Step::Waiting, window, cx)
                    })
                    .ok();
                })
                .detach();
                cx.notify();
            }
        }
    }

    /// "Quên mật khẩu?": the web page that resets it, in the system browser.
    pub fn forgot_password(&mut self, cx: &mut Context<Self>) {
        let email = self.email.read(cx).value().trim().to_owned();
        self.backend
            .open_url(&config::forgot_password_url(&email), cx);
    }

    /// "Tạo workspace": the web page that creates an account, in the system browser.
    pub fn sign_up(&mut self, cx: &mut Context<Self>) {
        self.backend.open_url(&config::sign_up_url(), cx);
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

fn line(
    t: Theme,
    id: &'static str,
    text: impl Into<SharedString>,
    danger: bool,
) -> impl IntoElement {
    let text: SharedString = text.into();
    div()
        .id(id)
        .mt(px(8.))
        .text_size(px(13.))
        .line_height(px(18.))
        .text_color(if danger { t.danger() } else { t.muted() })
        .role(Role::Alert)
        .aria_label(text.clone())
        .child(text)
        .test_support()
}

/// The heading every step starts with: a 24px title and a 14px muted line under it.
fn heading(
    t: Theme,
    title: impl Into<SharedString>,
    subtitle: impl Into<SharedString>,
) -> impl IntoElement {
    let title: SharedString = title.into();
    div()
        .child(
            div()
                .id("sign-in-title")
                .role(Role::Heading)
                .aria_label(title.clone())
                .text_size(px(24.))
                .line_height(px(32.))
                .font_weight(FontWeight::BOLD)
                .child(title)
                .test_support(),
        )
        .child(
            div()
                .mt(px(4.))
                .text_size(px(14.))
                .line_height(px(22.))
                .text_color(t.muted())
                .child(subtitle.into()),
        )
}

/// A labelled form field with the board's 26px gap above it.
fn field_block(
    id: &'static str,
    label: impl Into<SharedString>,
    state: &Entity<InputState>,
    invalid: bool,
) -> impl IntoElement {
    let label: SharedString = label.into();
    div()
        .mt(px(26.))
        .child(
            div()
                .mb(px(6.))
                .font_weight(FontWeight::SEMIBOLD)
                .child(label.clone()),
        )
        .child(TextField::new(id, state, label).form().invalid(invalid))
}

/// The "hoặc" rule between the primary button and the provider buttons.
fn divider(t: Theme) -> impl IntoElement {
    let rule = || div().flex_1().h(px(1.)).bg(t.line());
    div()
        .flex()
        .items_center()
        .gap(px(12.))
        .my(px(20.))
        .text_size(px(12.5))
        .text_color(t.muted())
        .child(rule())
        .child(catalog::EMAIL_OR)
        .child(rule())
}

impl SignInView {
    fn click(
        view: &Entity<Self>,
        action: impl Fn(&mut Self, &mut Window, &mut Context<Self>) + 'static,
    ) -> impl Fn(&gpui_kit::ClickEvent, &mut Window, &mut App) + 'static {
        let view = view.clone();
        move |_, window, cx| view.update(cx, |this, cx| action(this, window, cx))
    }

    fn primary(&self, view: &Entity<Self>, label: &'static str) -> impl IntoElement {
        div().mt(px(14.)).child(
            Button::new("sign-in-submit", label)
                .primary()
                .large()
                .full_width()
                .disabled(self.form.loading)
                .on_click(Self::click(view, |this, window, cx| {
                    this.submit(window, cx)
                })),
        )
    }

    fn credentials(&self, t: Theme, view: &Entity<Self>, cx: &App) -> AnyElement {
        let form = &self.form;
        let on_password = form.step == Step::Password;
        let (title, label, field, cta) = if on_password {
            (
                catalog::PASSWORD_TITLE,
                catalog::PASSWORD_LABEL,
                &self.password,
                if form.loading {
                    catalog::PASSWORD_SIGNING_IN
                } else {
                    catalog::PASSWORD_SIGN_IN
                },
            )
        } else {
            (
                copy::TITLE,
                catalog::EMAIL_LABEL,
                &self.email,
                if form.loading {
                    catalog::EMAIL_CHECKING
                } else {
                    catalog::EMAIL_CONTINUE
                },
            )
        };
        let subtitle: SharedString = if on_password {
            self.email.read(cx).value()
        } else {
            copy::SUBTITLE.into()
        };
        let failure = form.failure.as_ref().map(Failure::message);
        div()
            .flex()
            .flex_col()
            .child(heading(t, title, subtitle))
            .when_some(form.notice, |d, notice| {
                d.child(line(t, "sign-in-notice", notice, false))
            })
            .child(field_block(
                if on_password {
                    "sign-in-password"
                } else {
                    "sign-in-email"
                },
                label,
                field,
                failure.is_some(),
            ))
            .when_some(failure, |d, message| {
                d.child(line(t, "sign-in-error", message, true))
            })
            .child(self.primary(view, cta))
            .when(!on_password, |d| {
                d.child(divider(t)).child(self.providers(view)).child(
                    div()
                        .mt(px(18.))
                        .flex()
                        .items_center()
                        .justify_center()
                        .gap(px(4.))
                        .text_color(t.muted())
                        .child(catalog::EMAIL_NO_ACCOUNT)
                        .child(
                            Button::new("sign-in-sign-up", catalog::EMAIL_CREATE_WORKSPACE)
                                .ghost()
                                .small()
                                .on_click(Self::click(view, |this, _, cx| this.sign_up(cx))),
                        ),
                )
            })
            // A failure from the other step cannot show under the field it is not about; the password step's
            // errors all belong to its own field, and the email step is gone by then.
            .when(on_password, |d| {
                d.child(
                    div()
                        .mt(px(10.))
                        .flex()
                        .gap(px(4.))
                        .child(
                            Button::new("sign-in-back", catalog::PASSWORD_CHANGE_LABEL)
                                .ghost()
                                .small()
                                .on_click(Self::click(view, |this, window, cx| {
                                    this.change_email(window, cx)
                                })),
                        )
                        .child(
                            Button::new("sign-in-forgot", catalog::PASSWORD_FORGOT)
                                .ghost()
                                .small()
                                .on_click(Self::click(view, |this, _, cx| {
                                    this.forgot_password(cx)
                                })),
                        ),
                )
            })
            .into_any_element()
    }

    /// GitHub, Google, Microsoft and the company's single sign-on: the same button style, in the board's order.
    fn providers(&self, view: &Entity<Self>) -> impl IntoElement {
        let busy = self.form.loading;
        let button = |id: &'static str, label: &'static str| {
            Button::new(id, label)
                .large()
                .full_width()
                .social()
                .disabled(busy)
        };
        div()
            .flex()
            .flex_col()
            .gap(px(10.))
            .child(
                button("sign-in-github", catalog::EMAIL_GITHUB)
                    .icon("github")
                    .on_click(Self::click(view, |this, window, cx| {
                        this.start_provider(Provider::GitHub, window, cx)
                    })),
            )
            .child(
                button("sign-in-google", catalog::EMAIL_GOOGLE)
                    .brand_icon("brand/google.svg")
                    .on_click(Self::click(view, |this, window, cx| {
                        this.start_provider(Provider::Google, window, cx)
                    })),
            )
            .child(
                button("sign-in-microsoft", copy::PROVIDER_MICROSOFT)
                    .brand_icon("brand/microsoft.svg")
                    .on_click(Self::click(view, |this, window, cx| {
                        this.start_provider(Provider::Microsoft, window, cx)
                    })),
            )
            .child(
                button("sign-in-sso", copy::SSO_BUTTON)
                    .icon("globe")
                    .on_click(Self::click(view, |this, window, cx| {
                        this.start_company(window, cx)
                    })),
            )
    }

    /// The company signs in through its identity provider: a way forward and a way out.
    fn company(&self, t: Theme, view: &Entity<Self>) -> AnyElement {
        let form = &self.form;
        let org = form.sso.clone().unwrap_or(SsoOrg {
            org: String::new(),
            provider: None,
            enforced: false,
        });
        let title = match &org.provider {
            Some(provider) => copy::fill(
                catalog::SSO_TITLE,
                &[("org", &org.org), ("provider", provider)],
            ),
            None => copy::fill(copy::SSO_TITLE_NO_PROVIDER, &[("org", &org.org)]),
        };
        let cta = if form.loading {
            copy::fill(
                catalog::SSO_REDIRECTING,
                &[("provider", org.provider.as_deref().unwrap_or(&org.org))],
            )
        } else {
            copy::fill(catalog::SSO_CONTINUE, &[("org", &org.org)])
        };
        let failure = form.failure.as_ref().map(Failure::message);
        div()
            .flex()
            .flex_col()
            .child(heading(t, title, catalog::SSO_LEAD))
            .when_some(failure, |d, message| {
                d.child(line(t, "sign-in-error", message, true))
            })
            .child(
                div().mt(px(26.)).child(
                    Button::new("sign-in-submit", cta)
                        .primary()
                        .large()
                        .full_width()
                        .disabled(form.loading)
                        .on_click(Self::click(view, |this, window, cx| {
                            this.submit(window, cx)
                        })),
                ),
            )
            .child(
                div()
                    .mt(px(10.))
                    .flex()
                    .gap(px(4.))
                    .child(
                        Button::new("sign-in-use-password", catalog::SSO_USE_PASSWORD)
                            .ghost()
                            .small()
                            .disabled(form.loading)
                            .on_click(Self::click(view, |this, _, cx| {
                                this.form.use_password();
                                cx.notify();
                            })),
                    )
                    .child(
                        Button::new("sign-in-back", catalog::SSO_OTHER)
                            .ghost()
                            .small()
                            .on_click(Self::click(view, |this, window, cx| {
                                this.change_email(window, cx)
                            })),
                    ),
            )
            .into_any_element()
    }

    /// The browser has the sign-in. The screen says where it went and offers the way out.
    fn waiting(&self, t: Theme, view: &Entity<Self>) -> AnyElement {
        let form = &self.form;
        let target = match form.via {
            Some(Via::Provider(provider)) => provider.label().to_owned(),
            _ => form
                .sso
                .as_ref()
                .and_then(|s| s.provider.clone())
                .unwrap_or_else(|| copy::WORDMARK.to_owned()),
        };
        let status = if form.loading {
            catalog::PASSWORD_SIGNING_IN.to_owned()
        } else {
            copy::fill(catalog::EMAIL_REDIRECTING, &[("provider", &target)])
        };
        div()
            .flex()
            .flex_col()
            .child(heading(t, copy::WAITING_TITLE, copy::WAITING_LEAD))
            .child(
                div()
                    .id("sign-in-waiting")
                    .mt(px(26.))
                    .role(Role::Status)
                    .aria_label(SharedString::from(status.clone()))
                    .text_color(t.text())
                    .font_weight(FontWeight::SEMIBOLD)
                    .child(status)
                    .test_support(),
            )
            .child(
                div().mt(px(26.)).child(
                    Button::new("sign-in-cancel", copy::CANCEL)
                        .large()
                        .full_width()
                        .disabled(form.loading)
                        .on_click(Self::click(view, |this, window, cx| {
                            this.cancel(window, cx)
                        })),
                ),
            )
            .into_any_element()
    }

    /// The second step: the authenticator's 6-digit code, or a recovery code.
    fn second_step(&self, t: Theme, view: &Entity<Self>, cx: &App) -> AnyElement {
        let form = &self.form;
        let email = self.email.read(cx).value();
        let lead = if email.is_empty() {
            catalog::OTP_LEAD_NO_EMAIL.to_owned()
        } else {
            copy::fill(catalog::OTP_LEAD, &[("email", &email)])
        };
        let label = if form.recovery {
            catalog::OTP_BACKUP_LEGEND
        } else {
            catalog::OTP_LEGEND
        };
        let failure = form.failure.as_ref().map(Failure::message);
        // A challenge that ran out has nothing left to try: only the way back is useful.
        let spent = matches!(
            form.failure,
            Some(Failure::CodeExpired | Failure::CodeInactive)
        );
        div()
            .flex()
            .flex_col()
            .child(heading(t, catalog::OTP_TITLE, lead))
            .child(field_block(
                "sign-in-code",
                label,
                &self.code,
                failure.is_some(),
            ))
            .when_some(failure, |d, message| {
                d.child(line(t, "sign-in-error", message, true))
            })
            .when(form.recovery && form.failure.is_none(), |d| {
                d.child(
                    div()
                        .id("sign-in-hint")
                        .mt(px(8.))
                        .text_size(px(13.))
                        .line_height(px(18.))
                        .text_color(t.muted())
                        .child(catalog::OTP_BACKUP_HINT),
                )
            })
            .child(
                div().mt(px(14.)).child(
                    Button::new(
                        "sign-in-submit",
                        if form.loading {
                            catalog::OTP_VERIFYING
                        } else {
                            catalog::OTP_VERIFY
                        },
                    )
                    .primary()
                    .large()
                    .full_width()
                    .disabled(form.loading || spent)
                    .on_click(Self::click(view, |this, window, cx| {
                        this.submit(window, cx)
                    })),
                ),
            )
            .child(
                div()
                    .mt(px(10.))
                    .flex()
                    .gap(px(4.))
                    .child(
                        Button::new(
                            "sign-in-recovery",
                            if form.recovery {
                                catalog::OTP_USE_APP
                            } else {
                                catalog::OTP_BACKUP
                            },
                        )
                        .ghost()
                        .small()
                        .disabled(form.loading)
                        .on_click(Self::click(view, |this, window, cx| {
                            this.form.toggle_recovery();
                            this.code
                                .update(cx, |field, cx| field.set_value("", window, cx));
                            cx.notify();
                        })),
                    )
                    .child(
                        Button::new("sign-in-back", catalog::OTP_BACK)
                            .ghost()
                            .small()
                            .on_click(Self::click(view, |this, window, cx| {
                                this.change_email(window, cx)
                            })),
                    ),
            )
            .into_any_element()
    }
}

impl Render for SignInView {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let view = cx.entity();
        let content = match self.form.step {
            Step::Email | Step::Password => self.credentials(t, &view, cx),
            Step::Sso => self.company(t, &view),
            Step::Waiting => self.waiting(t, &view),
            Step::Mfa => self.second_step(t, &view, cx),
        };
        shell(t, Some(content))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn api_error(kind: ErrorKind) -> ApiError {
        ApiError::new(kind)
    }

    fn coded(kind: ErrorKind, code: &str) -> ApiError {
        ApiError {
            code: Some(code.to_owned()),
            ..ApiError::new(kind)
        }
    }

    fn sso_method() -> SignInMethod {
        SignInMethod::Sso {
            org_name: Some("Minh An".to_owned()),
            provider_label: Some("Okta".to_owned()),
            enforced: true,
        }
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
    fn identify_moves_to_the_password_or_to_the_company_step() {
        let mut form = SignInForm::default();
        form.begin_email("an@minhan.vn");
        form.identified("an@minhan.vn", Ok(SignInMethod::Password));
        assert_eq!(
            (form.step, form.loading, form.failure.clone()),
            (Step::Password, false, None)
        );

        let mut form = SignInForm::default();
        form.begin_email("an@minhan.vn");
        form.identified("an@minhan.vn", Ok(sso_method()));
        assert_eq!((form.step, form.failure.clone()), (Step::Sso, None));
        assert_eq!(
            form.sso,
            Some(SsoOrg {
                org: "Minh An".to_owned(),
                provider: Some("Okta".to_owned()),
                enforced: true
            })
        );

        let mut form = SignInForm::default();
        form.identified(
            "an@minhan.vn",
            Ok(SignInMethod::Sso {
                org_name: None,
                provider_label: None,
                enforced: false,
            }),
        );
        assert_eq!(form.sso.map(|s| s.org), Some("minhan.vn".to_owned()));
    }

    #[test]
    fn api_errors_become_the_failure_the_screen_shows() {
        let cases = [
            (ErrorKind::Network, Failure::Network),
            (ErrorKind::InvalidCredentials, Failure::InvalidCredentials),
            (ErrorKind::Unauthorized, Failure::InvalidCredentials),
            (ErrorKind::TooManyAttempts, Failure::Locked(None)),
            (ErrorKind::RateLimited, Failure::Locked(None)),
            (ErrorKind::EmailNotConfirmed, Failure::EmailUnconfirmed),
            (ErrorKind::SsoRequired, Failure::SsoRefused),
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
    fn a_throttled_answer_carries_the_wait_the_api_gave() {
        let error = ApiError {
            retry_after: Some(45),
            ..api_error(ErrorKind::TooManyAttempts)
        };
        assert_eq!(
            Failure::from_api(&error, Step::Password),
            Failure::Locked(Some(45))
        );
        assert!(Failure::Locked(Some(45)).message().contains("45"));
        assert_eq!(
            Failure::from_api(&error, Step::Mfa),
            Failure::CodeLocked(Some(45))
        );
        assert!(Failure::CodeLocked(Some(45)).message().contains("45"));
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
        assert_eq!(
            form.finished(Ok(LoginOutcome::SignedIn), Step::Password),
            Outcome::SignedIn
        );
        form.loading = true;
        assert_eq!(
            form.finished(Ok(LoginOutcome::MfaEnrollmentRequired), Step::Password),
            Outcome::Stay
        );
        assert_eq!(
            (form.failure.clone(), form.loading),
            (Some(Failure::EnrollRequired), false)
        );
        form.loading = true;
        assert_eq!(
            form.finished(
                Err(api_error(ErrorKind::InvalidCredentials)),
                Step::Password
            ),
            Outcome::Stay
        );
        assert_eq!(form.failure, Some(Failure::InvalidCredentials));
        assert_eq!(form.step, Step::Password, "stays on the password step");
    }

    #[test]
    fn a_second_step_answer_opens_the_code_step_with_its_challenge() {
        let mut form = SignInForm {
            step: Step::Password,
            loading: true,
            ..SignInForm::default()
        };
        let challenge = Secret::new("challenge-token");
        let outcome = form.finished(
            Ok(LoginOutcome::MfaRequired {
                challenge: challenge.clone(),
            }),
            Step::Password,
        );
        assert_eq!(outcome, Outcome::Mfa(challenge));
        assert_eq!(
            (form.step, form.loading, form.failure.clone()),
            (Step::Mfa, false, None)
        );
        assert!(!form.recovery);
    }

    #[test]
    fn the_code_is_sent_only_when_it_is_six_digits_or_a_recovery_code() {
        let mut form = SignInForm {
            step: Step::Mfa,
            ..SignInForm::default()
        };
        for short in ["", "12345", "12345a", "1234567"] {
            assert!(!form.begin_code(short), "{short}");
        }
        assert!(form.begin_code("123456"));
        assert!(!form.begin_code("123456"), "not twice while it is out");

        let mut form = SignInForm {
            step: Step::Mfa,
            recovery: true,
            ..SignInForm::default()
        };
        assert!(!form.begin_code("  "));
        assert!(form.begin_code("ABCD-EFGH-IJKL"));
    }

    #[test]
    fn a_pasted_code_keeps_its_digits_only() {
        assert_eq!(code_digits("123 456"), "123456");
        assert_eq!(code_digits("12-34-56"), "123456");
        assert_eq!(code_digits("1234567890"), "123456");
        assert_eq!(code_digits("abc"), "");
    }

    #[test]
    fn the_code_step_tells_wrong_expired_inactive_and_locked_apart() {
        let cases = [
            (
                coded(ErrorKind::Validation, catalog::codes::INVALID_CODE),
                Failure::CodeWrong,
            ),
            (
                coded(ErrorKind::Conflict, catalog::codes::CHALLENGE_INVALID),
                Failure::CodeExpired,
            ),
            (
                coded(ErrorKind::Forbidden, catalog::codes::ACCOUNT_INACTIVE),
                Failure::CodeInactive,
            ),
            (api_error(ErrorKind::RateLimited), Failure::CodeLocked(None)),
            (api_error(ErrorKind::Network), Failure::Network),
            (api_error(ErrorKind::Server), Failure::Server),
            (api_error(ErrorKind::Unauthorized), Failure::CodeWrong),
        ];
        for (error, failure) in cases {
            assert_eq!(Failure::from_api(&error, Step::Mfa), failure, "{error}");
        }
    }

    #[test]
    fn a_refused_exchange_ends_the_wait_with_the_web_wording() {
        let mut form = SignInForm::default();
        form.waiting(Via::Provider(Provider::GitHub));
        form.begin_exchange();
        let outcome = form.finished(
            Err(coded(
                ErrorKind::Unauthorized,
                copy::native_codes::CODE_INVALID,
            )),
            Step::Waiting,
        );
        assert_eq!(outcome, Outcome::Stay);
        assert_eq!(form.step, Step::Email);
        assert_eq!(
            form.failure,
            Some(Failure::Browser(catalog::EMAIL_PROVIDER_EXPIRED))
        );

        let mut form = SignInForm::default();
        form.waiting(Via::Company);
        form.finished(
            Err(coded(
                ErrorKind::Unauthorized,
                "identity.native.verifier-invalid",
            )),
            Step::Waiting,
        );
        assert_eq!(
            form.failure,
            Some(Failure::Browser(catalog::EMAIL_PROVIDER_FAILED))
        );
    }

    #[test]
    fn an_error_callback_reads_the_way_the_web_sign_in_page_does() {
        for (code, line) in [
            ("identity.oauth.denied", catalog::EMAIL_PROVIDER_DENIED),
            (
                "identity.oauth.state-invalid",
                catalog::EMAIL_PROVIDER_EXPIRED,
            ),
            (
                "identity.oauth.email-in-use",
                catalog::EMAIL_PROVIDER_EMAIL_IN_USE,
            ),
            (
                "identity.oauth.sso-required",
                catalog::EMAIL_SSO_REQUIRED_SOCIAL,
            ),
            (
                "identity.sso.not-provisioned",
                catalog::EMAIL_SSO_NOT_PROVISIONED,
            ),
            (
                "identity.oauth.not-linked",
                catalog::EMAIL_PROVIDER_NOT_LINKED,
            ),
            ("identity.native.cancelled", copy::CANCELLED),
            // A code nobody knows reads as a plain failure, never as the code.
            ("identity.oauth.failed", catalog::EMAIL_PROVIDER_FAILED),
            ("whatever.else", catalog::EMAIL_PROVIDER_FAILED),
        ] {
            let mut form = SignInForm::default();
            form.waiting(Via::Provider(Provider::Google));
            form.callback_failed(code);
            assert_eq!(form.failure, Some(Failure::Browser(line)), "{code}");
            assert_eq!(form.step, Step::Email);
            assert_eq!(form.via, None);
        }
        let mut form = SignInForm::default();
        form.waiting(Via::Company);
        form.callback_failed("something.new");
        assert_eq!(
            form.failure,
            Some(Failure::Browser(catalog::EMAIL_SSO_FAILED))
        );
    }

    #[test]
    fn cancel_returns_to_the_email_but_not_while_the_code_is_traded() {
        let mut form = SignInForm::default();
        form.waiting(Via::Provider(Provider::Microsoft));
        form.begin_exchange();
        assert!(!form.cancel());
        assert_eq!(form.step, Step::Waiting);
        form.loading = false;
        assert!(form.cancel());
        assert_eq!(
            (form.step, form.via, form.failure.clone()),
            (Step::Email, None, None)
        );
        assert!(!form.cancel(), "nothing to cancel on the email step");
    }

    #[test]
    fn the_wait_running_out_says_so_only_while_waiting() {
        let mut form = SignInForm::default();
        form.timed_out();
        assert_eq!(form.failure, None);
        form.waiting(Via::Company);
        form.timed_out();
        assert_eq!(
            (form.step, form.failure.clone()),
            (Step::Email, Some(Failure::TimedOut))
        );
    }

    #[test]
    fn the_company_button_needs_an_address_and_a_free_form() {
        let mut form = SignInForm::default();
        assert!(!form.begin_company("an@"));
        assert_eq!(form.failure, Some(Failure::InvalidEmail));
        assert!(form.begin_company("an@minhan.vn"));
        assert!(form.loading);
        assert!(!form.begin_company("an@minhan.vn"));
        form.started(
            Via::Company,
            Err(coded(ErrorKind::NotFound, catalog::codes::SSO_UNAVAILABLE)),
        );
        assert_eq!(
            form.failure,
            Some(Failure::Browser(catalog::EMAIL_SSO_UNAVAILABLE))
        );
        assert_eq!((form.step, form.loading), (Step::Email, false));
        assert!(form.begin_company("an@minhan.vn"));
        form.started(Via::Company, Ok(()));
        assert_eq!((form.step, form.via), (Step::Waiting, Some(Via::Company)));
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
            Locked(None),
            Locked(Some(30)),
            EmailUnconfirmed,
            SsoRefused,
            EnrollRequired,
            Network,
            Server,
            Browser(catalog::EMAIL_PROVIDER_FAILED),
            TimedOut,
            CodeWrong,
            CodeExpired,
            CodeInactive,
            CodeLocked(None),
            CodeLocked(Some(30)),
        ] {
            let message = f.message();
            assert!(!message.trim().is_empty(), "{f:?}");
            assert!(!message.contains("{{"), "{f:?}: {message}");
        }
    }
}
