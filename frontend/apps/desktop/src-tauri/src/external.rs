//! Links that leave the app open in the system browser, and only http(s) ones: the page can ask for a URL but never
//! for a file, a custom scheme or another app.

use tauri::AppHandle;
use tauri_plugin_opener::OpenerExt;
use url::Url;

const MAX_URL_BYTES: usize = 2048;

#[derive(Debug, PartialEq, Eq, serde::Serialize)]
#[serde(rename_all = "camelCase", tag = "kind")]
pub enum ExternalUrlError {
    Invalid { message: String },
    Unavailable { message: String },
}

fn invalid(message: &str) -> ExternalUrlError {
    ExternalUrlError::Invalid {
        message: message.to_owned(),
    }
}

pub fn validate_external_url(raw: &str) -> Result<Url, ExternalUrlError> {
    if raw.len() > MAX_URL_BYTES {
        return Err(invalid("The link is too long."));
    }
    let url = Url::parse(raw).map_err(|_| invalid("The link is not a valid URL."))?;
    if !matches!(url.scheme(), "http" | "https") {
        return Err(invalid("Only http and https links open outside the app."));
    }
    if url.host_str().unwrap_or("").is_empty() {
        return Err(invalid("The link has no host."));
    }
    if !url.username().is_empty() || url.password().is_some() {
        return Err(invalid("The link must not carry credentials."));
    }
    Ok(url)
}

#[tauri::command]
pub fn open_external(app: AppHandle, url: String) -> Result<(), ExternalUrlError> {
    let url = validate_external_url(&url)?;
    app.opener()
        .open_url(url.as_str(), None::<&str>)
        .map_err(|error| ExternalUrlError::Unavailable {
            message: error.to_string(),
        })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn accepts_http_and_https_links() {
        assert_eq!(
            validate_external_url("https://notrelix.me/docs?a=1#x")
                .unwrap()
                .as_str(),
            "https://notrelix.me/docs?a=1#x"
        );
        assert!(validate_external_url("http://localhost:5173/").is_ok());
    }

    #[test]
    fn refuses_every_other_scheme() {
        for bad in [
            "file:///etc/passwd",
            "javascript:alert(1)",
            "data:text/html,<b>x</b>",
            "notrelix://open/board/1",
            "ftp://example.com/x",
            "mailto:a@b.c",
            "ssh://example.com",
            "tel:+84123456789",
        ] {
            assert!(validate_external_url(bad).is_err(), "{bad}");
        }
    }

    #[test]
    fn refuses_malformed_empty_and_hostless_links() {
        for bad in ["", "not a url", "/relative/path", "https://"] {
            assert!(validate_external_url(bad).is_err(), "{bad}");
        }
    }

    #[test]
    fn refuses_credentials_in_the_link() {
        assert!(validate_external_url("https://user:pw@example.com/").is_err());
        assert!(validate_external_url("https://user@example.com/").is_err());
    }

    #[test]
    fn refuses_an_oversized_link() {
        let long = format!("https://example.com/{}", "a".repeat(MAX_URL_BYTES));
        assert!(validate_external_url(&long).is_err());
    }

    #[test]
    fn the_scheme_check_is_case_insensitive_by_parsing_not_by_string_matching() {
        assert!(validate_external_url("HTTPS://example.com").is_ok());
        assert!(validate_external_url("JaVaScRiPt:alert(1)").is_err());
    }
}
