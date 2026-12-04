//! The native hand-off against a mock server: starting a provider or company sign-in, trading the browser's code
//! for the session, and the second step. No assertion depends on elapsed time.
use nx_api::{
    Api, ErrorKind, LoginOutcome, Provider, Secret, Status,
    native_flow::{Pkce, RETURN_URI},
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::sync::Arc;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{body_json, header, method, path},
};

const USER_ID: &str = "01a19d73-97cc-76c2-8b1e-7cf9459fe4f5";
const CODE: &str = "k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs";
const VERIFIER: &str = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";

fn api(server: &MockServer, store: &MemoryStore) -> Api {
    let vault = Arc::new(Vault::new(Box::new(store.clone())));
    Api::new(
        &server.uri(),
        tokio::runtime::Handle::current(),
        vault,
        Arc::new(AlwaysLaunched),
    )
    .expect("api")
}

fn session_body() -> Value {
    json!({
        "accessToken": "access-1",
        "refreshToken": "refresh-1",
        "accessTokenExpiresAt": "2026-12-04T03:56:30Z",
        "refreshTokenExpiresAt": "2027-01-03T02:56:30Z",
        "user": { "id": USER_ID, "email": "demo@notrelix.com", "name": "demo", "emailConfirmed": true },
        "mfaRequired": false
    })
}

fn mfa_body() -> Value {
    json!({
        "mfaRequired": true,
        "mfaChallengeToken": "challenge-1",
        "mfaMethod": "totp",
        "mfaExpiresAt": "2026-12-04T03:56:30Z"
    })
}

fn problem(status: u16, code: &str) -> ResponseTemplate {
    ResponseTemplate::new(status)
        .insert_header("content-type", "application/problem+json")
        .set_body_json(json!({ "title": "Refused", "status": status, "detail": "english detail", "errorCode": code }))
}

async fn mock_exchange(server: &MockServer, answer: ResponseTemplate) {
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/native/exchange"))
        .and(header("X-Notrelix-Client", "desktop"))
        .and(body_json(json!({ "code": CODE, "codeVerifier": VERIFIER })))
        .respond_with(answer)
        .mount(server)
        .await;
}

#[tokio::test]
async fn the_provider_start_is_a_post_by_the_app_and_answers_the_address_to_open() {
    let server = MockServer::start().await;
    let pkce = Pkce::from_verifier(VERIFIER);
    for (provider, slug) in [
        (Provider::GitHub, "github"),
        (Provider::Google, "google"),
        (Provider::Microsoft, "microsoft"),
    ] {
        Mock::given(method("POST"))
            .and(path(format!("/api/v1/auth/oauth/{slug}/start")))
            .and(header("X-Notrelix-Client", "desktop"))
            .and(body_json(json!({
                "codeChallenge": pkce.challenge(),
                "returnUri": RETURN_URI
            })))
            .respond_with(ResponseTemplate::new(200).set_body_json(
                json!({ "authorizeUrl": format!("https://api.example.test/confirm/{slug}"), "flowId": format!("flow-{slug}") }),
            ))
            .mount(&server)
            .await;
        let api = api(&server, &MemoryStore::default());
        let url = api
            .start_provider(provider, pkce.challenge())
            .await
            .expect("started");
        assert_eq!(url.url, format!("https://api.example.test/confirm/{slug}"));
        assert_eq!(url.flow_id, format!("flow-{slug}"));
    }
}

#[tokio::test]
async fn a_start_that_answers_no_address_or_is_refused_is_an_error() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/oauth/github/start"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({})))
        .mount(&server)
        .await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/oauth/google/start"))
        .respond_with(problem(400, "identity.oauth.provider-unavailable"))
        .mount(&server)
        .await;
    let api = api(&server, &MemoryStore::default());
    let error = api
        .start_provider(Provider::GitHub, "c")
        .await
        .expect_err("no address");
    assert_eq!(error.kind, ErrorKind::Unexpected);
    let error = api
        .start_provider(Provider::Google, "c")
        .await
        .expect_err("refused");
    assert_eq!(
        error.code.as_deref(),
        Some("identity.oauth.provider-unavailable")
    );
}

