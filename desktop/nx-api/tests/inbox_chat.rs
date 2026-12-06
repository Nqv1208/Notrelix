//! The Inbox and Chat calls against a mock server through the real session: each call's path, query and body, the
//! bearer token and the desktop header, the answer mapped to the view model, and the failure kinds.
use chrono::{TimeZone, Utc};
use nx_api::{
    Api, ErrorKind,
    chat::{MessageKind, Window},
    inbox::{Filter, Kind, View},
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::sync::Arc;
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{body_json, header, method, path, query_param, query_param_is_missing},
};

const WS: Uuid = Uuid::from_u128(0x7d3b2f0e_0c1a_4a6e_8f0d_1f6f5d0f3b11);
const SPACE: Uuid = Uuid::from_u128(0x5);
const ENTRY: Uuid = Uuid::from_u128(0x77);
const ROOT: Uuid = Uuid::from_u128(0x88);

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

fn call(verb: &str, route: &str) -> wiremock::MockBuilder {
    Mock::given(method(verb))
        .and(path(format!("/api/v1/workspaces/{WS}{route}")))
        .and(header("authorization", "Bearer access-1"))
        .and(header("x-notrelix-client", "desktop"))
}

fn message(seq: i64, author: u128, text: &str) -> Value {
    json!({
        "id": id(1000 + seq as u128), "sequence": seq, "authorId": id(author), "kind": "user",
        "content": text, "createdAt": "2026-12-05T08:00:00Z", "clientMessageId": format!("c{seq}")
    })
}

#[tokio::test]
async fn the_inbox_lists_the_newest_page_and_maps_each_entry() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("GET", "/inbox")
        .and(query_param("limit", "30"))
        .and(query_param_is_missing("state"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "items": [
                { "id": id(1), "type": "mention.created", "createdAt": "2026-12-05T08:00:00Z", "unread": true,
                  "actor": { "id": id(9), "name": "Lý Thu Trang" }, "needsReply": true,
                  "target": { "kind": "item", "id": id(3), "key": "ERP-142", "title": "Chuyển dữ liệu", "boardId": id(4) },
                  "excerpt": "chị xem giúp" },
                { "id": id(2), "type": "approval.requested", "createdAt": "2026-12-05T09:00:00Z", "unread": true,
                  "approval": { "requestId": id(50), "status": "Pending" },
                  "target": { "kind": "item", "title": "SSO" } },
                { "type": "mention.created", "createdAt": "2026-12-05T10:00:00Z" },
                { "id": id(7), "type": "from.the.future", "createdAt": "2026-12-05T07:00:00Z" }
            ],
            "nextCursor": "abc"
        })))
        .expect(1)
        .mount(&server)
        .await;
    let inbox = api.inbox(WS, View::Inbox).await.expect("inbox");
    assert_eq!(inbox.items.len(), 3, "an entry without an id is dropped");
    assert_eq!(inbox.items[0].id, Uuid::from_u128(2), "newest first");
    assert!(inbox.items[0].awaits_approval());
    assert_eq!(inbox.items[1].kind, Kind::Mention);
    assert_eq!(
        inbox.items[1].actor.as_ref().map(|a| a.name.as_str()),
        Some("Lý Thu Trang")
    );
    assert!(inbox.items[1].needs_reply);
    assert_eq!(inbox.items[1].target.key.as_deref(), Some("ERP-142"));
    assert_eq!(inbox.items[2].kind, Kind::System);
    assert_eq!(inbox.next_cursor.as_deref(), Some("abc"));
    assert_eq!(inbox.count(Filter::Unread), 2);
}

#[tokio::test]
async fn the_done_and_snoozed_lists_ask_for_their_state() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    for state in ["done", "snoozed"] {
        call("GET", "/inbox")
            .and(query_param("state", state))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] })))
            .expect(1)
            .mount(&server)
            .await;
    }
    api.inbox(WS, View::Done).await.expect("done");
    api.inbox(WS, View::Snoozed).await.expect("snoozed");
}

