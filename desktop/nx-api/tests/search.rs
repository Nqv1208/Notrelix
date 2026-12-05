//! The command search, the member list and Quick-Add's board form and creation, against a mock server through the real
//! session: each call's path and query, the answer mapped to the view model, and the order and bodies of a creation.
use nx_api::{
    Api,
    home::Bucket,
    search::{CreateFailure, NewItem},
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::sync::Arc;
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{header, header_exists, method, path, path_regex},
};

const WS: Uuid = Uuid::from_u128(0x7d3b2f0e_0c1a_4a6e_8f0d_1f6f5d0f3b11);
const BOARD: Uuid = Uuid::from_u128(0xb0);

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

#[tokio::test]
async fn a_search_maps_the_three_groups_and_asks_with_the_text() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/workspaces/{WS}/command-search")))
        .and(wiremock::matchers::query_param("q", "công nợ"))
        .and(header("authorization", "Bearer access-1"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "work": [
                { "id": id(5), "key": "ERP-1", "title": "Gửi báo cáo công nợ", "boardId": BOARD, "boardName": "ERP",
                  "statusName": "Đang làm", "statusCategory": "in_progress", "dueAt": "2026-10-09T10:00:00Z" },
                { "id": id(6), "key": "", "title": "Việc con", "boardId": BOARD, "boardName": "ERP",
                  "match": { "kind": "child", "snippet": "công nợ quý 3" } },
                { "title": "no id: dropped", "boardId": BOARD }
            ],
            "docs": [{ "id": id(7), "title": "Quy trình", "location": "Tài chính / Kế toán" }],
            "boards": [{ "id": BOARD, "name": "ERP", "spaceId": id(9) }]
        })))
        .expect(1)
        .mount(&server)
        .await;

    let found = api
        .command_search(WS, "  công nợ ".into())
        .await
        .expect("search");

    assert_eq!(found.work.len(), 2, "a row without an id is dropped");
    assert_eq!(found.work[0].key.as_deref(), Some("ERP-1"));
    assert_eq!(
        found.work[0].status.as_ref().map(|s| s.bucket),
        Some(Bucket::Doing)
    );
    assert_eq!(found.work[1].key, None, "an empty key is no key");
    assert_eq!(found.work[1].child_note.as_deref(), Some("công nợ quý 3"));
    assert_eq!(
        found.docs[0].location.as_deref(),
        Some("Tài chính / Kế toán")
    );
    assert_eq!(found.boards[0].space_id, Some(id(9)));
}

#[tokio::test]
async fn text_under_two_characters_is_never_asked() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path_regex(r"/command-search$"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({})))
        .expect(0)
        .mount(&server)
        .await;

    assert_eq!(
        api.command_search(WS, " a ".into()).await.expect("empty"),
        Default::default()
    );
    assert_eq!(
        api.command_search(WS, String::new()).await.expect("empty"),
        Default::default()
    );
}

#[tokio::test]
async fn members_list_the_named_people_of_the_workspace() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/workspaces/{WS}/members")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "items": [
                { "userId": id(0xa1), "name": "Trần Minh Quân", "status": "Active", "jobTitle": "Trưởng nhóm" },
                { "userId": id(0xa2), "name": "Lý Thu Trang", "status": "Active" }
            ],
            "hasNextPage": false
        })))
        .expect(1)
        .mount(&server)
        .await;

    let people = api.members(WS).await.expect("members");

    let names: Vec<_> = people.iter().map(|p| p.name.as_str()).collect();
    assert_eq!(names, ["Trần Minh Quân", "Lý Thu Trang"]);
    assert_eq!(people[0].job_title.as_deref(), Some("Trưởng nhóm"));
}

async fn board_answers(server: &MockServer) {
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/boards/{BOARD}/full")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "id": BOARD, "title": "ERP",
            "lists": [
                { "id": id(0x11), "title": "Cần làm" },
                { "id": id(0x12), "title": "Đang làm" },
                { "id": id(0x13), "title": "Cũ", "isArchived": true }
            ],
            "columns": [
                { "id": id(0x21), "fieldType": "Status", "name": "Trạng thái", "options": [
                    { "id": id(0x31), "name": "Cần làm", "category": "todo" },
                    { "id": id(0x32), "name": "Đang làm", "category": "in_progress" },
                    { "id": id(0x33), "name": "Lạ", "category": "unknown" }
                ] },
                { "id": id(0x22), "fieldType": "Text", "name": "Ghi chú", "options": [] }
            ],
            "members": []
        })))
        .mount(server)
        .await;
    Mock::given(method("GET"))
        .and(path(format!("/api/v1/boards/{BOARD}/people")))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!([
            { "userId": id(0xa1), "name": "Trần Minh Quân" },
            { "userId": id(0xa2) }
        ])))
        .mount(server)
        .await;
}

