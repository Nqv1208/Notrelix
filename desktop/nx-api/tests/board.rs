//! The board, the item and their writes, against a mock server through the real session: each call's path, query and
//! body (the version a write names, the idempotency key, the neighbours a move carries), the answer mapped to the
//! view model, and what a stale version does.
use chrono::{TimeZone, Utc};
use nx_api::{
    Api, ErrorKind,
    board::{Edit, MoveKind, MovePlan},
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::sync::Arc;
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{header_exists, method, path, query_param},
};

const BOARD: Uuid = Uuid::from_u128(0xb0);
const ITEM: Uuid = Uuid::from_u128(0x17);

fn id(n: u128) -> Uuid {
    Uuid::from_u128(n)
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

async fn bodies(server: &MockServer, method_name: &str, suffix: &str) -> Vec<Value> {
    server
        .received_requests()
        .await
        .unwrap_or_default()
        .iter()
        .filter(|r| r.method.as_str() == method_name && r.url.path().ends_with(suffix))
        .filter_map(|r| serde_json::from_slice(&r.body).ok())
        .collect()
}

fn plan(kind: MoveKind) -> MovePlan {
    MovePlan {
        card: ITEM,
        kind,
        to: Some(id(0x51)),
        group: id(0x61),
        previous: Some(id(0x71)),
        next: None,
        version: 4,
    }
}

#[tokio::test]
async fn the_board_is_read_whole_and_mapped() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/boards/{BOARD}/full")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "id": BOARD, "title": "Triển khai ERP Q4", "totalItems": 1,
            "columns": [{ "id": id(9), "fieldType": "status", "options": [
                { "id": id(0x51), "name": "Cần làm", "position": "a", "category": "todo" }] }],
            "lists": [{ "id": id(0x61), "title": "Việc", "position": "a", "boardItems": [
                { "id": ITEM, "name": "Cấu hình máy in", "position": "a", "version": 4, "statusOptionId": id(0x51) }] }],
        })))
        .expect(1)
        .mount(&server)
        .await;

    let board = api.board(BOARD).await.expect("board");

    assert_eq!(board.title, "Triển khai ERP Q4");
    assert_eq!(board.lanes()[0].cards[0].version, 4);
    assert!(
        bodies(&server, "GET", "/full").await.is_empty(),
        "a read has no body"
    );
}

#[tokio::test]
async fn an_unreadable_board_is_an_error_not_an_empty_board() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/boards/{BOARD}/full")))
        .respond_with(ResponseTemplate::new(403))
        .mount(&server)
        .await;
    let error = api.board(BOARD).await.expect_err("forbidden");
    assert_eq!(error.kind, ErrorKind::Forbidden);
}

#[tokio::test]
async fn a_status_drop_writes_the_status_with_the_version_and_a_key() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("PATCH"))
        .and(path(format!("/api/v1/board-items/{ITEM}/status")))
        .and(header_exists("idempotency-key"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "version": 5 })))
        .expect(1)
        .mount(&server)
        .await;

    let version = api
        .move_card(Some(id(9)), plan(MoveKind::Status))
        .await
        .expect("moved");

    assert_eq!(version, 5);
    let sent = bodies(&server, "PATCH", "/status").await;
    assert_eq!(
        sent,
        [json!({ "status": id(0x51).to_string(), "expectedVersion": 4 })]
    );
}

#[tokio::test]
async fn a_placed_drop_names_the_neighbours_and_the_lane() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!("/api/v1/board-items/{ITEM}/move")))
        .and(header_exists("idempotency-key"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "id": ITEM, "version": 5 })))
        .mount(&server)
        .await;

    let version = api
        .move_card(Some(id(9)), plan(MoveKind::Place))
        .await
        .expect("moved");

    assert_eq!(version, 5);
    assert_eq!(
        bodies(&server, "POST", "/move").await,
        [json!({
            "groupId": id(0x61), "expectedVersion": 4, "previousSiblingId": id(0x71),
            "laneFieldId": id(9), "laneOptionId": id(0x51)
        })]
    );
}

#[tokio::test]
async fn a_reorder_carries_no_lane() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!("/api/v1/board-items/{ITEM}/move")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "id": ITEM, "version": 5 })))
        .mount(&server)
        .await;

    api.move_card(Some(id(9)), plan(MoveKind::Reorder))
        .await
        .expect("moved");

    let sent = &bodies(&server, "POST", "/move").await[0];
    assert!(sent.get("laneFieldId").is_none() && sent.get("laneOptionId").is_none());
}

#[tokio::test]
async fn a_stale_version_is_a_conflict() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!("/api/v1/board-items/{ITEM}/move")))
        .respond_with(ResponseTemplate::new(409).set_body_json(json!({ "title": "Conflict" })))
        .mount(&server)
        .await;

    let error = api
        .move_card(Some(id(9)), plan(MoveKind::Reorder))
        .await
        .expect_err("conflict");

    assert_eq!(error.kind, ErrorKind::Conflict);
}

