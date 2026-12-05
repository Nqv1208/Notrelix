//! Inbox and Chat in a headless window: every state they draw (loading, empty, error, data, pending and failed sends),
//! their interactions with the server through the real session and a mock backend (read marks, approvals, snooze,
//! sends, retries, replies), the realtime frames that refresh them, and the rule that a reader at the end of a
//! conversation follows what arrives while a reader who scrolled up does not. Waits are on state, never on time.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    chat::ChatView,
    copy,
    deps::Deps,
    fixtures::{main_board, messaging_board},
    inbox::InboxView,
    realtime::Realtime,
    route::Route,
    shell::Shell,
};
use nx_api::{
    Api, Runtime,
    cache::QueryCache,
    chat::{Message, MessageKind, MessagePage},
    keys,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use nx_realtime::{Event, Incoming};
use serde_json::{Value, json};
use std::{
    rc::Rc,
    sync::{
        Arc,
        atomic::{AtomicUsize, Ordering},
    },
    time::Duration,
};
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, Request, ResponseTemplate,
    matchers::{method, path, path_regex},
};

struct Rig {
    runtime: Arc<Runtime>,
    server: MockServer,
}

impl Rig {
    fn new() -> Self {
        let runtime = Arc::new(Runtime::start().expect("runtime"));
        let server = runtime.handle().block_on(MockServer::start());
        Self { runtime, server }
    }

    fn mount(&self, mock: Mock) {
        self.runtime.handle().block_on(mock.mount(&self.server));
    }

    fn requests(&self, method_name: &str, pattern: &str) -> Vec<Request> {
        let re = regex_lite(pattern);
        self.runtime
            .handle()
            .block_on(self.server.received_requests())
            .unwrap_or_default()
            .into_iter()
            .filter(|r| r.method.as_str() == method_name && re(r.url.path()))
            .collect()
    }

    fn api(&self) -> Api {
        self.mount(
            Mock::given(method("POST"))
                .and(path("/api/v1/auth/login"))
                .respond_with(ResponseTemplate::new(200).set_body_json(json!({
                    "accessToken": "access-1", "refreshToken": "refresh-1",
                    "user": { "id": main_board::user(), "email": "ha@minhan.vn", "name": "Nguyễn Thu Hà", "emailConfirmed": true }
                })))
                .with_priority(1),
        );
        let api = self.dead_api(&self.server.uri());
        self.runtime
            .handle()
            .block_on(api.login("ha@minhan.vn", "x"))
            .expect("sign in");
        api
    }

    fn dead_api(&self, origin: &str) -> Api {
        Api::new(
            origin,
            self.runtime.handle().clone(),
            Arc::new(Vault::new(Box::new(MemoryStore::default()))),
            Arc::new(AlwaysLaunched),
        )
        .expect("api")
    }
}

/// A substring test on a path: the routes here are fixed, so `contains` of each `*`-separated part is enough.
fn regex_lite(pattern: &str) -> impl Fn(&str) -> bool {
    let parts: Vec<String> = pattern.split('*').map(str::to_owned).collect();
    move |p| {
        let mut rest = p;
        parts.iter().all(|part| match rest.find(part.as_str()) {
            Some(at) => {
                rest = &rest[at + part.len()..];
                true
            }
            None => false,
        })
    }
}

fn deps() -> Deps {
    Deps {
        state_dir: None,
        clock: Rc::new(main_board::now),
        offset: main_board::offset(),
        open_url: Rc::new(|_, _| {}),
    }
}

fn setup(cx: &mut TestAppContext) {
    cx.executor().allow_parking();
    cx.update(nx_ui::init);
    cx.update(QueryCache::install);
    cx.update(notrelix_desktop::bind_keys);
}

fn frame(cx: &mut TestAppContext, handle: AnyWindowHandle) {
    cx.run_until_parked();
    cx.update_window(handle, |_, window, cx| window.render_frame(cx))
        .expect("window");
}

fn present(cx: &mut TestAppContext, handle: AnyWindowHandle, label: &str) -> bool {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        window.try_find_by_label(label).is_some()
    })
    .expect("window")
}

