//! The session against a mock server: sign-in, restore, refresh, replay, single flight, and the ways a session ends.
//! No assertion depends on elapsed time; every wait is on a response or a count.
use nx_api::{
    Api, ApiError, ErrorKind, LoginOutcome, Secret, SignInMethod, SignedOutReason, Status,
    vault::{AlwaysLaunched, FirstLaunch, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::{io, sync::Arc, time::Duration};
use wiremock::{
    Mock, MockServer, Request, ResponseTemplate,
    matchers::{body_json, header, method, path},
};

const USER_ID: &str = "01a19d73-97cc-76c2-8b1e-7cf9459fe4f5";

fn api_with(base: &str, store: &MemoryStore, first_launch: Arc<dyn FirstLaunch>) -> Api {
    let vault = Arc::new(Vault::new(Box::new(store.clone())));
    Api::new(base, tokio::runtime::Handle::current(), vault, first_launch).expect("api")
}

fn api(server: &MockServer, store: &MemoryStore) -> Api {
    api_with(&server.uri(), store, Arc::new(AlwaysLaunched))
}

/// An origin nothing listens on: the port was free a moment ago and nobody has taken it since.
fn closed_origin() -> String {
    let listener = std::net::TcpListener::bind("127.0.0.1:0").expect("bind");
    let origin = format!("http://{}", listener.local_addr().expect("address"));
    drop(listener);
    origin
}

fn session_body(access: &str, refresh: &str) -> Value {
    json!({
        "expiresAt": "2026-12-04T03:56:30Z",
        "accessToken": access,
        "accessTokenExpiresAt": "2026-12-04T03:56:30Z",
        "refreshToken": refresh,
        "refreshTokenExpiresAt": "2027-01-03T02:56:30Z",
        "user": { "id": USER_ID, "email": "demo@notrelix.com", "name": "demo", "avatarUrl": null, "emailConfirmed": true },
        "workspaceProvisioning": "pending",
        "mfaRequired": false
    })
}

fn bootstrap_body() -> Value {
    json!({
        "user": { "id": USER_ID, "email": "demo@notrelix.com", "name": "demo", "emailConfirmed": true },
        "accountId": "c0a8a6f2-3f4b-4d57-9d3e-6f1c6f0c9a22",
        "workspaces": [{ "id": "7d3b2f0e-0c1a-4a6e-8f0d-1f6f5d0f3b11", "name": "Minh An Group", "slug": "minh-an", "accountId": "c0a8a6f2-3f4b-4d57-9d3e-6f1c6f0c9a22" }],
        "personalWorkspace": { "status": "ready" }
    })
}

fn problem(status: u16, code: &str, detail: &str) -> ResponseTemplate {
    ResponseTemplate::new(status)
        .insert_header("content-type", "application/problem+json")
        .set_body_json(json!({ "title": "Unauthorized", "status": status, "detail": detail, "errorCode": code }))
}

async fn mock_login(server: &MockServer, access: &str, refresh: &str) {
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/login"))
        .and(header("X-Notrelix-Client", "desktop"))
        .respond_with(ResponseTemplate::new(200).set_body_json(session_body(access, refresh)))
        .mount(server)
        .await;
}

async fn mock_bootstrap_for(server: &MockServer, access: &str) {
    Mock::given(method("GET"))
        .and(path("/api/v1/auth/bootstrap"))
        .and(header("authorization", format!("Bearer {access}").as_str()))
        .respond_with(ResponseTemplate::new(200).set_body_json(bootstrap_body()))
        .mount(server)
        .await;
}

async fn mock_bootstrap_stale(server: &MockServer, access: &str) {
    Mock::given(method("GET"))
        .and(path("/api/v1/auth/bootstrap"))
        .and(header("authorization", format!("Bearer {access}").as_str()))
        .respond_with(problem(401, "auth.unauthorized", "Expired"))
        .mount(server)
        .await;
}

async fn requests_to(server: &MockServer, route: &str) -> Vec<Request> {
    server
        .received_requests()
        .await
        .unwrap_or_default()
        .into_iter()
        .filter(|r| r.url.path() == route)
        .collect()
}

async fn signed_in(server: &MockServer, store: &MemoryStore) -> Api {
    mock_login(server, "access-1", "refresh-1").await;
    let api = api(server, store);
    assert_eq!(
        api.login("demo@notrelix.com", "pw").await.unwrap(),
        LoginOutcome::SignedIn
    );
    api
}

// --- sign-in -------------------------------------------------------------------------------------------------

#[tokio::test]
async fn identify_tells_password_from_company_sso() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/identify"))
        .and(body_json(json!({"email": "demo@notrelix.com"})))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(json!({"method": "password", "sso": null})),
        )
        .mount(&server)
        .await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/identify"))
        .and(body_json(json!({"email": "an@minhan.vn"})))
        .respond_with(ResponseTemplate::new(200).set_body_json(
            json!({"method": "sso", "sso": {"enforced": true, "orgName": "Minh An", "provider": "oidc"}}),
        ))
        .mount(&server)
        .await;
    let api = api(&server, &MemoryStore::default());
    assert_eq!(
        api.identify("demo@notrelix.com").await.unwrap(),
        SignInMethod::Password
    );
    assert_eq!(
        api.identify("an@minhan.vn").await.unwrap(),
        SignInMethod::Sso {
            org_name: Some("Minh An".into()),
            provider_label: None,
            enforced: true,
        }
    );
}

