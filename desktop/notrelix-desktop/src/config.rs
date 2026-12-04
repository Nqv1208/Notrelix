//! Where the app finds the API. The dev stack publishes the backend on port 8000.

/// Dev default. Override at run time with `NOTRELIX_API_URL`, or at build time with the same variable.
const DEFAULT_API_URL: &str = "http://localhost:8000";

/// The API origin (no path): every generated call adds `/api/v1/...`.
pub fn api_url() -> String {
    std::env::var("NOTRELIX_API_URL")
        .ok()
        .or_else(|| option_env!("NOTRELIX_API_URL").map(str::to_owned))
        .filter(|url| !url.trim().is_empty())
        .unwrap_or_else(|| DEFAULT_API_URL.to_owned())
        .trim_end_matches('/')
        .to_owned()
}
