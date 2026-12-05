//! Security rules: no token in `Debug`/`Display` output, no raw logging in the crate. (Refresh reuse and refusal
//! signing out are in `session.rs`, next to the flows they belong to.)
use nx_api::{
    Api, ApiError, Secret,
    session::{Session, Tokens},
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::json;
use std::{fs, path::Path, sync::Arc};
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{method, path},
};

const ACCESS: &str = "ACCESS-TOKEN-do-not-leak";
const REFRESH: &str = "REFRESH-TOKEN-do-not-leak";

fn assert_clean(what: &str, text: &str) {
    assert!(
        !text.contains(ACCESS),
        "{what} leaks the access token: {text}"
    );
    assert!(
        !text.contains(REFRESH),
        "{what} leaks the refresh token: {text}"
    );
}

#[test]
fn a_secret_formats_as_a_placeholder() {
    let secret = Secret::new(ACCESS);
    assert_clean("Debug", &format!("{secret:?}"));
    assert_clean("pretty Debug", &format!("{secret:#?}"));
    assert_eq!(secret.expose(), ACCESS);
}

#[test]
fn tokens_hold_secrets_that_do_not_print() {
    let tokens = Tokens {
        access: Secret::new(ACCESS),
        refresh: Secret::new(REFRESH),
        user: None,
    };
    assert_clean("Tokens", &format!("{tokens:?} {tokens:#?}"));
}

#[tokio::test]
async fn a_signed_in_session_and_api_print_no_token_and_neither_does_an_error() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/login"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "accessToken": ACCESS, "refreshToken": REFRESH,
            "user": {"id": "01a19d73-97cc-76c2-8b1e-7cf9459fe4f5", "email": "a@b.vn", "name": "A"}
        })))
        .mount(&server)
        .await;
    Mock::given(method("GET"))
        .and(path("/api/v1/auth/bootstrap"))
        .respond_with(
            ResponseTemplate::new(500).set_body_json(json!({"detail": "boom", "errorCode": "x.y"})),
        )
        .mount(&server)
        .await;
    let vault = Arc::new(Vault::new(Box::new(MemoryStore::default())));
    let api = Api::new(
        &server.uri(),
        tokio::runtime::Handle::current(),
        vault,
        Arc::new(AlwaysLaunched),
    )
    .unwrap();
    api.login("a@b.vn", "pw").await.unwrap();

    let session: &Session = api.session();
    assert_clean("Session", &format!("{session:?} {session:#?}"));
    assert_clean("Snapshot", &format!("{:?}", session.snapshot()));
    assert_clean("Api", &format!("{api:?} {api:#?}"));
    let error: ApiError = api.bootstrap().await.unwrap_err();
    assert_clean("ApiError", &format!("{error} {error:?}"));
}

/// Every diagnostic line goes through `note`, which takes a `&'static str`: a token cannot be built into it.
/// This guards the other door, a raw print or log macro added elsewhere.
#[test]
fn nothing_in_the_crate_logs_through_a_raw_macro() {
    let src = Path::new(env!("CARGO_MANIFEST_DIR")).join("src");
    let mut offenders = Vec::new();
    for entry in fs::read_dir(&src).unwrap().flatten() {
        let path = entry.path();
        if path.extension().is_none_or(|e| e != "rs") {
            continue;
        }
        let text = fs::read_to_string(&path).unwrap();
        // Only the part before the test module counts.
        let code = text.split("#[cfg(test)]").next().unwrap_or("");
        for (n, line) in code.lines().enumerate() {
            let line = line.trim();
            let is_comment = line.starts_with("//");
            let raw = [
                "println!",
                "eprintln!",
                "print!(",
                "eprint!(",
                "dbg!",
                "tracing::",
                "log::",
            ]
            .iter()
            .any(|m| line.contains(m));
            if raw && !is_comment && !line.contains("eprintln!(\"notrelix: {message}\")") {
                offenders.push(format!("{}:{}: {line}", path.display(), n + 1));
            }
        }
    }
    assert!(
        offenders.is_empty(),
        "raw logging found:\n{}",
        offenders.join("\n")
    );
}