#[tokio::test]
async fn read_unread_done_and_read_all_post_to_their_paths() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    for action in ["read", "unread", "done"] {
        call("POST", &format!("/inbox/{ENTRY}/{action}"))
            .respond_with(ResponseTemplate::new(204))
            .expect(1)
            .mount(&server)
            .await;
    }
    call("POST", "/inbox/read-all")
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "marked": 3 })))
        .expect(1)
        .mount(&server)
        .await;
    api.inbox_mark(WS, ENTRY, true).await.expect("read");
    api.inbox_mark(WS, ENTRY, false).await.expect("unread");
    api.inbox_done(WS, ENTRY).await.expect("done");
    api.inbox_read_all(WS).await.expect("read all");
}

#[tokio::test]
async fn a_snooze_sends_the_time_it_comes_back() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    let until = Utc
        .with_ymd_and_hms(2026, 12, 6, 1, 0, 0)
        .single()
        .expect("time");
    call("POST", &format!("/inbox/{ENTRY}/snooze"))
        .and(body_json(json!({ "until": "2026-12-06T01:00:00Z" })))
        .respond_with(ResponseTemplate::new(204))
        .expect(1)
        .mount(&server)
        .await;
    api.inbox_snooze(WS, ENTRY, until).await.expect("snooze");
}

#[tokio::test]
async fn a_refused_inbox_write_is_a_typed_error() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("POST", &format!("/inbox/{ENTRY}/done"))
        .respond_with(
            ResponseTemplate::new(404)
                .set_body_json(json!({ "status": 404, "errorCode": "not_found" })),
        )
        .mount(&server)
        .await;
    let error = api.inbox_done(WS, ENTRY).await.expect_err("refused");
    assert_eq!(error.kind, ErrorKind::NotFound);
}

#[tokio::test]
async fn channels_and_conversations_map_to_what_the_sidebar_lists() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("GET", "/chat/channels")
        .respond_with(ResponseTemplate::new(200).set_body_json(json!([
            { "id": id(10), "name": "ke-toan", "kind": "private", "isMember": true, "position": 2.0 },
            { "id": id(11), "name": "erp-q4", "kind": "public", "isMember": true, "position": 1.0, "topic": "Triển khai" },
            { "id": id(12), "name": "khac", "kind": "public", "isMember": false, "position": 0.0 }
        ])))
        .expect(1)
        .mount(&server)
        .await;
    call("GET", "/chat/conversations")
        .respond_with(ResponseTemplate::new(200).set_body_json(json!([
            { "id": id(20), "kind": "direct", "unreadCount": 2, "lastActivityAt": "2026-12-05T08:00:00Z",
              "participants": [{ "userId": id(1) }, { "userId": id(9) }],
              "lastMessage": { "authorId": id(9), "text": "ok", "createdAt": "2026-12-05T08:00:00Z" } }
        ])))
        .expect(1)
        .mount(&server)
        .await;
    let channels = api.chat_channels(WS).await.expect("channels");
    let names: Vec<&str> = channels.iter().map(|c| c.name.as_str()).collect();
    assert_eq!(names, ["erp-q4", "ke-toan"]);
    assert_eq!(channels[0].topic.as_deref(), Some("Triển khai"));
    let conversations = api.chat_conversations(WS).await.expect("conversations");
    assert_eq!(conversations[0].unread, 2);
    assert_eq!(conversations[0].participants.len(), 2);
    assert_eq!(
        conversations[0].last.as_ref().map(|p| p.text.as_str()),
        Some("ok")
    );
}

#[tokio::test]
async fn messages_are_read_by_window_and_come_oldest_first() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("GET", &format!("/chat/spaces/{SPACE}/messages"))
        .and(query_param("limit", "50"))
        .and(query_param_is_missing("before"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "items": [message(7, 9, "sau"), message(6, 1, "trước")], "hasOlder": true, "hasNewer": false
        })))
        .expect(1)
        .mount(&server)
        .await;
    call("GET", &format!("/chat/spaces/{SPACE}/messages"))
        .and(query_param("before", "6"))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(json!({ "items": [message(5, 9, "cũ")] })),
        )
        .expect(1)
        .mount(&server)
        .await;
    let page = api
        .chat_messages(WS, SPACE, Window::Newest)
        .await
        .expect("newest");
    let order: Vec<&str> = page
        .items
        .iter()
        .filter_map(|m| m.text.as_deref())
        .collect();
    assert_eq!(order, ["trước", "sau"]);
    assert!(page.has_older);
    assert_eq!(page.items[0].kind, MessageKind::User);
    let older = api
        .chat_messages(WS, SPACE, Window::Before(6))
        .await
        .expect("older");
    assert_eq!(older.items.len(), 1);
}

