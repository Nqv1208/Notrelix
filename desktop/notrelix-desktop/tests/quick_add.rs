//! Quick-Add in a headless window against a mock server through the real session: what the form shows, the checks
//! before a creation, the calls a creation makes and in which order, and what each way it can fail says.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    copy,
    fixtures::main_board,
    quick_add::{self, Due, Invalid, QuickAdd},
};
use nx_api::{
    Api, Runtime,
    cache::QueryCache,
    keys,
    search::BoardForm,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{method, path, path_regex},
};

fn id(n: u128) -> String {
    Uuid::from_u128(n).to_string()
}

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

    fn server(&self) -> &MockServer {
        &self.server
    }

    fn mount(&self, mock: Mock) {
        self.runtime.handle().block_on(mock.mount(self.server()));
    }

    fn calls(&self) -> Vec<(String, String)> {
        self.runtime
            .handle()
            .block_on(self.server().received_requests())
            .unwrap_or_default()
            .iter()
            .filter(|r| !r.url.path().ends_with("/auth/login"))
            .map(|r| (r.method.to_string(), r.url.path().to_owned()))
            .collect()
    }

    fn api(&self) -> Api {
        self.mount(
            Mock::given(method("POST"))
                .and(path("/api/v1/auth/login"))
                .respond_with(ResponseTemplate::new(200).set_body_json(json!({
                    "accessToken": "access-1", "refreshToken": "refresh-1",
                    "user": { "id": main_board::user(), "email": "ha@minhan.vn", "name": "Nguyễn Thu Hà", "emailConfirmed": true }
                }))),
        );
        let api = Api::new(
            &self.server().uri(),
            self.runtime.handle().clone(),
            Arc::new(Vault::new(Box::new(MemoryStore::default()))),
            Arc::new(AlwaysLaunched),
        )
        .expect("api");
        self.runtime
            .handle()
            .block_on(api.login("ha@minhan.vn", "x"))
            .expect("sign in");
        api
    }

    /// The board's lists, statuses and people. The last of the two answers comes late, so a test that acts once the
    /// call was sent, and not once the form has its data, fails every time instead of now and then.
    fn board(&self, board: Uuid) {
        self.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/boards/{board}/full")))
                .respond_with(ResponseTemplate::new(200).set_body_json(json!({
                    "id": board, "title": "Triển khai ERP Q4",
                    "lists": [{ "id": id(0x11), "title": "Cần làm" }, { "id": id(0x12), "title": "Đang làm" }],
                    "columns": [{ "id": id(0x21), "fieldType": "Status", "name": "Trạng thái", "options": [
                        { "id": id(0x31), "name": "Cần làm", "category": "todo" },
                        { "id": id(0x32), "name": "Đang làm", "category": "in_progress" }
                    ] }],
                    "members": []
                }))),
        );
        self.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/boards/{board}/people")))
                .respond_with(
                    ResponseTemplate::new(200)
                        .set_body_json(json!([
                            { "userId": main_board::user(), "name": "Nguyễn Thu Hà" },
                            { "userId": id(0xb1), "name": "Trần Minh Quân" }
                        ]))
                        .set_delay(Duration::from_millis(200)),
                ),
        );
    }

    fn creation(&self, board: Uuid) {
        self.mount(
            Mock::given(method("POST"))
                .and(path(format!("/api/v1/boards/{board}/items")))
                .respond_with(ResponseTemplate::new(200).set_body_json(
                    json!({ "id": id(0x99), "groupId": id(0x11), "name": "x", "version": 1 }),
                )),
        );
        self.mount(
            Mock::given(method("PATCH"))
                .and(path_regex(r"/board-items/.*/status$"))
                .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "version": 2 }))),
        );
        self.mount(
            Mock::given(method("POST"))
                .and(path_regex(r"/board-items/.*/assignees$"))
                .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "version": 3 }))),
        );
    }

    fn request_bodies(&self, suffix: &str) -> Vec<Value> {
        self.runtime
            .handle()
            .block_on(self.server().received_requests())
            .unwrap_or_default()
            .iter()
            .filter(|r| r.url.path().ends_with(suffix))
            .filter_map(|r| serde_json::from_slice(&r.body).ok())
            .collect()
    }
}

