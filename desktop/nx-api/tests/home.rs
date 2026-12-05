//! The shell and Home reads, and the approval decision, against a mock server through the real session: each call's
//! path, the bearer token and the desktop header, the answer mapped to the view model, and the failure kinds.
use nx_api::{
    Api, ErrorKind,
    home::{Bucket, Decision, ReplyKind},
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::sync::Arc;
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{body_json, header, header_exists, method, path},
};

const WS: Uuid = Uuid::from_u128(0x7d3b2f0e_0c1a_4a6e_8f0d_1f6f5d0f3b11);
const SPACE: Uuid = Uuid::from_u128(0x5);
const REQUEST: Uuid = Uuid::from_u128(0x77);

fn id(n: u128) -> String {
    Uuid::from_u128(n).to_string()
}

async fn signed_in(server: &MockServer) -> Api {
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/login"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "accessToken": "access-1", "refreshToken": "refresh-1",
            "user": { "id": id(1), "email": "demo@notrelix.com", "name": "demo", "emailConfirmed": true }
        })))
        .mount(server)
        .await;
    let api = Api::new(
        &server.uri(),
        tokio::runtime::Handle::current(),
        Arc::new(Vault::new(Box::new(MemoryStore::default()))),
        Arc::new(AlwaysLaunched),
    )
    .expect("api");
    api.login("demo@notrelix.com", "x").await.expect("sign in");
    api
}

/// Mounts a GET that must be called once, with the bearer token and the desktop header.
async fn serve(server: &MockServer, route: &str, body: Value) {
    Mock::given(method("GET"))
        .and(path(format!("/api/v1{route}")))
        .and(header("authorization", "Bearer access-1"))
        .and(header("x-notrelix-client", "desktop"))
        .respond_with(ResponseTemplate::new(200).set_body_json(body))
        .expect(1)
        .mount(server)
        .await;
}

#[tokio::test]
async fn workspaces() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    serve(&server, "/workspaces", json!([{ "id": id(1), "name": "Minh An Group" }, { "id": id(2), "name": "Cũ", "isArchived": true }])).await;
    let rows = api.workspaces().await.expect("workspaces");
    assert_eq!(rows.len(), 1);
    assert_eq!(rows[0].name, "Minh An Group");
}

#[tokio::test]
async fn inbox_summary_and_chat_unread() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    serve(&server, "/inbox/summary", json!({ "perWorkspace": [{ "workspaceId": WS, "unread": 8, "hasMention": true }], "total": 8 })).await;
    serve(
        &server,
        &format!("/workspaces/{WS}/chat/me/unread"),
        json!({ "spaces": [], "totalUnread": 4, "totalMentions": 0 }),
    )
    .await;
    let summary = api.inbox_summary().await.expect("summary");
    assert_eq!(
        summary.of(WS).map(|w| (w.unread, w.has_mention)),
        Some((8, true))
    );
    assert_eq!(api.chat_unread(WS).await.expect("chat"), 4);
}

#[tokio::test]
async fn my_work_and_home_feed() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    serve(&server, &format!("/workspaces/{WS}/my-work/extended"), json!({
        "items": [{ "id": id(1), "boardId": id(2), "groupId": id(3), "key": "ERP-142", "name": "Chuyển dữ liệu",
                    "dueAt": "2026-12-02T10:00:00Z", "version": 3, "relations": ["assigned"],
                    "status": { "optionId": id(4), "label": "Đang làm", "bucket": "doing" } }],
        "done": [], "waiting": [], "departments": {}
    })).await;
    serve(&server, &format!("/workspaces/{WS}/home/feed"), json!({
        "replies": [{ "id": id(9), "kind": "approval", "actor": { "id": id(5), "name": "Trần Minh Quân" },
                      "createdAt": "2026-12-05T08:00:00Z", "text": "",
                      "target": { "kind": "item", "id": id(1), "boardId": id(2), "key": "ERP-138", "title": "SSO" } }],
        "events": [], "summary": { "approvalsPending": 1, "mentionsUnread": 0 }
    })).await;
    let work = api.my_work(WS).await.expect("my work");
    assert_eq!(work.open[0].key.as_deref(), Some("ERP-142"));
    assert_eq!(
        work.open[0].status.as_ref().map(|s| s.bucket),
        Some(Bucket::Doing)
    );
    let feed = api.home_feed(WS).await.expect("feed");
    assert_eq!(feed.replies[0].kind, ReplyKind::Approval);
    assert_eq!(feed.approvals_pending, 1);
}