#[tokio::test]
async fn login_opens_the_session_and_keeps_only_the_refresh_token_in_the_vault() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    let api = signed_in(&server, &store).await;

    let snapshot = api.session().snapshot();
    assert_eq!(snapshot.status, Status::SignedIn);
    assert_eq!(
        snapshot.user.map(|u| u.email),
        Some("demo@notrelix.com".into())
    );
    assert_eq!(store.peek().as_deref(), Some("refresh-1"));
    assert!(api.session().access_token_present());
}

#[tokio::test]
async fn wrong_credentials_are_a_typed_error_and_open_nothing() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/login"))
        .respond_with(problem(
            401,
            "identity.auth.invalid-credentials",
            "Invalid email or password",
        ))
        .mount(&server)
        .await;
    let store = MemoryStore::default();
    let api = api(&server, &store);

    let error = api.login("demo@notrelix.com", "wrong").await.unwrap_err();
    assert_eq!(error.kind, ErrorKind::InvalidCredentials);
    assert_eq!(error.status, Some(401));
    assert_eq!(error.message.as_deref(), Some("Invalid email or password"));
    assert_ne!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(store.peek(), None);
    // A 401 from login must not be mistaken for an expired session: no refresh was tried.
    assert!(
        requests_to(&server, "/api/v1/auth/refresh")
            .await
            .is_empty()
    );
}

#[tokio::test]
async fn a_second_step_is_reported_and_no_session_exists_yet() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/login"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "mfaRequired": true, "mfaChallengeToken": "challenge", "mfaMethod": "AuthenticatorApp",
            "mfaExpiresAt": "2026-12-04T03:56:30Z", "workspaceProvisioning": "pending"
        })))
        .mount(&server)
        .await;
    let store = MemoryStore::default();
    let api = api(&server, &store);
    assert_eq!(
        api.login("a@b.vn", "pw").await.unwrap(),
        LoginOutcome::MfaRequired {
            challenge: Secret::new("challenge")
        }
    );
    assert_ne!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(store.peek(), None);
}

#[tokio::test]
async fn an_unreachable_server_is_a_network_error() {
    let base = closed_origin();
    let api = api_with(&base, &MemoryStore::default(), Arc::new(AlwaysLaunched));
    let error = api.login("a@b.vn", "pw").await.unwrap_err();
    assert_eq!(error.kind, ErrorKind::Network);
}

#[tokio::test]
async fn bootstrap_reads_the_account_scope_with_the_bearer_token() {
    let server = MockServer::start().await;
    let api = signed_in(&server, &MemoryStore::default()).await;
    mock_bootstrap_for(&server, "access-1").await;

    let scope = api.bootstrap().await.unwrap();
    assert_eq!(scope.user.name, "demo");
    assert_eq!(scope.workspaces.len(), 1);
    assert_eq!(scope.workspaces[0].slug, "minh-an");
    assert_eq!(scope.personal_workspace_status.as_deref(), Some("ready"));
    assert!(scope.account_id.is_some());
}

// --- restore ---------------------------------------------------------------------------------------------------

