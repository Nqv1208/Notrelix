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

/// Dev default: the gateway that serves the web app beside the API.
const DEFAULT_WEB_URL: &str = "http://localhost:3080";

/// The web app's origin, for the pages the desktop opens in the browser (forgot password, sign up).
pub fn web_url() -> String {
    std::env::var("NOTRELIX_WEB_URL")
        .ok()
        .or_else(|| option_env!("NOTRELIX_WEB_URL").map(str::to_owned))
        .filter(|url| !url.trim().is_empty())
        .unwrap_or_else(|| DEFAULT_WEB_URL.to_owned())
        .trim_end_matches('/')
        .to_owned()
}

/// The web page where a person resets the password; `email` is filled in when known.
pub fn forgot_password_url(email: &str) -> String {
    page_url("/forgot-password", &[("email", email)])
}

/// The web page where a person creates an account.
pub fn sign_up_url() -> String {
    page_url("/sign-up", &[])
}

fn page_url(path: &str, query: &[(&str, &str)]) -> String {
    let base = web_url();
    let Ok(mut url) = reqwest::Url::parse(&format!("{base}{path}")) else {
        return format!("{base}{path}");
    };
    for (key, value) in query.iter().filter(|(_, v)| !v.is_empty()) {
        url.query_pairs_mut().append_pair(key, value);
    }
    url.into()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_web_pages_are_the_web_apps_real_routes() {
        let base = web_url();
        assert_eq!(sign_up_url(), format!("{base}/sign-up"));
        assert_eq!(forgot_password_url(""), format!("{base}/forgot-password"));
        assert_eq!(
            forgot_password_url("an+x@minhan.vn"),
            format!("{base}/forgot-password?email=an%2Bx%40minhan.vn")
        );
    }
}