#[tokio::test]
async fn space_tree_boards_docs_recents_and_progress() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    serve(&server, &format!("/workspaces/{WS}/spaces/tree"), json!({ "items": [{ "id": SPACE, "name": "Công nghệ", "position": "a" }], "hasNextPage": false })).await;
    serve(&server, &format!("/workspaces/{WS}/boards"), json!([{ "id": id(2), "title": "Triển khai ERP Q4", "spaceId": SPACE, "departmentName": "Công nghệ" }])).await;
    serve(&server, &format!("/workspaces/{WS}/pages"), json!({ "items": [{ "id": id(6), "title": "Tài liệu kỹ thuật", "spaceId": SPACE }], "hasNextPage": false })).await;
    serve(
        &server,
        &format!("/workspaces/{WS}/recents"),
        json!([{ "kind": "work-management.board", "resourceId": id(2), "lastOpenedAt": "2026-12-05T08:00:00Z" }]),
    )
    .await;
    serve(&server, &format!("/workspaces/{WS}/spaces/{SPACE}/overview"), json!({ "boards": [{ "id": id(2), "name": "ERP", "progress": { "done": 5, "total": 16 } }] })).await;

    assert_eq!(api.space_tree(WS).await.expect("tree")[0].name, "Công nghệ");
    assert_eq!(
        api.boards(WS).await.expect("boards")[0].title,
        "Triển khai ERP Q4"
    );
    assert_eq!(api.docs(WS).await.expect("docs")[0].space_id, Some(SPACE));
    assert_eq!(
        api.recent_boards(WS).await.expect("recents"),
        [Uuid::from_u128(2)]
    );
    let progress = api.space_progress(WS, SPACE).await.expect("progress");
    assert_eq!(progress.boards[&Uuid::from_u128(2)].total, 16);
}

#[tokio::test]
async fn a_failed_read_carries_its_kind() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/workspaces/{WS}/home/feed")))
        .respond_with(ResponseTemplate::new(500))
        .mount(&server)
        .await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/workspaces/{WS}/my-work/extended")))
        .respond_with(ResponseTemplate::new(403))
        .mount(&server)
        .await;
    assert_eq!(
        api.home_feed(WS).await.expect_err("500").kind,
        ErrorKind::Server
    );
    assert_eq!(
        api.my_work(WS).await.expect_err("403").kind,
        ErrorKind::Forbidden
    );
}

#[tokio::test]
async fn an_unreachable_server_is_a_network_error() {
    // A stored refresh token and nothing listening: the session cannot get an access token.
    let dead = std::net::TcpListener::bind("127.0.0.1:0").expect("a free port");
    let base = format!("http://{}", dead.local_addr().expect("address"));
    drop(dead);
    let store = MemoryStore::default();
    store.set_for_test("stored");
    let api = Api::new(
        &base,
        tokio::runtime::Handle::current(),
        Arc::new(Vault::new(Box::new(store))),
        Arc::new(AlwaysLaunched),
    )
    .expect("api");
    api.restore().await; // unreachable: the stored token stays, the session is signed in without an access token
    assert_eq!(
        api.home_feed(WS).await.expect_err("down").kind,
        ErrorKind::Network
    );
}

#[tokio::test]
async fn approving_posts_the_decision_with_an_idempotency_key() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!(
            "/api/v1/workspaces/{WS}/approvals/{REQUEST}/decision"
        )))
        .and(header("authorization", "Bearer access-1"))
        .and(header_exists("idempotency-key"))
        .and(body_json(json!({ "decision": "approve" })))
        .respond_with(ResponseTemplate::new(200))
        .expect(1)
        .mount(&server)
        .await;
    api.decide_approval(WS, REQUEST, Decision::Approve)
        .await
        .expect("approved");
}

#[tokio::test]
async fn requesting_changes_posts_reject() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!(
            "/api/v1/workspaces/{WS}/approvals/{REQUEST}/decision"
        )))
        .and(body_json(json!({ "decision": "reject" })))
        .respond_with(ResponseTemplate::new(200))
        .expect(1)
        .mount(&server)
        .await;
    api.decide_approval(WS, REQUEST, Decision::Reject)
        .await
        .expect("rejected");
}

#[tokio::test]
async fn a_refused_decision_is_a_conflict_or_forbidden_and_each_attempt_has_its_own_key() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!(
            "/api/v1/workspaces/{WS}/approvals/{REQUEST}/decision"
        )))
        .respond_with(ResponseTemplate::new(409))
        .mount(&server)
        .await;
    let error = api
        .decide_approval(WS, REQUEST, Decision::Approve)
        .await
        .expect_err("409");
    assert_eq!(error.kind, ErrorKind::Conflict);
    let _ = api.decide_approval(WS, REQUEST, Decision::Approve).await;
    let keys: Vec<String> = server
        .received_requests()
        .await
        .unwrap_or_default()
        .iter()
        .filter(|r| r.url.path().ends_with("/decision"))
        .filter_map(|r| {
            r.headers
                .get("idempotency-key")
                .and_then(|v| v.to_str().ok())
                .map(str::to_owned)
        })
        .collect();
    assert_eq!(keys.len(), 2);
    assert_ne!(keys[0], keys[1]);
}