#[tokio::test]
async fn with_nothing_in_the_keychain_restore_signs_out_without_a_request() {
    let server = MockServer::start().await;
    let api = api(&server, &MemoryStore::default());
    assert_eq!(api.session().snapshot().status, Status::Restoring);
    api.restore().await;
    let snapshot = api.session().snapshot();
    assert_eq!(
        (snapshot.status, snapshot.reason),
        (Status::SignedOut, None)
    );
    assert!(server.received_requests().await.unwrap().is_empty());
}

#[tokio::test]
async fn restore_rotates_the_stored_token_and_signs_in_silently() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .and(header("X-Notrelix-Client", "desktop"))
        .and(body_json(json!({"refreshToken": "stored"})))
        .respond_with(ResponseTemplate::new(200).set_body_json(session_body("access-2", "rotated")))
        .expect(1)
        .mount(&server)
        .await;
    let store = MemoryStore::default();
    store.set_for_test("stored");
    let api = api(&server, &store);

    api.restore().await;

    assert_eq!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(
        api.session().snapshot().user.map(|u| u.name),
        Some("demo".into())
    );
    assert_eq!(store.peek().as_deref(), Some("rotated"));
}

#[tokio::test]
async fn restore_with_a_refused_token_signs_out_and_clears_the_keychain() {
    let server = MockServer::start().await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(problem(
            401,
            "identity.auth.refresh-invalid",
            "Refresh token is invalid",
        ))
        .mount(&server)
        .await;
    let store = MemoryStore::default();
    store.set_for_test("revoked");
    let api = api(&server, &store);

    api.restore().await;

    let snapshot = api.session().snapshot();
    assert_eq!(
        (snapshot.status, snapshot.reason),
        (Status::SignedOut, Some(SignedOutReason::Expired))
    );
    assert_eq!(store.peek(), None);
}

#[tokio::test]
async fn restore_offline_keeps_the_session_and_the_token_for_the_next_try() {
    let base = closed_origin();
    let store = MemoryStore::default();
    store.set_for_test("stored");
    let api = api_with(&base, &store, Arc::new(AlwaysLaunched));

    api.restore().await;

    assert_eq!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(store.peek().as_deref(), Some("stored"));
    let error = api.bootstrap().await.unwrap_err();
    assert_eq!(
        error.kind,
        ErrorKind::Network,
        "offline must not look like a sign-out"
    );
}

struct FirstRun;
impl FirstLaunch for FirstRun {
    fn is_first_launch(&self) -> bool {
        true
    }
    fn mark_launched(&self) -> io::Result<()> {
        Ok(())
    }
}

#[tokio::test]
async fn a_token_left_in_the_keychain_by_a_deleted_install_is_wiped_not_used() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    store.set_for_test("from-an-old-install");
    let api = api_with(&server.uri(), &store, Arc::new(FirstRun));

    api.restore().await;

    assert_eq!(api.session().snapshot().status, Status::SignedOut);
    assert_eq!(store.peek(), None);
    assert!(server.received_requests().await.unwrap().is_empty());
}

// --- refresh and replay -----------------------------------------------------------------------------------------

#[tokio::test]
async fn an_expired_access_token_refreshes_once_and_the_call_is_replayed() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    let api = signed_in(&server, &store).await;
    mock_bootstrap_stale(&server, "access-1").await;
    mock_bootstrap_for(&server, "access-2").await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .and(body_json(json!({"refreshToken": "refresh-1"})))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(session_body("access-2", "refresh-2")),
        )
        .expect(1)
        .mount(&server)
        .await;

    let scope = api.bootstrap().await.unwrap();

    assert_eq!(scope.user.name, "demo");
    assert_eq!(store.peek().as_deref(), Some("refresh-2"));
    assert_eq!(api.session().snapshot().status, Status::SignedIn);
}

#[tokio::test]
async fn dropping_the_access_token_forces_a_refresh_before_the_next_call() {
    let server = MockServer::start().await;
    let api = signed_in(&server, &MemoryStore::default()).await;
    mock_bootstrap_for(&server, "access-2").await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(session_body("access-2", "refresh-2")),
        )
        .expect(1)
        .mount(&server)
        .await;

    api.session().forget_access_token();
    api.bootstrap().await.unwrap();
}

