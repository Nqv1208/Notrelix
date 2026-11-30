//! `notrelix://` links: accepted only with that scheme and a bounded size, then handed to the page as an event.
//! The page decides what a link means; the shell never acts on its content.

use tauri::{AppHandle, Emitter, Manager};
use url::Url;

pub const SCHEME: &str = "notrelix";
/// The event the page listens to (`@tauri-apps/api/event`); its payload is the validated URL string.
pub const EVENT: &str = "deep-link";
const MAX_URL_BYTES: usize = 2048;

/// The URL when `raw` is a well-formed `notrelix://` link, else None.
pub fn accept_deep_link(raw: &str) -> Option<String> {
    if raw.len() > MAX_URL_BYTES {
        return None;
    }
    let url = Url::parse(raw).ok()?;
    (url.scheme() == SCHEME && url.username().is_empty() && url.password().is_none())
        .then(|| url.to_string())
}

/// Brings the main window forward (a second launch or a link click) and unminimizes it.
pub fn focus_main_window(app: &AppHandle) {
    if let Some(window) = app.get_webview_window("main") {
        let _ = window.unminimize();
        let _ = window.show();
        let _ = window.set_focus();
    }
}

pub fn forward(app: &AppHandle, raw: &str) {
    if let Some(url) = accept_deep_link(raw) {
        focus_main_window(app);
        let _ = app.emit_to("main", EVENT, url);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn accepts_a_notrelix_link() {
        assert_eq!(
            accept_deep_link("notrelix://open/board/42?x=1").as_deref(),
            Some("notrelix://open/board/42?x=1")
        );
    }

    #[test]
    fn refuses_other_schemes_and_malformed_input() {
        for bad in [
            "https://notrelix.me",
            "file:///etc/passwd",
            "javascript:alert(1)",
            "notrelix",
            "",
            "://x",
        ] {
            assert_eq!(accept_deep_link(bad), None, "{bad}");
        }
    }

    #[test]
    fn refuses_credentials_and_oversized_links() {
        assert_eq!(accept_deep_link("notrelix://u:p@host/x"), None);
        let long = format!("notrelix://open/{}", "a".repeat(MAX_URL_BYTES));
        assert_eq!(accept_deep_link(&long), None);
    }
}