#[tokio::test]
async fn the_item_is_mapped_with_its_people_and_checklists() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/board-items/{ITEM}")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "id": ITEM, "boardId": BOARD, "groupId": id(0x61), "name": "Chuyển dữ liệu", "version": 7,
            "descriptionMd": "Chuyển 48.200 hồ sơ", "itemKey": "ERP-142", "dueAt": "2026-10-09T10:00:00Z",
            "members": [{ "userId": id(5), "name": "Trần Minh Quân" }],
            "labels": [{ "labelId": id(6), "name": "Dữ liệu" }],
            "checklists": [{ "id": id(8), "title": "Việc con", "items": [
                { "id": id(10), "title": "Xuất dữ liệu", "status": "Done" },
                { "id": id(11), "title": "Nhập thử", "status": "Open" }] }],
        })))
        .mount(&server)
        .await;

    let item = api.item(ITEM).await.expect("item");

    assert_eq!((item.version, item.key.as_deref()), (7, Some("ERP-142")));
    assert_eq!(item.assignees[0].name, "Trần Minh Quân");
    assert_eq!(item.progress(), (1, 2));
    assert_eq!(
        item.due,
        Some(Utc.with_ymd_and_hms(2026, 10, 9, 10, 0, 0).unwrap())
    );
}

#[tokio::test]
async fn an_edit_names_the_version_and_answers_the_version_after_it() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("PATCH"))
        .and(path(format!("/api/v1/board-items/{ITEM}")))
        .and(header_exists("idempotency-key"))
        .respond_with(ResponseTemplate::new(200))
        .expect(1)
        .mount(&server)
        .await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/board-items/{ITEM}")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "id": ITEM, "boardId": BOARD, "groupId": id(0x61), "version": 8
        })))
        .mount(&server)
        .await;

    let version = api
        .edit_item(
            ITEM,
            7,
            Edit {
                title: Some("Tên mới".into()),
                description: None,
            },
        )
        .await
        .expect("edited");

    assert_eq!(version, 8);
    assert_eq!(
        bodies(&server, "PATCH", &ITEM.to_string()).await,
        [json!({ "expectedVersion": 7, "title": "Tên mới" })]
    );
}

#[tokio::test]
async fn a_due_date_is_set_or_cleared() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("PATCH"))
        .and(path(format!("/api/v1/board-items/{ITEM}/due-date")))
        .respond_with(ResponseTemplate::new(200))
        .mount(&server)
        .await;
    Mock::given(method("PATCH"))
        .and(path(format!("/api/v1/board-items/{ITEM}")))
        .respond_with(ResponseTemplate::new(200))
        .mount(&server)
        .await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/board-items/{ITEM}")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "id": ITEM, "boardId": BOARD, "groupId": id(0x61), "version": 9
        })))
        .mount(&server)
        .await;
    let due = Utc.with_ymd_and_hms(2026, 10, 20, 10, 0, 0).unwrap();

    api.set_due(ITEM, 7, Some(due)).await.expect("set");
    api.set_due(ITEM, 8, None).await.expect("cleared");

    let set = bodies(&server, "PATCH", "/due-date").await;
    assert_eq!(set[0]["expectedVersion"], 7);
    assert!(
        set[0]["dueDate"]
            .as_str()
            .is_some_and(|d| d.starts_with("2026-10-20"))
    );
    let cleared = bodies(&server, "PATCH", &ITEM.to_string()).await;
    assert_eq!(
        cleared,
        [json!({ "expectedVersion": 8, "clearDueDate": true })]
    );
}

#[tokio::test]
async fn a_person_is_assigned_and_unassigned_with_the_version() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!("/api/v1/board-items/{ITEM}/assignees")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "version": 8 })))
        .mount(&server)
        .await;
    Mock::given(method("DELETE"))
        .and(path(format!(
            "/api/v1/board-items/{ITEM}/assignees/{}",
            id(5)
        )))
        .and(query_param("expectedVersion", "8"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "version": 9 })))
        .expect(1)
        .mount(&server)
        .await;

    assert_eq!(
        api.set_assigned(ITEM, 7, id(5), true)
            .await
            .expect("assigned"),
        8
    );
    assert_eq!(
        api.set_assigned(ITEM, 8, id(5), false)
            .await
            .expect("removed"),
        9
    );
    assert_eq!(
        bodies(&server, "POST", "/assignees").await,
        [json!({ "userId": id(5), "expectedVersion": 7 })]
    );
}

#[tokio::test]
async fn comments_are_read_page_by_page_and_added_with_a_key() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/board-items/{ITEM}/comments/page")))
        .and(query_param("cursor", "c2"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "hasNextPage": false,
            "items": [{ "id": id(2), "userId": id(5), "userName": "Hà", "contentMd": "Hai" }]
        })))
        .mount(&server)
        .await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/board-items/{ITEM}/comments/page")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "hasNextPage": true, "nextCursor": "c2",
            "items": [{ "id": id(1), "userId": id(5), "userName": "Hà", "contentMd": "Một" }]
        })))
        .mount(&server)
        .await;
    Mock::given(method("POST"))
        .and(path(format!("/api/v1/board-items/{ITEM}/comments")))
        .and(header_exists("idempotency-key"))
        // The server answers the new id; the contract calls it void.
        .respond_with(ResponseTemplate::new(200).set_body_json(json!(id(3).to_string())))
        .expect(1)
        .mount(&server)
        .await;

    let all = api.comments(ITEM).await.expect("comments");
    api.add_comment(ITEM, "Ba".into(), "key-12345678".into())
        .await
        .expect("sent");

    assert_eq!(
        all.iter().map(|c| c.text.as_str()).collect::<Vec<_>>(),
        ["Một", "Hai"]
    );
    assert_eq!(
        bodies(&server, "POST", "/comments").await,
        [json!({ "contentMd": "Ba" })]
    );
}