fn shows(cx: &mut TestAppContext, handle: AnyWindowHandle, id: &'static str) -> bool {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| window.try_find(id).is_some())
        .expect("window")
}

fn shows_id(cx: &mut TestAppContext, handle: AnyWindowHandle, id: String) -> bool {
    frame(cx, handle);
    let id: gpui_kit::ElementId = gpui_kit::SharedString::from(id).into();
    cx.update_window(handle, |_, window, _| window.try_find(id).is_some())
        .expect("window")
}

fn wait_until(
    cx: &mut TestAppContext,
    handle: AnyWindowHandle,
    mut done: impl FnMut(&mut TestAppContext, AnyWindowHandle) -> bool,
) {
    for _ in 0..5000 {
        cx.executor().advance_clock(Duration::from_millis(10));
        frame(cx, handle);
        if done(cx, handle) {
            return;
        }
        std::thread::sleep(Duration::from_millis(2));
    }
    panic!("the screen never reached the expected state");
}

fn click(cx: &mut TestAppContext, handle: AnyWindowHandle, id: impl Into<gpui_kit::ElementId>) {
    let id = id.into();
    frame(cx, handle);
    cx.update_window(handle, |_, window, cx| {
        window.click(id, cx);
    })
    .expect("window");
    frame(cx, handle);
}

fn eid(id: impl Into<String>) -> gpui_kit::ElementId {
    gpui_kit::SharedString::from(id.into()).into()
}

/// What the screen starts with in its cache. A key seeded here keeps a fetcher that never answers (the first holder of a
/// key owns its fetcher), so a test that needs a key to refetch from the server leaves it out and serves it instead.
type Seeds = fn(&mut gpui_kit::App, &main_board::Ids);

fn all(cx: &mut gpui_kit::App, ids: &main_board::Ids) {
    main_board::seed(cx, ids);
    messaging_board::seed_inbox(cx, ids);
    messaging_board::seed_chat(cx, ids);
}

fn nothing(_: &mut gpui_kit::App, _: &main_board::Ids) {}

/// Everything but the conversation: its channels, messages and unread counts come from the mock server.
fn all_but_chat(cx: &mut gpui_kit::App, ids: &main_board::Ids) {
    main_board::seed(cx, ids);
    messaging_board::seed_inbox(cx, ids);
    QueryCache::seed(cx, keys::members(ids.active), messaging_board::members());
}

struct Screen {
    handle: AnyWindowHandle,
    shell: Entity<Shell>,
    realtime: Entity<Realtime>,
}

/// A shell on `api`, with the boards' data seeded, a realtime end that takes frames by hand, on `route`.
fn open(cx: &mut TestAppContext, api: Api, seed: Seeds, route: Route) -> Screen {
    setup(cx);
    let ids = main_board::ids();
    cx.update(|cx| seed(cx, &ids));
    let scope = main_board::scope(&ids);
    let (handle, shell) = cx.update(|cx| {
        gpui_kit::open_window(
            WindowOptions {
                window_bounds: Some(WindowBounds::Windowed(Bounds {
                    origin: point(px(0.), px(0.)),
                    size: size(px(1440.), px(900.)),
                })),
                ..Default::default()
            },
            cx,
            move |_, cx| cx.new(|cx| Shell::new(api, scope, deps(), cx)),
        )
        .expect("window")
    });
    let me = messaging_board::people().me;
    let realtime =
        cx.update(|cx| Realtime::offline(Some(me), Some(main_board::ACCOUNT), ids.active, cx));
    shell.update(cx, |shell, cx| {
        shell.set_realtime(realtime.clone());
        shell.go(route, cx);
    });
    frame(cx, handle);
    Screen {
        handle,
        shell,
        realtime,
    }
}

fn feed(cx: &mut TestAppContext, screen: &Screen, incoming: Incoming) {
    screen.realtime.update(cx, |r, cx| r.apply(incoming, cx));
    cx.run_until_parked();
}