fn open(cx: &mut TestAppContext, rig: &Rig, api: Api) -> (AnyWindowHandle, Entity<QuickAdd>) {
    cx.executor().allow_parking();
    cx.update(nx_ui::init);
    cx.update(QueryCache::install);
    let ids = main_board::ids();
    cx.update(|cx| main_board::seed(cx, &ids));
    let _ = rig;
    let args = quick_add::Args {
        api,
        scope: main_board::scope(&ids),
        deps: main_board::deps(None),
        workspace: ids.active,
        workspace_name: "Minh An Group".into(),
        board: Some(ids.erp),
    };
    let (handle, quick) = cx.update(|cx| {
        gpui_kit::open_window(
            WindowOptions {
                window_bounds: Some(WindowBounds::Windowed(Bounds {
                    origin: point(px(0.), px(0.)),
                    // Taller than the form: the headless window does not follow the form's own resize.
                    size: size(px(quick_add::WIDTH), px(quick_add::HEIGHT + 400.)),
                })),
                ..Default::default()
            },
            cx,
            move |window, cx| cx.new(|cx| QuickAdd::new(args, window, cx)),
        )
        .expect("window")
    });
    (handle, quick)
}

fn frame(cx: &mut TestAppContext, handle: AnyWindowHandle) {
    cx.run_until_parked();
    // The form closes itself when its last call is answered, and that answer can land while the queue drains above,
    // so the window is checked after the drain, not before it.
    if cx.windows().contains(&handle) {
        cx.update_window(handle, |_, window, cx| window.render_frame(cx))
            .expect("window");
    }
}

fn wait_until(
    cx: &mut TestAppContext,
    handle: AnyWindowHandle,
    mut done: impl FnMut(&mut TestAppContext) -> bool,
) {
    for _ in 0..3000 {
        cx.executor().advance_clock(Duration::from_millis(10));
        frame(cx, handle);
        if done(cx) {
            return;
        }
        std::thread::sleep(Duration::from_millis(2));
    }
    panic!("never reached the expected state");
}

fn click(cx: &mut TestAppContext, handle: AnyWindowHandle, id: &'static str) {
    frame(cx, handle);
    cx.update_window(handle, |_, window, cx| {
        window.click(id, cx);
    })
    .expect("window");
    frame(cx, handle);
}

/// The line under the form, if there is one.
fn message(cx: &mut TestAppContext, handle: AnyWindowHandle) -> Option<String> {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        window
            .try_find("qa-message")
            .and_then(|m| m.label().map(str::to_owned))
    })
    .expect("window")
}

/// Gives the form its board's choices, whatever the server does.
fn form_arrives(cx: &mut TestAppContext, form: BoardForm) {
    let ids = main_board::ids();
    cx.update(|cx| QueryCache::seed(cx, keys::board_form(ids.active, ids.erp), form));
    cx.run_until_parked();
}

fn fill(cx: &mut TestAppContext, handle: AnyWindowHandle, quick: &Entity<QuickAdd>, title: &str) {
    cx.update_window(handle, |_, window, cx| {
        quick.update(cx, |q, cx| q.fill(title, "", window, cx))
    })
    .expect("window");
    frame(cx, handle);
}

/// Waits until the form holds what the board's calls answered. Creating needs it, and a call that was sent is not yet
/// an answer the form has.
fn ready(cx: &mut TestAppContext, handle: AnyWindowHandle, quick: &Entity<QuickAdd>) {
    wait_until(cx, handle, |cx| quick.read_with(cx, |q, cx| q.is_ready(cx)));
}

#[gpui_kit::test]
fn the_form_shows_the_boards_choices(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.board(main_board::ids().erp);
    let (handle, quick) = open(cx, &rig, rig.api());
    ready(cx, handle, &quick);
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        // The four choices, each named for what it holds: the board, the first status, the creator, no due day.
        window.find_by_label("Board: Triển khai ERP Q4");
        window.find_by_label("Trạng thái: Cần làm");
        window.find_by_label("Người phụ trách: Nguyễn Thu Hà");
        window.find_by_label("Hạn chót: Không có hạn");
        window.find_by_label(copy::QA_NAME_LABEL);
        window.find_by_label("Tạo việc");
        window.find_by_label("Huỷ");
        window.find_by_label("Đóng");
    })
    .expect("window");
}

#[gpui_kit::test]
fn an_empty_name_is_refused_and_nothing_is_sent(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.board(main_board::ids().erp);
    rig.creation(main_board::ids().erp);
    let (handle, quick) = open(cx, &rig, rig.api());
    ready(cx, handle, &quick);
    click(cx, handle, "qa-create");
    assert_eq!(
        quick.read_with(cx, |q, _| q.invalid()),
        Some(Invalid::NameMissing)
    );
    cx.update_window(handle, |_, window, _| {
        assert_eq!(
            window.find("qa-message").label(),
            Some(copy::QA_NAME_MISSING)
        );
    })
    .expect("window");
    assert!(
        !rig.calls().iter().any(|(m, _)| m == "POST"),
        "no creation was sent: {:?}",
        rig.calls()
    );
    // Typing clears the line.
    fill(cx, handle, &quick, "Gửi báo cáo công nợ");
    assert_eq!(quick.read_with(cx, |q, _| q.invalid()), None);
}

