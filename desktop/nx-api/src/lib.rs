//! Notrelix API: the generated client, the session and Keychain vault on top of it, the error parser, and the
//! runtime that drives them.
pub mod api;
pub mod board;
pub mod cache;
pub mod chat;
pub mod error;
pub mod generated;
pub mod home;
pub mod inbox;
pub mod keys;
pub mod native_flow;
pub mod runtime;
pub mod search;
pub mod secret;
pub mod session;
pub mod vault;

pub use api::{AccountScope, Api, LoginOutcome, NativeStart, Provider, SignInMethod, Workspace};
pub use error::{ApiError, ErrorKind};
pub use runtime::Runtime;
pub use secret::Secret;
pub use session::{Session, SessionUser, SignedOutReason, Snapshot, Status};

use std::time::Duration;

/// Header every native client sends. The backend answers with tokens in the body and no cookies.
pub const CLIENT_HEADER: &str = "X-Notrelix-Client";
pub const CLIENT_KIND: &str = "desktop";
/// The `api-version` header the generated client sends on every call.
pub const API_VERSION: &str = "v1";

/// A `reqwest` client that identifies itself as the desktop client on every request.
pub fn http_client() -> Result<reqwest::Client, reqwest::Error> {
    let mut headers = reqwest::header::HeaderMap::new();
    headers.insert(
        CLIENT_HEADER,
        reqwest::header::HeaderValue::from_static(CLIENT_KIND),
    );
    reqwest::Client::builder()
        .default_headers(headers)
        .connect_timeout(Duration::from_secs(15))
        .timeout(Duration::from_secs(30))
        .build()
}

/// The one way this crate writes a diagnostic line. It takes a `&'static str`, so a token (or anything else built
/// at run time) cannot reach a log through it.
pub(crate) fn note(message: &'static str) {
    eprintln!("notrelix: {message}");
}