#[tokio::test]
async fn the_company_start_posts_the_challenge_and_answers_the_provider_address() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/sso/start"))
        .and(header("X-Notrelix-Client", "desktop"))
        .and(body_json(json!({
            "email": "an@minhan.vn",
            "codeChallenge": "challenge-43",
            "returnUri": RETURN_URI
        })))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(
                json!({ "authorizeUrl": "https://idp.example.test/authorize?state=s", "flowId": "flow-sso" }),
            ),
        )
        .mount(&server)
        .await;
    let api = api(&server, &MemoryStore::default());
    let url = api
        .start_sso("an@minhan.vn", "challenge-43")
        .await
        .expect("started");
    assert_eq!(url.url, "https://idp.example.test/authorize?state=s");
    assert_eq!(url.flow_id, "flow-sso");
}

#[tokio::test]
async fn an_address_that_cannot_sign_in_through_a_company_is_unavailable() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/sso/start"))
        .respond_with(problem(404, "identity.sso.unavailable"))
        .mount(&server)
        .await;
    let api = api(&server, &MemoryStore::default());
    let error = api
        .start_sso("an@minhan.vn", "c")
        .await
        .expect_err("refused");
    assert_eq!(error.kind, ErrorKind::NotFound);
    assert_eq!(error.code.as_deref(), Some("identity.sso.unavailable"));
}

#[tokio::test]
async fn the_exchange_opens_the_session_and_keeps_the_refresh_token() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    mock_exchange(
        &server,
        ResponseTemplate::new(200).set_body_json(session_body()),
    )
    .await;
    let api = api(&server, &store);
    let outcome = api
        .exchange(&Secret::new(CODE), &Secret::new(VERIFIER))
        .await
        .expect("exchanged");
    assert_eq!(outcome, LoginOutcome::SignedIn);
    assert_eq!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(store.peek().as_deref(), Some("refresh-1"));
}

#[tokio::test]
async fn an_exchange_that_needs_a_second_step_opens_no_session() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    mock_exchange(
        &server,
        ResponseTemplate::new(200).set_body_json(mfa_body()),
    )
    .await;
    let api = api(&server, &store);
    let outcome = api
        .exchange(&Secret::new(CODE), &Secret::new(VERIFIER))
        .await
        .expect("exchanged");
    assert_eq!(
        outcome,
        LoginOutcome::MfaRequired {
            challenge: Secret::new("challenge-1")
        }
    );
    assert_ne!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(store.peek(), None, "nothing is kept before the code");
}

#[tokio::test]
async fn the_code_completes_the_second_step_and_opens_the_session() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/mfa/verify"))
        .and(header("X-Notrelix-Client", "desktop"))
        .and(body_json(
            json!({ "challengeToken": "challenge-1", "code": "123456" }),
        ))
        .respond_with(ResponseTemplate::new(200).set_body_json(session_body()))
        .mount(&server)
        .await;
    let api = api(&server, &store);
    let outcome = api
        .verify_mfa(&Secret::new("challenge-1"), "123456")
        .await
        .expect("verified");
    assert_eq!(outcome, LoginOutcome::SignedIn);
    assert_eq!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(store.peek().as_deref(), Some("refresh-1"));
}

#[tokio::test]
async fn a_recovery_code_goes_to_the_same_endpoint() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/mfa/verify"))
        .and(body_json(
            json!({ "challengeToken": "challenge-1", "code": "ABCD-EFGH-IJKL" }),
        ))
        .respond_with(ResponseTemplate::new(200).set_body_json(session_body()))
        .mount(&server)
        .await;
    let api = api(&server, &MemoryStore::default());
    let outcome = api
        .verify_mfa(&Secret::new("challenge-1"), "ABCD-EFGH-IJKL")
        .await
        .expect("verified");
    assert_eq!(outcome, LoginOutcome::SignedIn);
}