#[gpui_kit::test]
fn creating_before_the_board_has_loaded_says_so_until_it_has(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let ids = main_board::ids();
    // The server holds the answer for an hour: the board is loading for as long as the test needs it to be.
    rig.mount(
        Mock::given(method("GET"))
            .and(path(format!("/api/v1/boards/{}/full", ids.erp)))
            .respond_with(ResponseTemplate::new(200).set_delay(Duration::from_secs(3600))),
    );
    let (handle, quick) = open(cx, &rig, rig.api());
    fill(cx, handle, &quick, "Gửi báo cáo");
    click(cx, handle, "qa-create");
    assert_eq!(message(cx, handle).as_deref(), Some(copy::QA_LOADING_BOARD));
    // The board arrives: the line is no longer true, and nothing is created behind the person's back.
    form_arrives(cx, BoardForm::default());
    assert!(quick.read_with(cx, |q, cx| q.is_ready(cx)));
    assert_eq!(message(cx, handle), None);
    assert!(!quick.read_with(cx, |q, _| q.is_creating()));
}

#[gpui_kit::test]
fn a_board_that_could_not_be_read_is_told_and_creating_again_reads_it_again(
    cx: &mut TestAppContext,
) {
    let rig = Rig::new();
    let ids = main_board::ids();
    rig.mount(
        Mock::given(method("GET"))
            .and(path(format!("/api/v1/boards/{}/full", ids.erp)))
            .respond_with(ResponseTemplate::new(500).set_body_json(json!({ "status": 500 })))
            // The board that works, mounted below, goes before this one.
            .with_priority(9),
    );
    let (handle, quick) = open(cx, &rig, rig.api());
    fill(cx, handle, &quick, "Gửi báo cáo");
    click(cx, handle, "qa-create");
    wait_until(cx, handle, |cx| {
        message(cx, handle).as_deref() == Some(copy::QA_LOAD_FAILED)
    });
    // The server is well again: the first press reads the board, the second one creates.
    rig.board(ids.erp);
    rig.creation(ids.erp);
    click(cx, handle, "qa-create");
    ready(cx, handle, &quick);
    assert_eq!(message(cx, handle), None);
    assert!(
        rig.request_bodies("/items").is_empty(),
        "nothing is created until the person asks again"
    );
    click(cx, handle, "qa-create");
    wait_until(cx, handle, |cx| cx.windows().is_empty());
    assert_eq!(rig.request_bodies("/items").len(), 1);
}

#[gpui_kit::test]
fn choosing_another_board_drops_what_was_said_about_the_first(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let (handle, quick) = open(cx, &rig, rig.api());
    form_arrives(cx, BoardForm::default());
    fill(cx, handle, &quick, "Gửi báo cáo");
    click(cx, handle, "qa-create");
    assert_eq!(message(cx, handle).as_deref(), Some(copy::QA_NO_LIST));
    let first = quick.read_with(cx, |q, _| q.board());
    click(cx, handle, "qa-board");
    cx.update_window(handle, |_, window, cx| {
        window.click(("qa-option", 1usize), cx);
    })
    .expect("window");
    assert_ne!(quick.read_with(cx, |q, _| q.board()), first);
    assert_eq!(message(cx, handle), None);
}

#[gpui_kit::test]
fn creating_makes_the_item_then_sets_its_status_and_person_and_closes(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let ids = main_board::ids();
    rig.board(ids.erp);
    rig.creation(ids.erp);
    let (handle, quick) = open(cx, &rig, rig.api());
    ready(cx, handle, &quick);
    fill(cx, handle, &quick, "  Gửi báo cáo công nợ đầu kỳ  ");
    quick.update(cx, |q, cx| q.set_due(Due::Tomorrow, cx));
    click(cx, handle, "qa-create");
    wait_until(cx, handle, |cx| cx.windows().is_empty());
    let posts: Vec<_> = rig
        .calls()
        .into_iter()
        .filter(|(m, _)| m != "GET")
        .map(|(m, p)| {
            format!(
                "{m} {}",
                p.replace(&id(0x99), "ITEM")
                    .replace(&ids.erp.to_string(), "BOARD")
            )
        })
        .collect();
    assert_eq!(
        posts,
        [
            "POST /api/v1/boards/BOARD/items",
            "PATCH /api/v1/board-items/ITEM/status",
            "POST /api/v1/board-items/ITEM/assignees"
        ]
    );
    let created = &rig.request_bodies("/items")[0];
    assert_eq!(
        created["title"], "Gửi báo cáo công nợ đầu kỳ",
        "the name is trimmed"
    );
    assert_eq!(
        created["groupId"],
        id(0x11),
        "the list named like the first status"
    );
    assert!(
        created["dueDate"]
            .as_str()
            .is_some_and(|d| d.contains("2026-10-12T17:00")),
        "{created}"
    );
    assert_eq!(rig.request_bodies("/status")[0]["status"], id(0x31));
    assert_eq!(rig.request_bodies("/status")[0]["expectedVersion"], 1);
    assert_eq!(
        rig.request_bodies("/assignees")[0]["userId"],
        main_board::user().to_string()
    );
    assert_eq!(rig.request_bodies("/assignees")[0]["expectedVersion"], 2);
}