fn event(kind: &str, workspace: Uuid, resource: Option<Uuid>) -> Incoming {
    Incoming::Event(Event {
        subscription_id: "x".into(),
        event_id: Uuid::new_v4().to_string(),
        event_type: kind.into(),
        stream_key: "s".into(),
        stream_version: 1,
        resource_id: resource,
        workspace_id: Some(workspace),
        payload_omitted: true,
        payload: None,
    })
}

fn inbox_view(cx: &mut TestAppContext, screen: &Screen) -> Entity<InboxView> {
    screen
        .shell
        .read_with(cx, |s, _| s.inbox_view().cloned())
        .expect("the inbox view exists")
}

fn chat_view(cx: &mut TestAppContext, screen: &Screen) -> Entity<ChatView> {
    cx.update_window(screen.handle, |_, window, cx| {
        screen.shell.update(cx, |s, cx| s.ensure_chat(window, cx))
    })
    .expect("window");
    screen
        .shell
        .read_with(cx, |s, _| s.chat_view().cloned())
        .expect("the chat view exists")
}

fn row(n: u128) -> String {
    format!("inbox-row-{}", Uuid::from_u128(0x9000 + n))
}

const W: &str = "/api/v1/workspaces";

// ─── Inbox ──────────────────────────────────────────────────────────────────────────────────────────────────────

#[gpui_kit::test]
fn the_inbox_draws_the_boards_rows_and_the_tabs_filter_them(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let screen = open(cx, rig.dead_api("http://127.0.0.1:9"), all, Route::Inbox);
    for n in 1..=7 {
        assert!(shows_id(cx, screen.handle, row(n)), "row {n}");
    }
    assert!(present(
        cx,
        screen.handle,
        "Chưa đọc. Trần Minh Quân gửi bạn duyệt"
    ));
    // "Nhắc tên" keeps the mention only; "Chờ duyệt" the approval request only.
    click(cx, screen.handle, "inbox-tab-mention");
    assert!(shows_id(cx, screen.handle, row(2)));
    assert!(!shows_id(cx, screen.handle, row(1)));
    click(cx, screen.handle, "inbox-tab-approval");
    assert!(shows_id(cx, screen.handle, row(1)));
    assert!(!shows_id(cx, screen.handle, row(2)));
    click(cx, screen.handle, "inbox-tab-unread");
    assert!(
        !shows_id(cx, screen.handle, row(5)),
        "a read one is not unread"
    );
    assert!(shows_id(cx, screen.handle, row(4)));
}

#[gpui_kit::test]
fn the_inbox_draws_loading_empty_and_error(cx: &mut TestAppContext) {
    // Error: nothing seeded and nothing reachable.
    let rig = Rig::new();
    let screen = open(
        cx,
        rig.dead_api("http://127.0.0.1:9"),
        nothing,
        Route::Inbox,
    );
    wait_until(cx, screen.handle, |cx, h| shows(cx, h, "inbox-error"));
    assert!(shows(cx, screen.handle, "inbox-retry") || present(cx, screen.handle, "Thử lại"));

    // Loading, then empty.
    let rig = Rig::new();
    rig.mount(
        Mock::given(method("GET"))
            .and(path_regex(r"/inbox$"))
            .respond_with(
                ResponseTemplate::new(200)
                    .set_body_json(json!({ "items": [] }))
                    .set_delay(Duration::from_millis(400)),
            ),
    );
    let api = rig.api();
    let screen = open(cx, api, nothing, Route::Inbox);
    assert!(shows(cx, screen.handle, "inbox-loading"));
    wait_until(cx, screen.handle, |cx, h| shows(cx, h, "inbox-empty"));
}

