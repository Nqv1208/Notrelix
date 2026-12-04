//! The generated client against a mock server: a typed call, the desktop client header, and an error status.
use nx_api::{
    Session,
    generated::Client,
    http_client,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::json;
use std::sync::Arc;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{header, method, path},
};

fn client(base: &str) -> Client {
    let http = http_client().expect("http client");
    let vault = Arc::new(Vault::new(Box::new(MemoryStore::default())));
    let session = Session::new(base, http.clone(), vault, Arc::new(AlwaysLaunched));
    Client::new_with_client(base, http, session)
}

fn bootstrap_body() -> serde_json::Value {
    json!({
        "user": { "id": "2b1f7c0e-5d54-4a52-9c63-7a43f21b6a10", "email": "an@minhan.vn", "name": "Minh An", "emailConfirmed": true },
        "workspaces": [{ "id": "7d3b2f0e-0c1a-4a6e-8f0d-1f6f5d0f3b11", "name": "Minh An Group", "slug": "minh-an", "accountId": "c0a8a6f2-3f4b-4d57-9d3e-6f1c6f0c9a22" }],
        "personalWorkspace": { "status": "ready" }
    })
}

#[tokio::test]
async fn typed_call_sends_the_desktop_client_header() {
    let server = MockServer::start().await;
    Mock::given(method("GET"))
        .and(path("/api/v1/auth/bootstrap"))
        .and(header("X-Notrelix-Client", "desktop"))
        .respond_with(ResponseTemplate::new(200).set_body_json(bootstrap_body()))
        .expect(1)
        .mount(&server)
        .await;

    let client = client(&server.uri());
    let bootstrap = client
        .identity_auth_get_bootstrap()
        .send()
        .await
        .expect("bootstrap")
        .into_inner();

    assert_eq!(bootstrap.user.name.as_deref(), Some("Minh An"));
    assert_eq!(bootstrap.workspaces.as_ref().map(Vec::len), Some(1));
}

#[tokio::test]
async fn a_non_success_status_is_an_error_not_a_panic() {
    let server = MockServer::start().await;
    Mock::given(method("GET"))
        .and(path("/api/v1/auth/bootstrap"))
        .respond_with(
            ResponseTemplate::new(401)
                .insert_header("content-type", "application/problem+json")
                .set_body_json(json!({"title": "Unauthorized", "status": 401})),
        )
        .mount(&server)
        .await;

    let client = client(&server.uri());
    let error = client
        .identity_auth_get_bootstrap()
        .send()
        .await
        .expect_err("401 must be an error");

    assert_eq!(error.status().map(|s| s.as_u16()), Some(401));
}
