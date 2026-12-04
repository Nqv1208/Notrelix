//! Scripted stand-ins for the backend, for the screenshot harness and UI tests. Nothing here runs in the app.
use crate::sign_in::{BoxFuture, SignInBackend};
use nx_api::{ApiError, LoginOutcome, SignInMethod};
use std::{cell::RefCell, rc::Rc};

/// Answers each call with a fixed result, or never answers (`hold`), which is how the loading state is held still.
#[derive(Clone)]
pub struct Scripted {
    pub identify: Result<SignInMethod, ApiError>,
    pub login: Result<LoginOutcome, ApiError>,
    pub hold: bool,
    /// Every call made, as `identify:<email>` or `login:<email>:<password>`.
    pub calls: Rc<RefCell<Vec<String>>>,
}

impl Default for Scripted {
    fn default() -> Self {
        Self {
            identify: Ok(SignInMethod::Password),
            login: Ok(LoginOutcome::SignedIn),
            hold: false,
            calls: Rc::default(),
        }
    }
}

impl SignInBackend for Scripted {
    fn identify(&self, email: String) -> BoxFuture<Result<SignInMethod, ApiError>> {
        self.calls.borrow_mut().push(format!("identify:{email}"));
        let (answer, hold) = (self.identify.clone(), self.hold);
        Box::pin(async move {
            if hold {
                std::future::pending::<()>().await;
            }
            answer
        })
    }

    fn login(&self, email: String, password: String) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        self.calls
            .borrow_mut()
            .push(format!("login:{email}:{password}"));
        let (answer, hold) = (self.login.clone(), self.hold);
        Box::pin(async move {
            if hold {
                std::future::pending::<()>().await;
            }
            answer
        })
    }
}