#[gpui_kit::test]
fn opening_a_notification_marks_it_read_and_the_badge_follows(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let first = Uuid::from_u128(0x9001);
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(format!(r"{W}/[^/]+/inbox/{first}/read$")))
            .respond_with(ResponseTemplate::new(200)),
    );
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, all, Route::Inbox);
    assert!(present(cx, screen.handle, "8 chưa đọc"));
    click(cx, screen.handle, eid(row(1)));
    // At once: the entry is read and the sidebar badge is 7, before the server answers.
    let view = inbox_view(cx, &screen);
    assert_eq!(
        view.read_with(cx, |v, cx| v.entry(first, cx).map(|e| e.unread)),
        Some(false)
    );
    assert!(present(cx, screen.handle, "7 chưa đọc"));
    wait_until(cx, screen.handle, |_, _| {
        !rig.requests("POST", "/inbox/*/read").is_empty()
    });
}

#[gpui_kit::test]
fn approving_shows_at_once_and_a_refusal_puts_the_buttons_back_with_a_reason(
    cx: &mut TestAppContext,
) {
    let rig = Rig::new();
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(r"/inbox/"))
            .respond_with(ResponseTemplate::new(200)),
    );
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(r"/approvals/"))
            .respond_with(
                ResponseTemplate::new(403)
                    .set_body_json(json!({ "status": 403, "errorCode": "forbidden" }))
                    .set_delay(Duration::from_millis(500)),
            ),
    );
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, all, Route::Inbox);
    click(cx, screen.handle, eid(row(1)));
    assert!(shows(cx, screen.handle, "inbox-approve"));
    click(cx, screen.handle, "inbox-approve");
    assert!(
        !shows(cx, screen.handle, "inbox-approve"),
        "answered at once"
    );
    // The server refuses: the buttons are back, and the screen says why.
    wait_until(cx, screen.handle, |cx, h| shows(cx, h, "inbox-failure"));
    assert!(shows(cx, screen.handle, "inbox-approve"));
    assert_eq!(rig.requests("POST", "/approvals/*/decision").len(), 1);
}

#[gpui_kit::test]
fn a_snooze_leaves_the_list_and_tells_the_server_when_it_comes_back(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.mount(Mock::given(method("POST")).respond_with(ResponseTemplate::new(204)));
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, all, Route::Inbox);
    click(cx, screen.handle, eid(row(2)));
    click(cx, screen.handle, "inbox-snooze");
    click(cx, screen.handle, eid("snooze-Tomorrow"));
    assert!(!shows_id(cx, screen.handle, row(2)), "the row left at once");
    wait_until(cx, screen.handle, |_, _| {
        !rig.requests("POST", "/inbox/*/snooze").is_empty()
    });
    let body: Value =
        serde_json::from_slice(&rig.requests("POST", "/inbox/*/snooze")[0].body).expect("json");
    // 08:00 tomorrow in Vietnam (UTC+7), from Monday 12 October 09:41.
    assert_eq!(body["until"], "2026-10-13T01:00:00Z");
}

#[gpui_kit::test]
fn done_removes_the_row_and_mark_all_read_clears_the_unread_dots(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.mount(Mock::given(method("POST")).respond_with(ResponseTemplate::new(200)));
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, all, Route::Inbox);
    click(cx, screen.handle, eid(row(3)));
    click(cx, screen.handle, "inbox-done");
    assert!(!shows_id(cx, screen.handle, row(3)));
    click(cx, screen.handle, "inbox-read-all");
    let view = inbox_view(cx, &screen);
    let unread = view.read_with(cx, |v, cx| {
        (1..=7)
            .filter(|n| {
                v.entry(Uuid::from_u128(0x9000 + n), cx)
                    .is_some_and(|e| e.unread)
            })
            .count()
    });
    assert_eq!(unread, 0);
    wait_until(cx, screen.handle, |_, _| {
        !rig.requests("POST", "/inbox/read-all").is_empty()
    });
}