#[gpui_kit::test]
fn a_refused_creation_says_why_and_keeps_what_was_typed(cx: &mut TestAppContext) {
    for (status, line) in [
        (500u16, copy::QA_FAILED),
        (403, copy::QA_FORBIDDEN),
        (422, copy::QA_FAILED),
    ] {
        let rig = Rig::new();
        let ids = main_board::ids();
        rig.board(ids.erp);
        rig.mount(
            Mock::given(method("POST"))
                .and(path(format!("/api/v1/boards/{}/items", ids.erp)))
                .respond_with(
                    ResponseTemplate::new(status)
                        .set_body_json(json!({ "title": "x", "status": status })),
                ),
        );
        let (handle, quick) = open(cx, &rig, rig.api());
        ready(cx, handle, &quick);
        fill(cx, handle, &quick, "Gửi báo cáo");
        click(cx, handle, "qa-create");
        wait_until(cx, handle, |cx| {
            quick.read_with(cx, |q, _| q.failure().is_some())
        });
        assert_eq!(
            quick.read_with(cx, |q, _| q.failure()),
            Some(line),
            "{status}"
        );
        assert!(
            !quick.read_with(cx, |q, _| q.is_creating()),
            "the form is editable again"
        );
        frame(cx, handle);
        cx.update_window(handle, |_, window, _| {
            assert_eq!(window.find("qa-message").label(), Some(line));
        })
        .expect("window");
        // Nothing was set after a creation that failed.
        assert!(
            !rig.calls()
                .iter()
                .any(|(_, p)| p.contains("/status") || p.contains("/assignees"))
        );
        cx.update_window(handle, |_, window, _| window.remove_window())
            .expect("window");
        cx.run_until_parked();
    }
}

#[gpui_kit::test]
fn a_failure_after_the_item_exists_is_told_and_offers_only_to_close(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let ids = main_board::ids();
    rig.board(ids.erp);
    rig.mount(
        Mock::given(method("POST"))
            .and(path(format!("/api/v1/boards/{}/items", ids.erp)))
            .respond_with(ResponseTemplate::new(200).set_body_json(
                json!({ "id": id(0x99), "groupId": id(0x11), "name": "x", "version": 1 }),
            )),
    );
    rig.mount(
        Mock::given(method("PATCH"))
            .and(path_regex(r"/status$"))
            .respond_with(ResponseTemplate::new(500).set_body_json(json!({ "status": 500 }))),
    );
    let (handle, quick) = open(cx, &rig, rig.api());
    ready(cx, handle, &quick);
    fill(cx, handle, &quick, "Gửi báo cáo");
    click(cx, handle, "qa-create");
    wait_until(cx, handle, |cx| {
        quick.read_with(cx, |q, _| q.failure().is_some())
    });
    assert_eq!(
        quick.read_with(cx, |q, _| q.failure()),
        Some(copy::QA_PARTIAL)
    );
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        assert!(
            window.try_find("qa-create").is_none(),
            "creating again would make a second item"
        );
        assert_eq!(window.find("qa-cancel").label(), Some(copy::QA_DONE));
    })
    .expect("window");
}

#[gpui_kit::test]
fn a_choice_opens_a_list_in_place_and_esc_closes_it_first(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.board(main_board::ids().erp);
    let (handle, quick) = open(cx, &rig, rig.api());
    ready(cx, handle, &quick);
    click(cx, handle, "qa-status");
    cx.update_window(handle, |_, window, _| {
        window.find("qa-list");
        window.find_by_label("Đang làm");
    })
    .expect("window");
    // Esc closes the list, not the window, and the choice that opened it has the focus again.
    cx.update_window(handle, |_, window, cx| window.press("escape", cx))
        .expect("window");
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        assert!(window.try_find("qa-list").is_none());
        assert_eq!(window.find("qa-status").focused(), Some(true));
    })
    .expect("window");
    assert_eq!(cx.windows().len(), 1, "the window stays");
    // A pick changes the chip.
    click(cx, handle, "qa-due");
    cx.update_window(handle, |_, window, cx| {
        window.click(("qa-option", 1usize), cx);
    })
    .expect("window");
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        window.find_by_label("Hạn chót: Thứ Hai, 12/10");
    })
    .expect("window");
    let _ = quick;
    // Esc with nothing open closes the window.
    cx.update_window(handle, |_, window, cx| window.press("escape", cx))
        .expect("window");
    cx.run_until_parked();
    assert!(cx.windows().is_empty());
}
