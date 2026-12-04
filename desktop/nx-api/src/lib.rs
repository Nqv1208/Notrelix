//! Notrelix API: the generated client, the runtime that drives it, and the layers on top of both.
pub mod generated;
pub mod runtime;

pub use runtime::Runtime;

/// Header every native client sends. The backend answers with tokens in the body and no cookies.
pub const CLIENT_HEADER: &str = "X-Notrelix-Client";
pub const CLIENT_KIND: &str = "desktop";

/// A `reqwest` client that identifies itself as the desktop client on every request.
pub fn http_client() -> Result<reqwest::Client, reqwest::Error> {
    let mut headers = reqwest::header::HeaderMap::new();
    headers.insert(
        CLIENT_HEADER,
        reqwest::header::HeaderValue::from_static(CLIENT_KIND),
    );
    reqwest::Client::builder().default_headers(headers).build()
}