#[gpui_kit::test]
fn an_inbox_frame_from_the_gateway_updates_the_unread_badge_live(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let ids = main_board::ids();
    let calls = Arc::new(AtomicUsize::new(0));
    let counted = calls.clone();
    rig.mount(
        Mock::given(method("GET"))
            .and(path("/api/v1/inbox/summary"))
            .respond_with(move |_: &Request| {
                // The first read says 8; every read after the gateway's frame says 9.
                let unread = if counted.fetch_add(1, Ordering::SeqCst) == 0 { 8 } else { 9 };
                ResponseTemplate::new(200).set_body_json(json!({
                    "perWorkspace": [{ "workspaceId": ids.active, "unread": unread }], "total": unread
                }))
            }),
    );
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, nothing, Route::Home);
    let on_rail = |n: i32| format!("{}, {n} chưa đọc", copy::ALL_WORKSPACES);
    wait_until(cx, screen.handle, |cx, h| present(cx, h, &on_rail(8)));
    feed(cx, &screen, event("inbox.changed", ids.active, None));
    wait_until(cx, screen.handle, |cx, h| present(cx, h, &on_rail(9)));
    assert_eq!(
        calls.load(Ordering::SeqCst),
        2,
        "one read at start, one after the frame"
    );
}

// ─── Chat ───────────────────────────────────────────────────────────────────────────────────────────────────────

fn typing(cx: &mut TestAppContext, screen: &Screen) {
    let chat = messaging_board::chat_ids();
    feed(
        cx,
        screen,
        Incoming::Typing {
            channel: chat.erp_q4,
            user: messaging_board::people().anh,
            expires_in: Duration::from_secs(600),
        },
    );
}

#[gpui_kit::test]
fn chat_draws_the_conversation_the_typing_line_and_opens_a_thread(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let screen = open(cx, rig.dead_api("http://127.0.0.1:9"), all, Route::Chat);
    chat_view(cx, &screen);
    frame(cx, screen.handle);
    assert!(present(
        cx,
        screen.handle,
        "Đỗ Khánh Linh: Em đã đối chiếu xong 200 khách lớn nhất trên môi trường UAT. Lệch 2 khách do trùng mã số thuế, em gửi danh sách trong thread."
    ));
    assert!(present(cx, screen.handle, "Kênh erp-q4"));
    assert!(!shows(cx, screen.handle, "typing-line"));
    typing(cx, &screen);
    frame(cx, screen.handle);
    assert!(present(cx, screen.handle, "Phan Ngọc Anh đang nhập…"));
    // The sidebar badges, then a thread.
    assert!(present(cx, screen.handle, "ke-toan, 3 tin chưa đọc"));
    let root = messaging_board::chat_ids().root;
    click(cx, screen.handle, eid(format!("thread-link-{root}")));
    assert!(shows(cx, screen.handle, "thread-panel"));
    assert!(
        shows_id(
            cx,
            screen.handle,
            format!("reply-{}", Uuid::from_u128(0xd008))
        ),
        "the thread's replies are drawn"
    );
    click(cx, screen.handle, "thread-close");
    assert!(!shows(cx, screen.handle, "thread-panel"));
}

#[gpui_kit::test]
fn a_typing_signal_expires(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let screen = open(cx, rig.dead_api("http://127.0.0.1:9"), all, Route::Chat);
    chat_view(cx, &screen);
    let chat = messaging_board::chat_ids();
    feed(
        cx,
        &screen,
        Incoming::Typing {
            channel: chat.erp_q4,
            user: messaging_board::people().anh,
            expires_in: Duration::from_millis(1),
        },
    );
    std::thread::sleep(Duration::from_millis(20));
    let still = screen
        .realtime
        .read_with(cx, |r, _| r.typing(chat.erp_q4).len());
    assert_eq!(still, 0);
}

fn echo_send() -> impl Fn(&Request) -> ResponseTemplate {
    |req: &Request| {
        let body: Value = serde_json::from_slice(&req.body).unwrap_or(Value::Null);
        ResponseTemplate::new(201).set_body_json(json!({
            "id": Uuid::new_v4(), "sequence": 99, "authorId": messaging_board::people().me,
            "kind": "user", "content": body["content"], "createdAt": "2026-10-12T02:41:30Z",
            "clientMessageId": body["clientMessageId"]
        }))
    }
}