#[tokio::test]
async fn many_concurrent_401s_cause_exactly_one_refresh_then_every_call_replays() {
    const CALLS: usize = 8;
    let server = MockServer::start().await;
    let api = signed_in(&server, &MemoryStore::default()).await;
    mock_bootstrap_stale(&server, "access-1").await;
    mock_bootstrap_for(&server, "access-2").await;
    // The delay only widens the window in which the other calls queue behind the first; the assertions are counts.
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(
            ResponseTemplate::new(200)
                .set_delay(Duration::from_millis(150))
                .set_body_json(session_body("access-2", "refresh-2")),
        )
        .mount(&server)
        .await;

    let calls: Vec<_> = (0..CALLS)
        .map(|_| {
            let api = api.clone();
            tokio::spawn(async move { api.bootstrap().await })
        })
        .collect();
    for call in calls {
        assert!(call.await.unwrap().is_ok());
    }

    let refreshes = requests_to(&server, "/api/v1/auth/refresh").await;
    assert_eq!(
        refreshes.len(),
        1,
        "N concurrent 401s must share one refresh"
    );
    assert_eq!(api.session().snapshot().status, Status::SignedIn);
}

#[tokio::test]
async fn a_reused_or_revoked_refresh_token_signs_out_cleanly() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    let api = signed_in(&server, &store).await;
    mock_bootstrap_stale(&server, "access-1").await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(problem(
            401,
            "identity.auth.refresh-reused",
            "Refresh token was already used",
        ))
        .expect(1)
        .mount(&server)
        .await;
    let changes = api.session().subscribe();

    let error: ApiError = api.bootstrap().await.unwrap_err();

    assert!(error.is_unauthorized());
    let snapshot = api.session().snapshot();
    assert_eq!(
        (snapshot.status, snapshot.reason),
        (Status::SignedOut, Some(SignedOutReason::Expired))
    );
    assert_eq!(snapshot.user, None);
    assert!(!api.session().access_token_present());
    assert_eq!(store.peek(), None, "the Keychain item must be cleared");
    assert!(changes.has_changed().unwrap(), "the UI is told");
    // And it stays out: the next call neither refreshes nor revives the session.
    assert!(api.bootstrap().await.is_err());
    assert_eq!(requests_to(&server, "/api/v1/auth/refresh").await.len(), 1);
}

#[tokio::test]
async fn a_server_fault_during_refresh_keeps_the_session() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    let api = signed_in(&server, &store).await;
    mock_bootstrap_stale(&server, "access-1").await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(ResponseTemplate::new(503))
        .mount(&server)
        .await;

    assert!(api.bootstrap().await.is_err());

    assert_eq!(api.session().snapshot().status, Status::SignedIn);
    assert_eq!(store.peek().as_deref(), Some("refresh-1"));
}

// --- sign-out ----------------------------------------------------------------------------------------------------

#[tokio::test]
async fn sign_out_clears_local_state_first_and_tells_the_server_with_both_tokens() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    let api = signed_in(&server, &store).await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/logout"))
        .and(header("authorization", "Bearer access-1"))
        .and(body_json(json!({"refreshToken": "refresh-1"})))
        .respond_with(ResponseTemplate::new(200))
        .expect(1)
        .mount(&server)
        .await;

    api.sign_out().await;

    let snapshot = api.session().snapshot();
    assert_eq!(
        (snapshot.status, snapshot.reason),
        (Status::SignedOut, Some(SignedOutReason::SignedOut))
    );
    assert_eq!(store.peek(), None);
    assert!(!api.session().access_token_present());
}

#[tokio::test]
async fn sign_out_works_when_the_server_cannot_be_reached() {
    let server = MockServer::start().await;
    let store = MemoryStore::default();
    let api = signed_in(&server, &store).await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/logout"))
        .respond_with(ResponseTemplate::new(500))
        .mount(&server)
        .await;

    api.sign_out().await;

    assert_eq!(api.session().snapshot().status, Status::SignedOut);
    assert_eq!(store.peek(), None);
}

#[tokio::test]
async fn each_sign_in_gets_a_new_generation() {
    let server = MockServer::start().await;
    let api = signed_in(&server, &MemoryStore::default()).await;
    let first = api.session().snapshot().generation;
    api.sign_out().await;
    api.login("demo@notrelix.com", "pw").await.unwrap();
    assert!(api.session().snapshot().generation > first);
}
