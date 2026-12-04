//! Scripted stand-ins for the backend, for the screenshot harness and UI tests. Nothing here runs in the app.
use crate::sign_in::{BoxFuture, SignInBackend};
use gpui_kit::App;
use nx_api::{ApiError, LoginOutcome, NativeStart, Provider, Secret, SignInMethod};
use std::{cell::RefCell, rc::Rc};

/// The flow id the scripted starts answer, which the callbacks of a test must carry back.
pub const FLOW_ID: &str = "flow-1";

/// Answers each call with a fixed result, or never answers (`hold`), which is how the loading state is held still.
#[derive(Clone)]
pub struct Scripted {
    pub identify: Result<SignInMethod, ApiError>,
    pub login: Result<LoginOutcome, ApiError>,
    /// A provider start: the address the browser opens.
    pub start_provider: Result<NativeStart, ApiError>,
    /// The company start: the address the browser opens.
    pub start_sso: Result<NativeStart, ApiError>,
    pub exchange: Result<LoginOutcome, ApiError>,
    pub verify_mfa: Result<LoginOutcome, ApiError>,
    pub hold: bool,
    /// Every call made, as `identify:<email>`, `login:<email>:<password>`, `start_provider:<slug>`, `start_sso:<email>`, `open:<url>`,
    /// `exchange` or `verify_mfa:<code>`. Secrets (the verifier, the challenge) are never recorded.
    pub calls: Rc<RefCell<Vec<String>>>,
    /// The PKCE challenge of the last browser start, which a test checks against what the page was opened with.
    pub challenge: Rc<RefCell<Option<String>>>,
}

impl Default for Scripted {
    fn default() -> Self {
        Self {
            identify: Ok(SignInMethod::Password),
            login: Ok(LoginOutcome::SignedIn),
            start_provider: Ok(NativeStart {
                url: "https://idp.example.test/provider".to_owned(),
                flow_id: Some(FLOW_ID.to_owned()),
            }),
            start_sso: Ok(NativeStart {
                url: "https://idp.example.test/authorize".to_owned(),
                flow_id: Some(FLOW_ID.to_owned()),
            }),
            exchange: Ok(LoginOutcome::SignedIn),
            verify_mfa: Ok(LoginOutcome::SignedIn),
            hold: false,
            calls: Rc::default(),
            challenge: Rc::default(),
        }
    }
}

impl Scripted {
    fn answer<T: Clone + 'static>(&self, answer: &T) -> BoxFuture<T> {
        let (answer, hold) = (answer.clone(), self.hold);
        Box::pin(async move {
            if hold {
                std::future::pending::<()>().await;
            }
            answer
        })
    }

    fn record(&self, call: String) {
        self.calls.borrow_mut().push(call);
    }
}

impl SignInBackend for Scripted {
    fn identify(&self, email: String) -> BoxFuture<Result<SignInMethod, ApiError>> {
        self.record(format!("identify:{email}"));
        self.answer(&self.identify)
    }

    fn login(&self, email: String, password: String) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        self.record(format!("login:{email}:{password}"));
        self.answer(&self.login)
    }

    fn start_provider(
        &self,
        provider: Provider,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>> {
        self.record(format!("start_provider:{}", provider.slug()));
        *self.challenge.borrow_mut() = Some(challenge);
        self.answer(&self.start_provider)
    }

    fn start_sso(
        &self,
        email: String,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>> {
        self.record(format!("start_sso:{email}"));
        *self.challenge.borrow_mut() = Some(challenge);
        self.answer(&self.start_sso)
    }

    fn exchange(&self, _: Secret, _: Secret) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        self.record("exchange".to_owned());
        self.answer(&self.exchange)
    }

    fn verify_mfa(&self, _: Secret, code: String) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        self.record(format!("verify_mfa:{code}"));
        self.answer(&self.verify_mfa)
    }

    /// Records the address instead of opening a browser.
    fn open_url(&self, url: &str, _: &mut App) {
        self.record(format!("open:{url}"));
    }
}