#[tokio::test]
async fn the_board_form_keeps_live_lists_status_options_and_named_people() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    board_answers(&server).await;

    let form = api.board_form(BOARD).await.expect("form");

    let groups: Vec<_> = form.groups.iter().map(|g| g.title.as_str()).collect();
    assert_eq!(
        groups,
        ["Cần làm", "Đang làm"],
        "an archived list is not offered"
    );
    let statuses: Vec<_> = form
        .statuses
        .iter()
        .map(|s| (s.name.as_str(), s.bucket))
        .collect();
    assert_eq!(
        statuses,
        [("Cần làm", Bucket::Todo), ("Đang làm", Bucket::Doing)]
    );
    assert_eq!(
        form.people.len(),
        1,
        "a person without a name is not offered"
    );
    // The list named like the status wins; without a status the first list does.
    assert_eq!(form.group_for(Some(&form.statuses[1])), Some(id(0x12)));
    assert_eq!(form.group_for(None), Some(id(0x11)));
}

fn item(status: Option<Uuid>, assignee: Option<Uuid>) -> NewItem {
    NewItem {
        board: BOARD,
        group: id(0x11),
        title: "Gửi báo cáo".into(),
        description: Some("chi tiết".into()),
        due: None,
        status,
        assignee,
    }
}

async fn creation(server: &MockServer, status_ok: bool) {
    Mock::given(method("POST"))
        .and(path(format!("/api/v1/boards/{BOARD}/items")))
        .and(header_exists("idempotency-key"))
        .respond_with(ResponseTemplate::new(200).set_body_json(
            json!({ "id": id(0x99), "groupId": id(0x11), "name": "x", "version": 1 }),
        ))
        .expect(1)
        .mount(server)
        .await;
    Mock::given(method("PATCH"))
        .and(path_regex(r"/board-items/.*/status$"))
        .respond_with(if status_ok {
            ResponseTemplate::new(200).set_body_json(json!({ "version": 2 }))
        } else {
            ResponseTemplate::new(500)
        })
        .mount(server)
        .await;
    Mock::given(method("POST"))
        .and(path_regex(r"/board-items/.*/assignees$"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "version": 3 })))
        .mount(server)
        .await;
}

#[tokio::test]
async fn a_creation_writes_the_item_then_its_status_then_its_person_chaining_versions() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    creation(&server, true).await;

    let made = api
        .create_item(item(Some(id(0x32)), Some(id(0xa1))))
        .await
        .expect("created");

    assert_eq!(made, id(0x99));
    let calls: Vec<String> = server
        .received_requests()
        .await
        .unwrap_or_default()
        .iter()
        .filter(|r| !r.url.path().ends_with("/auth/login"))
        .map(|r| {
            format!(
                "{} {}",
                r.method,
                r.url.path().rsplit('/').next().unwrap_or("")
            )
        })
        .collect();
    assert_eq!(calls, ["POST items", "PATCH status", "POST assignees"]);
    let created = &bodies(&server, "POST", "/items").await[0];
    assert_eq!(created["title"], "Gửi báo cáo");
    assert_eq!(created["descriptionMd"], "chi tiết");
    assert_eq!(created["groupId"], id(0x11).to_string());
    assert_eq!(
        bodies(&server, "PATCH", "/status").await[0]["expectedVersion"],
        1
    );
    assert_eq!(
        bodies(&server, "POST", "/assignees").await[0]["expectedVersion"],
        2
    );
    assert_eq!(
        bodies(&server, "POST", "/assignees").await[0]["userId"],
        id(0xa1).to_string()
    );
}

#[tokio::test]
async fn without_a_status_or_person_only_the_item_is_written() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    creation(&server, true).await;

    api.create_item(item(None, None)).await.expect("created");

    assert!(bodies(&server, "PATCH", "/status").await.is_empty());
    assert!(bodies(&server, "POST", "/assignees").await.is_empty());
}

#[tokio::test]
async fn a_failure_after_the_item_exists_reports_it_as_partial_with_the_item() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    creation(&server, false).await;

    let failed = api
        .create_item(item(Some(id(0x32)), Some(id(0xa1))))
        .await
        .expect_err("the status write fails");

    let CreateFailure::Partial(created, _) = failed else {
        panic!("{failed:?}")
    };
    assert_eq!(created, id(0x99));
    assert!(
        bodies(&server, "POST", "/assignees").await.is_empty(),
        "nothing is written after the failed step"
    );
}

#[tokio::test]
async fn a_refused_creation_is_a_plain_failure() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    Mock::given(method("POST"))
        .and(path(format!("/api/v1/boards/{BOARD}/items")))
        .respond_with(ResponseTemplate::new(403))
        .mount(&server)
        .await;

    let failed = api
        .create_item(item(None, None))
        .await
        .expect_err("refused");

    assert!(matches!(failed, CreateFailure::Failed(_)), "{failed:?}");
}