#[gpui_kit::test]
fn a_send_shows_as_sending_then_is_stored_and_the_pending_row_goes(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let chat = messaging_board::chat_ids();
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(r"/chat/spaces/[^/]+/messages$"))
            .respond_with(echo_send()),
    );
    rig.mount(
        Mock::given(method("PUT"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({}))),
    );
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, all, Route::Chat);
    let view = chat_view(cx, &screen);
    let composer = view.read_with(cx, |v, _| v.composer());
    cx.update_window(screen.handle, |_, window, cx| {
        composer.update(cx, |input, cx| input.set_value("xin chào", window, cx));
        view.update(cx, |v, cx| v.send(window, cx));
    })
    .expect("window");
    frame(cx, screen.handle);
    assert!(
        present(cx, screen.handle, "Đang gửi: xin chào")
            || present(cx, screen.handle, "Nguyễn Thu Hà: xin chào"),
        "the send is on screen at once"
    );
    // Stored: the message is there under its author and no pending copy remains.
    wait_until(cx, screen.handle, |cx, h| {
        present(cx, h, "Nguyễn Thu Hà: xin chào")
    });
    assert!(view.read_with(cx, |v, _| v.outbox().of(chat.erp_q4, None).is_empty()));
    assert_eq!(rig.requests("POST", "/chat/spaces/*/messages").len(), 1);
}

#[gpui_kit::test]
fn a_failed_send_keeps_its_text_offers_a_retry_and_a_retry_posts_it_once(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let chat = messaging_board::chat_ids();
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(r"/chat/spaces/[^/]+/messages$"))
            .respond_with(ResponseTemplate::new(503))
            .up_to_n_times(1),
    );
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(r"/chat/spaces/[^/]+/messages$"))
            .respond_with(echo_send()),
    );
    rig.mount(
        Mock::given(method("PUT"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({}))),
    );
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, all, Route::Chat);
    let view = chat_view(cx, &screen);
    let composer = view.read_with(cx, |v, _| v.composer());
    cx.update_window(screen.handle, |_, window, cx| {
        composer.update(cx, |input, cx| input.set_value("giữ lại", window, cx));
        view.update(cx, |v, cx| v.send(window, cx));
    })
    .expect("window");
    wait_until(cx, screen.handle, |cx, h| {
        present(cx, h, "Chưa gửi được: giữ lại")
    });
    let client_id = view.read_with(cx, |v, _| {
        v.outbox().of(chat.erp_q4, None)[0].client_id.clone()
    });
    click(cx, screen.handle, eid(format!("retry-{client_id}")));
    wait_until(cx, screen.handle, |cx, h| {
        present(cx, h, "Nguyễn Thu Hà: giữ lại")
    });
    let posts = rig.requests("POST", "/chat/spaces/*/messages");
    assert_eq!(posts.len(), 2, "one try and one retry");
    let ids: Vec<Value> = posts
        .iter()
        .map(|r| serde_json::from_slice::<Value>(&r.body).expect("json")["clientMessageId"].clone())
        .collect();
    assert_eq!(ids[0], ids[1], "the retry goes under the same client id");
}

#[gpui_kit::test]
fn a_failed_send_can_be_discarded(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let chat = messaging_board::chat_ids();
    let screen = open(cx, rig.dead_api("http://127.0.0.1:9"), all, Route::Chat);
    let view = chat_view(cx, &screen);
    let composer = view.read_with(cx, |v, _| v.composer());
    cx.update_window(screen.handle, |_, window, cx| {
        composer.update(cx, |input, cx| input.set_value("bỏ đi", window, cx));
        view.update(cx, |v, cx| v.send(window, cx));
    })
    .expect("window");
    wait_until(cx, screen.handle, |cx, h| {
        present(cx, h, "Chưa gửi được: bỏ đi")
    });
    let client_id = view.read_with(cx, |v, _| {
        v.outbox().of(chat.erp_q4, None)[0].client_id.clone()
    });
    click(cx, screen.handle, eid(format!("discard-{client_id}")));
    assert!(!present(cx, screen.handle, "Chưa gửi được: bỏ đi"));
}