#[tokio::test]
async fn a_wrong_code_a_spent_challenge_and_too_many_tries_are_told_apart() {
    for (answer, kind, code, retry_after) in [
        (
            problem(400, "identity.mfa.invalid-code"),
            ErrorKind::Validation,
            "identity.mfa.invalid-code",
            None,
        ),
        (
            problem(409, "identity.mfa.challenge-invalid"),
            ErrorKind::Conflict,
            "identity.mfa.challenge-invalid",
            None,
        ),
        (
            problem(429, "identity.auth.too-many-attempts").insert_header("Retry-After", "45"),
            ErrorKind::TooManyAttempts,
            "identity.auth.too-many-attempts",
            Some(45),
        ),
    ] {
        let server = MockServer::start().await;
        let store = MemoryStore::default();
        Mock::given(method("POST"))
            .and(path("/api/v1/auth/mfa/verify"))
            .respond_with(answer)
            .mount(&server)
            .await;
        let api = api(&server, &store);
        let error = api
            .verify_mfa(&Secret::new("challenge-1"), "000000")
            .await
            .expect_err("refused");
        assert_eq!(error.kind, kind, "{code}");
        assert_eq!(error.code.as_deref(), Some(code));
        assert_eq!(error.retry_after, retry_after);
        assert_ne!(api.session().snapshot().status, Status::SignedIn);
        assert_eq!(store.peek(), None, "a refused code keeps nothing");
    }
}

#[tokio::test]
async fn a_refused_exchange_carries_the_native_code_and_opens_no_session() {
    for code in [
        "identity.native.code-invalid",
        "identity.native.verifier-invalid",
        "identity.native.client-mismatch",
    ] {
        let server = MockServer::start().await;
        mock_exchange(&server, problem(401, code)).await;
        let api = api(&server, &MemoryStore::default());
        let error = api
            .exchange(&Secret::new(CODE), &Secret::new(VERIFIER))
            .await
            .expect_err("refused");
        assert_eq!(error.kind, ErrorKind::Unauthorized, "{code}");
        assert_eq!(error.code.as_deref(), Some(code));
        assert_ne!(api.session().snapshot().status, Status::SignedIn);
    }
}

#[tokio::test]
async fn a_second_step_answer_without_a_challenge_is_an_error_not_a_session() {
    let server = MockServer::start().await;
    mock_exchange(
        &server,
        ResponseTemplate::new(200).set_body_json(json!({ "mfaRequired": true })),
    )
    .await;
    let api = api(&server, &MemoryStore::default());
    let error = api
        .exchange(&Secret::new(CODE), &Secret::new(VERIFIER))
        .await
        .expect_err("no challenge");
    assert_eq!(error.kind, ErrorKind::Unexpected);
}

#[tokio::test]
async fn neither_the_code_the_verifier_nor_the_challenge_shows_in_an_error() {
    let server = MockServer::start().await;
    mock_exchange(&server, problem(401, "identity.native.code-invalid")).await;
    let api = api(&server, &MemoryStore::default());
    let error = api
        .exchange(&Secret::new(CODE), &Secret::new(VERIFIER))
        .await
        .expect_err("refused");
    let shown = format!("{error:?} {error}");
    assert!(
        !shown.contains(CODE) && !shown.contains(VERIFIER),
        "{shown}"
    );
}

#[tokio::test]
async fn a_start_that_answers_an_address_but_no_flow_id_is_an_error() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/oauth/github/start"))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(
                json!({ "authorizeUrl": "https://api.example.test/confirm/github" }),
            ),
        )
        .mount(&server)
        .await;
    let api = api(&server, &MemoryStore::default());
    let error = api
        .start_provider(Provider::GitHub, "c")
        .await
        .expect_err("no flow id");
    assert_eq!(error.kind, ErrorKind::Unexpected);
}