#[tokio::test]
async fn a_send_carries_its_client_id_as_both_the_idempotency_key_and_the_message_id() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("POST", &format!("/chat/spaces/{SPACE}/messages"))
        .and(header("idempotency-key", "client-1"))
        .and(body_json(
            json!({ "clientMessageId": "client-1", "content": "xin chào" }),
        ))
        .respond_with(ResponseTemplate::new(201).set_body_json(message(8, 1, "xin chào")))
        .expect(1)
        .mount(&server)
        .await;
    let sent = api
        .chat_send(WS, SPACE, "xin chào".into(), "client-1".into())
        .await
        .expect("sent");
    assert_eq!(sent.sequence, 8);
}

#[tokio::test]
async fn a_refused_send_is_a_typed_error_the_composer_can_keep() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("POST", &format!("/chat/spaces/{SPACE}/messages"))
        .respond_with(
            ResponseTemplate::new(403)
                .set_body_json(json!({ "status": 403, "errorCode": "forbidden" })),
        )
        .mount(&server)
        .await;
    let error = api
        .chat_send(WS, SPACE, "x".into(), "c".into())
        .await
        .expect_err("refused");
    assert_eq!(error.kind, ErrorKind::Forbidden);
}

#[tokio::test]
async fn a_thread_and_its_reply() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("GET", &format!("/chat/messages/{ROOT}/replies"))
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "root": message(3, 9, "gốc"), "items": [message(4, 1, "đáp")],
            "thread": { "replyCount": 1, "rootMessageId": ROOT }
        })))
        .expect(1)
        .mount(&server)
        .await;
    call("POST", &format!("/chat/messages/{ROOT}/replies"))
        .and(body_json(
            json!({ "alsoSendToChannel": true, "clientMessageId": "r1", "content": "ok" }),
        ))
        .respond_with(ResponseTemplate::new(200).set_body_json(message(9, 1, "ok")))
        .expect(1)
        .mount(&server)
        .await;
    let thread = api.chat_thread(WS, ROOT).await.expect("thread");
    assert_eq!(thread.root.and_then(|m| m.text).as_deref(), Some("gốc"));
    assert_eq!(thread.replies.len(), 1);
    assert_eq!(thread.reply_count, 1);
    api.chat_reply(WS, ROOT, "ok".into(), "r1".into(), true)
        .await
        .expect("reply");
}

#[tokio::test]
async fn the_read_mark_names_the_newest_message_and_the_unread_summary_is_per_space() {
    let server = MockServer::start().await;
    let api = signed_in(&server).await;
    call("PUT", &format!("/chat/spaces/{SPACE}/read"))
        .and(body_json(json!({ "upToSequence": 12 })))
        .respond_with(
            ResponseTemplate::new(200)
                .set_body_json(json!({ "spaceId": SPACE, "readSequence": 12, "lastSequence": 12 })),
        )
        .expect(1)
        .mount(&server)
        .await;
    call("GET", "/chat/me/unread")
        .respond_with(ResponseTemplate::new(200).set_body_json(json!({
            "totalUnread": 3, "totalMentions": 1,
            "spaces": [{ "spaceId": SPACE, "unreadCount": 3, "mentionCount": 1, "muted": false }]
        })))
        .expect(1)
        .mount(&server)
        .await;
    api.chat_mark_read(WS, SPACE, 12).await.expect("read");
    let unread = api.chat_unread_summary(WS).await.expect("unread");
    assert_eq!(
        (
            unread.total,
            unread.of(SPACE).unread,
            unread.of(SPACE).mentions
        ),
        (3, 3, 1)
    );
}