#[gpui_kit::test]
fn a_thread_reply_goes_to_the_threads_path(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let chat = messaging_board::chat_ids();
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(format!(
                r"/chat/messages/{}/replies$",
                chat.root
            )))
            .respond_with(echo_send()),
    );
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
    );
    let api = rig.api();
    let screen = open(cx, api, all, Route::Chat);
    let view = chat_view(cx, &screen);
    cx.update_window(screen.handle, |_, window, cx| {
        view.update(cx, |v, cx| v.open_thread(chat.root, window, cx));
    })
    .expect("window");
    frame(cx, screen.handle);
    let composer = view
        .read_with(cx, |v, _| v.thread_composer())
        .expect("thread composer");
    cx.update_window(screen.handle, |_, window, cx| {
        composer.update(cx, |input, cx| input.set_value("đã rõ", window, cx));
        view.update(cx, |v, cx| v.reply(window, cx));
    })
    .expect("window");
    wait_until(cx, screen.handle, |_, _| {
        !rig.requests("POST", "/chat/messages/*/replies").is_empty()
    });
    let body: Value =
        serde_json::from_slice(&rig.requests("POST", "/chat/messages/*/replies")[0].body)
            .expect("json");
    assert_eq!(body["content"], "đã rõ");
    assert_eq!(body["alsoSendToChannel"], false);
}

#[gpui_kit::test]
fn a_message_from_the_gateway_appears_through_a_refetch(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let ids = main_board::ids();
    let chat = messaging_board::chat_ids();
    let p = messaging_board::people();
    let message = |n: u128, author: Uuid, text: &str| {
        json!({
            "id": Uuid::from_u128(0xd000 + n), "sequence": n, "authorId": author, "kind": "user",
            "content": text, "createdAt": "2026-10-12T02:00:00Z"
        })
    };
    let calls = Arc::new(AtomicUsize::new(0));
    let counted = calls.clone();
    let first = message(1, p.linh, "Xin chào");
    let second = message(2, p.quan, "Tin mới từ web");
    rig.mount(
        Mock::given(method("GET"))
            .and(path_regex(r"/chat/spaces/[^/]+/messages$"))
            .respond_with(move |_: &Request| {
                // What the server says before the frame, and after it: one message more, from the web.
                let items = if counted.fetch_add(1, Ordering::SeqCst) == 0 {
                    vec![first.clone()]
                } else {
                    vec![first.clone(), second.clone()]
                };
                ResponseTemplate::new(200)
                    .set_body_json(json!({ "items": items, "hasOlder": false, "hasNewer": false }))
            }),
    );
    rig.mount(
        Mock::given(method("GET"))
            .and(path_regex(r"/chat/channels$"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!([
                { "id": chat.erp_q4, "name": "erp-q4", "kind": "public", "isMember": true, "position": 1.0 }
            ]))),
    );
    rig.mount(
        Mock::given(method("GET"))
            .and(path_regex(r"/chat/me/unread$"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({
                "totalUnread": 0, "totalMentions": 0, "spaces": []
            }))),
    );
    rig.mount(
        Mock::given(method("PUT"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({}))),
    );
    rig.mount(
        Mock::given(method("GET"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!([]))),
    );
    let api = rig.api();
    let screen = open(cx, api, all_but_chat, Route::Chat);
    chat_view(cx, &screen);
    wait_until(cx, screen.handle, |cx, h| {
        present(cx, h, "Đỗ Khánh Linh: Xin chào")
    });
    assert!(!present(
        cx,
        screen.handle,
        "Trần Minh Quân: Tin mới từ web"
    ));
    feed(
        cx,
        &screen,
        event("chat.message.created", ids.active, Some(chat.erp_q4)),
    );
    wait_until(cx, screen.handle, |cx, h| {
        present(cx, h, "Trần Minh Quân: Tin mới từ web")
    });
}

// ─── Following the end of the list ──────────────────────────────────────────────────────────────────────────────

fn long_history(count: i64) -> MessagePage {
    let me = messaging_board::people().quan;
    let base = main_board::now() - chrono::Duration::minutes(count);
    MessagePage {
        items: (1..=count)
            .map(|n| Message {
                id: Uuid::from_u128(0xf000 + n as u128),
                sequence: n,
                author: me,
                kind: MessageKind::User,
                text: Some(format!("tin số {n}")),
                created_at: base + chrono::Duration::minutes(n),
                edited: false,
                deleted: false,
                client_message_id: None,
                thread_root: None,
                reply_count: 0,
                last_reply_at: None,
                attachments: Vec::new(),
            })
            .collect(),
        has_older: false,
        has_newer: false,
    }
}

fn arrives(cx: &mut TestAppContext, sequence: i64) {
    let ids = main_board::ids();
    let chat = messaging_board::chat_ids();
    let mut next = long_history(1).items.remove(0);
    next.id = Uuid::from_u128(0xf000 + sequence as u128);
    next.sequence = sequence;
    next.text = Some(format!("tin số {sequence}"));
    next.created_at = main_board::now();
    cx.update(|cx| {
        QueryCache::update::<MessagePage>(
            cx,
            &keys::chat_messages(ids.active, chat.erp_q4),
            |page| page.items.push(next.clone()),
        );
    });
    cx.run_until_parked();
}

fn long_chat(cx: &mut TestAppContext) -> (Screen, Entity<ChatView>) {
    let rig = Rig::new();
    let ids = main_board::ids();
    let chat = messaging_board::chat_ids();
    let screen = open(cx, rig.dead_api("http://127.0.0.1:9"), all, Route::Chat);
    cx.update(|cx| {
        QueryCache::seed(
            cx,
            keys::chat_messages(ids.active, chat.erp_q4),
            long_history(60),
        )
    });
    let view = chat_view(cx, &screen);
    frame(cx, screen.handle);
    frame(cx, screen.handle);
    std::mem::forget(rig);
    (screen, view)
}

#[gpui_kit::test]
fn a_reader_at_the_end_follows_a_new_message(cx: &mut TestAppContext) {
    let (screen, view) = long_chat(cx);
    assert!(view.read_with(cx, |v, _| v.tail().at_end()));
    arrives(cx, 61);
    frame(cx, screen.handle);
    frame(cx, screen.handle);
    assert!(!shows(cx, screen.handle, "chat-jump-latest"));
    assert!(present(cx, screen.handle, "Trần Minh Quân: tin số 61"));
}

#[gpui_kit::test]
fn a_reader_who_scrolled_up_stays_put_and_gets_a_jump_to_latest_that_counts_what_they_missed(
    cx: &mut TestAppContext,
) {
    let (screen, view) = long_chat(cx);
    let list = view.read_with(cx, |v, _| v.list_state());
    list.scroll_by(px(-900.));
    view.update(cx, |v, cx| v.reader_scrolled(false, cx));
    frame(cx, screen.handle);
    assert!(
        !present(cx, screen.handle, "Trần Minh Quân: tin số 60"),
        "scrolled away from the end"
    );
    arrives(cx, 61);
    arrives(cx, 62);
    frame(cx, screen.handle);
    frame(cx, screen.handle);
    assert!(
        !present(cx, screen.handle, "Trần Minh Quân: tin số 62"),
        "the reader was not moved"
    );
    assert!(present(cx, screen.handle, "2 tin mới"));
    click(cx, screen.handle, "chat-jump-latest");
    frame(cx, screen.handle);
    frame(cx, screen.handle);
    assert!(present(cx, screen.handle, "Trần Minh Quân: tin số 62"));
    assert!(!shows(cx, screen.handle, "chat-jump-latest"));
}

#[gpui_kit::test]
fn the_typing_line_is_followed_by_a_reader_at_the_end(cx: &mut TestAppContext) {
    let (screen, _view) = long_chat(cx);
    typing(cx, &screen);
    frame(cx, screen.handle);
    frame(cx, screen.handle);
    assert!(present(cx, screen.handle, "Phan Ngọc Anh đang nhập…"));
}
