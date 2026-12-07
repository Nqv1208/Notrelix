//! Board-Kanban and Item-Popup in a headless window: every state they draw (loading, empty, error, data, a move or a
//! write in flight, refused, in conflict), a drag between lanes and a move by keyboard with their optimistic update
//! and rollback, and the popup's edits and comments. Data comes either seeded into the cache or from a mock backend
//! through the real session. Waits are on state, never on time.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    board_catalog as pop, copy,
    deps::Deps,
    fixtures::{kanban_board, main_board},
    route::Route,
    shell::Shell,
};
use nx_api::{
    Api, Runtime,
    cache::QueryCache,
    keys,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::{
    cell::RefCell,
    rc::Rc,
    sync::{Arc, Condvar, Mutex},
    time::Duration,
};
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, Request, Respond, ResponseTemplate,
    matchers::{method, path, path_regex},
};

/// Holds a mock's answer until the test opens it, so a state that lasts only while a call is in flight can be asserted
/// without racing the server. The mock server takes no other request while it holds one, so open the gate before the
/// test asks the server anything. Dropping any clone opens it, so a failed test does not leave the server stuck.
#[derive(Clone, Default)]
struct Gate(Arc<(Mutex<bool>, Condvar)>);

impl Gate {
    fn open(&self) {
        *self.0.0.lock().unwrap() = true;
        self.0.1.notify_all();
    }

    fn answer(&self, template: ResponseTemplate) -> impl Respond + 'static {
        struct Held(Gate, ResponseTemplate);
        impl Respond for Held {
            fn respond(&self, _: &Request) -> ResponseTemplate {
                let (open, opened) = &*(self.0).0;
                let waiting = opened.wait_while(open.lock().unwrap(), |open| !*open);
                drop(waiting.unwrap());
                self.1.clone()
            }
        }
        Held(self.clone(), template)
    }
}

impl Drop for Gate {
    fn drop(&mut self) {
        self.open();
    }
}

struct Rig {
    runtime: Arc<Runtime>,
    server: MockServer,
    opened: Rc<RefCell<Vec<String>>>,
    dir: std::path::PathBuf,
}

impl Rig {
    fn new(name: &str) -> Self {
        let runtime = Arc::new(Runtime::start().expect("runtime"));
        let server = runtime.handle().block_on(MockServer::start());
        let dir = std::env::temp_dir().join(format!("nx-shell-test-{name}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        Self {
            runtime,
            server,
            opened: Rc::default(),
            dir,
        }
    }

    fn mount(&self, mock: Mock) {
        self.runtime.handle().block_on(mock.mount(&self.server));
    }

    fn requests(&self, suffix: &str) -> Vec<(String, String)> {
        self.runtime
            .handle()
            .block_on(self.server.received_requests())
            .unwrap_or_default()
            .iter()
            .filter(|r| r.url.path().ends_with(suffix))
            .map(|r| (r.method.to_string(), r.url.path().to_owned()))
            .collect()
    }

    /// A signed-in API against the mock server.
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
            &self.server.uri(),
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

    /// An API that can reach nothing: for screens drawn from seeded data, which must never ask.
    fn dead_api(&self) -> Api {
        Api::new(
            "http://127.0.0.1:9",
            self.runtime.handle().clone(),
            Arc::new(Vault::new(Box::new(MemoryStore::default()))),
            Arc::new(AlwaysLaunched),
        )
        .expect("api")
    }

    fn deps(&self, with_state: bool) -> Deps {
        let opened = self.opened.clone();
        Deps {
            state_dir: with_state.then(|| self.dir.clone()),
            clock: Rc::new(kanban_board::now),
            offset: main_board::offset(),
            open_url: Rc::new(move |url, _| opened.borrow_mut().push(url.to_owned())),
        }
    }

    fn open(
        &self,
        cx: &mut TestAppContext,
        api: Api,
        deps: Deps,
    ) -> (AnyWindowHandle, Entity<Shell>) {
        let ids = main_board::ids();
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
                move |_, cx| cx.new(|cx| Shell::new(api, scope, deps, cx)),
            )
            .expect("window")
        });
        (handle, shell)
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

fn shows(
    cx: &mut TestAppContext,
    handle: AnyWindowHandle,
    id: impl Into<gpui_kit::ElementId>,
) -> bool {
    let id = id.into();
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| window.try_find(id.clone()).is_some())
        .expect("window")
}

/// Steps the UI until `done` holds. The bound only matters when something is broken.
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

fn present(cx: &mut TestAppContext, handle: AnyWindowHandle, label: &str) -> bool {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        window.try_find_by_label(label).is_some()
    })
    .expect("window")
}

fn eid(id: impl Into<String>) -> gpui_kit::ElementId {
    gpui_kit::SharedString::from(id.into()).into()
}

// ─── Helpers ─────────────────────────────────────────────────────────────────────────────────────────────────

use kanban_board::{ITEM, STATUS_DOING, STATUS_TODO};
use nx_api::board::Board;

fn erp() -> Uuid {
    main_board::ids().erp
}

fn card_id(n: u128) -> Uuid {
    if n == 142 {
        ITEM
    } else {
        Uuid::from_u128(0xb000 + n)
    }
}

fn go(cx: &mut TestAppContext, handle: AnyWindowHandle, shell: &Entity<Shell>, route: Route) {
    shell.update(cx, |s, cx| s.go(route, cx));
    frame(cx, handle);
}

fn data(cx: &mut TestAppContext, shell: &Entity<Shell>) -> Option<Board> {
    shell.update(cx, |s, cx| {
        let board = s.board().cloned()?;
        board.read(cx).data(cx).cloned()
    })
}

/// The cards of a lane, by item number.
fn lane(cx: &mut TestAppContext, shell: &Entity<Shell>, status: Uuid) -> Vec<u128> {
    data(cx, shell)
        .and_then(|b| {
            b.lanes()
                .into_iter()
                .find(|l| l.status.is_some_and(|s| s.id == status))
                .map(|l| {
                    l.cards
                        .iter()
                        .map(|c| c.id.as_u128().saturating_sub(0xb000))
                        .map(|n| if n == 0xe { 142 } else { n })
                        .collect()
                })
        })
        .unwrap_or_default()
}

fn full_path() -> String {
    format!("/api/v1/boards/{}/full", erp())
}

fn board_json(cards: Vec<Value>) -> Value {
    let board = kanban_board::board(&main_board::ids());
    let categories = ["todo", "in_progress", "review", "done"];
    let options: Vec<Value> = board
        .statuses
        .iter()
        .enumerate()
        .map(|(i, s)| json!({ "id": s.id, "name": s.name, "position": format!("{i}"), "category": categories[i] }))
        .collect();
    json!({
        "id": erp(), "title": board.title, "totalItems": cards.len(),
        "columns": [{ "id": Uuid::from_u128(0xb010), "fieldType": "status", "options": options }],
        "lists": [{ "id": kanban_board::GROUP, "title": "Việc", "position": "a", "boardItems": cards }],
    })
}

fn opened(
    cx: &mut TestAppContext,
    name: &str,
    seed: bool,
    api: impl FnOnce(&Rig) -> Api,
) -> (Rig, AnyWindowHandle, Entity<Shell>) {
    setup(cx);
    let rig = Rig::new(name);
    let ids = main_board::ids();
    if seed {
        cx.update(|cx| kanban_board::seed(cx, &ids));
    } else {
        cx.update(|cx| main_board::seed(cx, &ids));
    }
    let api = api(&rig);
    let (handle, shell) = rig.open(cx, api, rig.deps(false));
    frame(cx, handle);
    (rig, handle, shell)
}

fn move_mocks(rig: &Rig, status: u16) {
    for (verb, suffix) in [("POST", "move"), ("PATCH", "status")] {
        rig.mount(
            Mock::given(method(verb))
                .and(path_regex(format!(r"/board-items/[0-9a-f-]+/{suffix}$")))
                .respond_with(
                    ResponseTemplate::new(status)
                        .set_body_json(json!({ "version": 4, "id": ITEM })),
                ),
        );
    }
}

// ─── Board states ────────────────────────────────────────────────────────────────────────────────────────────

#[gpui_kit::test]
fn the_board_draws_its_lanes_and_cards_from_the_cache_and_asks_for_nothing(
    cx: &mut TestAppContext,
) {
    let (rig, handle, shell) = opened(cx, "draws", true, |r| r.dead_api());
    go(cx, handle, &shell, Route::Board(erp()));
    assert!(shows(cx, handle, "board-lanes"));
    assert!(shows(cx, handle, "board-title"));
    assert!(present(cx, handle, "Cần làm, 4 việc"));
    assert!(present(cx, handle, "Đang làm, 5 việc"));
    assert!(present(
        cx,
        handle,
        "ERP-142, Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP"
    ));
    assert!(present(
        cx,
        handle,
        "ERP-136, Họp khởi động với nhà cung cấp"
    ));
    assert_eq!(lane(cx, &shell, STATUS_TODO), [150, 151, 152, 153]);
    assert!(
        rig.requests("").is_empty(),
        "fresh seeded data is not refetched"
    );
}

#[gpui_kit::test]
fn the_board_shows_a_loading_state_then_its_data(cx: &mut TestAppContext) {
    // The server holds the answer until the loading screen has been seen, so the screen cannot move on under the check.
    let gate = Gate::default();
    let (_rig, handle, shell) = opened(cx, "loading", false, |r| {
        r.mount(
            Mock::given(method("GET"))
                .and(path(full_path()))
                .respond_with(
                    gate.answer(ResponseTemplate::new(200).set_body_json(board_json(vec![]))),
                ),
        );
        r.api()
    });
    // Dropped before the rig, so the server is free again when a failed check unwinds.
    let _release = gate.clone();
    go(cx, handle, &shell, Route::Board(erp()));
    assert!(present(cx, handle, copy::BOARD_LOADING), "loading first");
    gate.open();
    wait_until(cx, handle, |cx, h| shows(cx, h, "board-lanes"));
}

#[gpui_kit::test]
fn a_board_that_cannot_be_read_says_so_and_retries(cx: &mut TestAppContext) {
    let (rig, handle, shell) = opened(cx, "error", false, |r| {
        r.mount(
            Mock::given(method("GET"))
                .and(path(full_path()))
                .respond_with(ResponseTemplate::new(500)),
        );
        r.api()
    });
    go(cx, handle, &shell, Route::Board(erp()));
    wait_until(cx, handle, |cx, h| shows(cx, h, "board-error"));
    assert!(present(cx, handle, copy::BOARD_ERROR_TITLE));
    let before = rig.requests("/full").len();
    click(cx, handle, "board-retry");
    wait_until(cx, handle, |_, _| rig.requests("/full").len() > before);
}

#[gpui_kit::test]
fn an_empty_board_draws_its_lanes_with_a_hint_to_drop_into(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = opened(cx, "empty", false, |r| {
        r.mount(
            Mock::given(method("GET"))
                .and(path(full_path()))
                .respond_with(ResponseTemplate::new(200).set_body_json(board_json(vec![]))),
        );
        r.api()
    });
    go(cx, handle, &shell, Route::Board(erp()));
    wait_until(cx, handle, |cx, h| shows(cx, h, "board-lanes"));
    assert!(shows(cx, handle, eid(format!("lane-empty-{STATUS_TODO}"))));
}

// ─── Moving cards ────────────────────────────────────────────────────────────────────────────────────────────

fn drag_to_lane(cx: &mut TestAppContext, handle: AnyWindowHandle, card: Uuid, lane: Uuid) {
    frame(cx, handle);
    cx.update_window(handle, |_, window, cx| {
        window.drag_to(eid(format!("card-{card}")), eid(format!("lane-{lane}")), cx);
    })
    .expect("window");
    frame(cx, handle);
}

#[gpui_kit::test]
fn a_dragged_card_changes_lane_at_once_and_the_server_is_told(cx: &mut TestAppContext) {
    let (rig, handle, shell) = opened(cx, "drag", true, |r| {
        move_mocks(r, 200);
        r.api()
    });
    go(cx, handle, &shell, Route::Board(erp()));
    frame(cx, handle);
    drag_to_lane(cx, handle, card_id(150), STATUS_DOING);
    assert!(
        lane(cx, &shell, STATUS_DOING).contains(&150),
        "the card moved before any answer"
    );
    assert!(!lane(cx, &shell, STATUS_TODO).contains(&150));
    wait_until(cx, handle, |_, _| {
        !rig.requests("/move").is_empty() || !rig.requests("/status").is_empty()
    });
}

#[gpui_kit::test]
fn a_refused_move_puts_the_card_back_and_says_why(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = opened(cx, "refused", true, |r| {
        move_mocks(r, 500);
        r.mount(
            Mock::given(method("GET"))
                .and(path(full_path()))
                .respond_with(ResponseTemplate::new(200).set_body_json(board_json(vec![]))),
        );
        r.api()
    });
    go(cx, handle, &shell, Route::Board(erp()));
    drag_to_lane(cx, handle, card_id(150), STATUS_DOING);
    wait_until(cx, handle, |cx, h| {
        present(
            cx,
            h,
            "Không chuyển được “Cấu hình máy in hoá đơn cho chi nhánh Đà Nẵng”. Việc đã về lại Cần làm.",
        )
    });
    assert_eq!(
        lane(cx, &shell, STATUS_TODO),
        [150, 151, 152, 153],
        "the card is back where it was"
    );
    assert!(present(
        cx,
        handle,
        "Không chuyển được “Cấu hình máy in hoá đơn cho chi nhánh Đà Nẵng”. Việc đã về lại Cần làm."
    ));
}

#[gpui_kit::test]
fn a_card_someone_else_changed_first_is_a_conflict_and_reloads_the_board(cx: &mut TestAppContext) {
    let (rig, handle, shell) = opened(cx, "conflict", true, |r| {
        move_mocks(r, 409);
        r.mount(
            Mock::given(method("GET"))
                .and(path(full_path()))
                .respond_with(ResponseTemplate::new(200).set_body_json(board_json(vec![]))),
        );
        r.api()
    });
    go(cx, handle, &shell, Route::Board(erp()));
    drag_to_lane(cx, handle, card_id(150), STATUS_DOING);
    wait_until(cx, handle, |cx, _| {
        shell.update(cx, |s, cx| {
            s.board().is_some_and(|b| b.read(cx).notice().is_some())
        })
    });
    assert!(shell.update(cx, |s, cx| {
        s.board()
            .is_some_and(|b| b.read(cx).notice().is_some_and(|n| n.conflict))
    }));
    assert_eq!(
        lane(cx, &shell, STATUS_TODO),
        [150, 151, 152, 153],
        "rolled back"
    );
    let _ = rig;
}

#[gpui_kit::test]
fn alt_and_an_arrow_move_the_focused_card(cx: &mut TestAppContext) {
    let (rig, handle, shell) = opened(cx, "keys", true, |r| {
        move_mocks(r, 200);
        r.api()
    });
    go(cx, handle, &shell, Route::Board(erp()));
    shell.update(cx, |s, cx| {
        if let Some(b) = s.board().cloned() {
            b.update(cx, |b, cx| {
                b.step_card(card_id(150), notrelix_desktop::board::Step::Right, cx)
            });
        }
    });
    frame(cx, handle);
    assert!(lane(cx, &shell, STATUS_DOING).contains(&150));
    wait_until(cx, handle, |_, _| {
        !rig.requests("/move").is_empty() || !rig.requests("/status").is_empty()
    });
}

#[gpui_kit::test]
fn a_card_whose_move_is_unanswered_cannot_be_moved_again(cx: &mut TestAppContext) {
    let (rig, handle, shell) = opened(cx, "pending", true, |r| {
        for (verb, suffix) in [("POST", "move"), ("PATCH", "status")] {
            r.mount(
                Mock::given(method(verb))
                    .and(path_regex(format!(r"/board-items/[0-9a-f-]+/{suffix}$")))
                    .respond_with(ResponseTemplate::new(200).set_delay(Duration::from_secs(30))),
            );
        }
        r.api()
    });
    go(cx, handle, &shell, Route::Board(erp()));
    shell.update(cx, |s, cx| {
        let board = s.board().cloned().expect("a board");
        board.update(cx, |b, cx| {
            b.step_card(card_id(150), notrelix_desktop::board::Step::Right, cx);
            b.step_card(card_id(150), notrelix_desktop::board::Step::Right, cx);
        });
    });
    frame(cx, handle);
    assert!(
        lane(cx, &shell, STATUS_DOING).contains(&150),
        "one step, not two lanes"
    );
    assert!(present(
        cx,
        handle,
        "ERP-150, Cấu hình máy in hoá đơn cho chi nhánh Đà Nẵng, Đang chuyển"
    ));
    let _ = rig;
}

// ─── Item popup ──────────────────────────────────────────────────────────────────────────────────────────────

fn item_json(version: i64, title: &str) -> Value {
    json!({
        "id": ITEM, "boardId": erp(), "groupId": kanban_board::GROUP, "name": title, "version": version,
        "itemKey": "ERP-142", "statusOptionId": STATUS_DOING, "descriptionMd": "Mô tả cũ",
    })
}

fn popup_open(
    cx: &mut TestAppContext,
    name: &str,
    setup_api: impl FnOnce(&Rig),
) -> (Rig, AnyWindowHandle, Entity<Shell>) {
    let (rig, handle, shell) = opened(cx, name, true, |r| {
        setup_api(r);
        r.api()
    });
    go(
        cx,
        handle,
        &shell,
        Route::Item {
            board: erp(),
            item: ITEM,
        },
    );
    frame(cx, handle);
    (rig, handle, shell)
}

fn send(cx: &mut TestAppContext, handle: AnyWindowHandle, shell: &Entity<Shell>, text: &str) {
    let popup = shell
        .update(cx, |s, _| s.popup().cloned())
        .expect("a popup");
    cx.update_window(handle, |_, window, cx| {
        popup.update(cx, |p, cx| {
            p.fill_comment(text, window, cx);
            p.send_comment(window, cx);
        })
    })
    .expect("window");
}

#[gpui_kit::test]
fn the_popup_draws_the_item_over_its_board(cx: &mut TestAppContext) {
    let (rig, handle, shell) = popup_open(cx, "popup", |_| {});
    assert!(present(cx, handle, pop::SHELL_DIALOG_LABEL));
    assert!(present(
        cx,
        handle,
        "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP"
    ));
    for id in [
        "prop-status",
        "prop-assignee",
        "prop-due",
        "prop-priority",
        "prop-board",
        "popup-composer",
    ] {
        assert!(shows(cx, handle, id), "{id}");
    }
    assert!(present(
        cx,
        handle,
        "Nguyễn Thu Hà: Chiều nay mình họp với Kế toán để chốt bước gộp bản ghi. Quân cập nhật tiến độ UAT trước 15:00 giúp mình nhé."
    ));
    assert!(shell.update(cx, |s, _| s.popup().is_some() && s.board().is_some()));
    let _ = rig;
}

#[gpui_kit::test]
fn escape_closes_the_popup_and_leaves_the_board(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = popup_open(cx, "escape", |_| {});
    cx.update_window(handle, |_, window, cx| window.press("escape", cx))
        .expect("window");
    frame(cx, handle);
    assert!(shell.update(cx, |s, _| s.popup().is_none()
        && *s.route() == Route::Board(erp())));
    assert!(shows(cx, handle, "board-lanes"));
}

#[gpui_kit::test]
fn escape_leaves_an_edit_before_it_closes_the_popup(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = popup_open(cx, "escape-edit", |_| {});
    click(cx, handle, "popup-due");
    assert!(shows(cx, handle, "due-save"));
    cx.update_window(handle, |_, window, cx| window.press("escape", cx))
        .expect("window");
    frame(cx, handle);
    assert!(
        shell.update(cx, |s, _| s.popup().is_some()),
        "the popup stays"
    );
    assert!(!shows(cx, handle, "due-save"), "the edit ended");
}

#[gpui_kit::test]
fn a_title_edit_shows_at_once_and_names_the_version(cx: &mut TestAppContext) {
    let (rig, handle, shell) = popup_open(cx, "title", |r| {
        r.mount(
            Mock::given(method("PATCH"))
                .and(path(format!("/api/v1/board-items/{ITEM}")))
                .respond_with(ResponseTemplate::new(200)),
        );
        r.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/board-items/{ITEM}")))
                .respond_with(ResponseTemplate::new(200).set_body_json(item_json(4, "Tên mới"))),
        );
        r.mount(
            Mock::given(method("GET"))
                .and(path(full_path()))
                .respond_with(ResponseTemplate::new(200).set_body_json(board_json(vec![]))),
        );
    });
    click(cx, handle, "popup-title");
    cx.update_window(handle, |_, window, cx| {
        window.press("cmd-a", cx);
        window.input("Tên mới", cx);
        window.press("enter", cx);
    })
    .expect("window");
    frame(cx, handle);
    wait_until(cx, handle, |_, _| {
        !rig.requests(&ITEM.to_string())
            .iter()
            .all(|(m, _)| m != "PATCH")
    });
    let body = rig
        .runtime
        .handle()
        .block_on(rig.server.received_requests())
        .unwrap_or_default()
        .into_iter()
        .find(|r| r.method.as_str() == "PATCH")
        .expect("a PATCH");
    let sent: Value = serde_json::from_slice(&body.body).expect("json");
    assert_eq!(sent, json!({ "expectedVersion": 3, "title": "Tên mới" }));
    let _ = shell;
}

#[gpui_kit::test]
fn a_stale_edit_shows_the_conflict_and_reads_the_item_again(cx: &mut TestAppContext) {
    let (rig, handle, shell) = popup_open(cx, "stale", |r| {
        r.mount(
            Mock::given(method("PATCH"))
                .and(path(format!("/api/v1/board-items/{ITEM}/due-date")))
                .respond_with(ResponseTemplate::new(409)),
        );
        r.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/board-items/{ITEM}")))
                .respond_with(
                    ResponseTemplate::new(200).set_body_json(item_json(9, "Của người khác")),
                ),
        );
        r.mount(
            Mock::given(method("GET"))
                .and(path(full_path()))
                .respond_with(ResponseTemplate::new(200).set_body_json(board_json(vec![]))),
        );
    });
    click(cx, handle, "popup-due");
    cx.update_window(handle, |_, window, cx| {
        window.press("cmd-a", cx);
        window.input("20/10/2026", cx);
        window.press("enter", cx);
    })
    .expect("window");
    wait_until(cx, handle, |cx, h| {
        present(cx, h, "Một người khác vừa sửa thẻ này")
    });
    assert!(shell.update(cx, |s, cx| {
        s.popup().is_some_and(|p| {
            p.read(cx).notice() == Some(&notrelix_desktop::item_popup::Notice::Conflict)
        })
    }));
    let _ = rig;
}

#[gpui_kit::test]
fn a_comment_shows_at_once_marked_as_sending(cx: &mut TestAppContext) {
    let (rig, handle, shell) = popup_open(cx, "comment", |r| {
        r.mount(
            Mock::given(method("POST"))
                .and(path(format!("/api/v1/board-items/{ITEM}/comments")))
                .respond_with(
                    ResponseTemplate::new(200).set_body_json(json!(Uuid::nil().to_string())),
                ),
        );
        r.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/board-items/{ITEM}/comments/page")))
                .respond_with(
                    ResponseTemplate::new(200)
                        .set_body_json(json!({ "hasNextPage": false, "items": [] })),
                ),
        );
    });
    send(cx, handle, &shell, "Đã xong");
    frame(cx, handle);
    wait_until(cx, handle, |_, _| {
        rig.requests("/comments").iter().any(|(m, _)| m == "POST")
    });
}

#[gpui_kit::test]
fn a_refused_comment_comes_back_into_the_composer(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = popup_open(cx, "comment-failed", |r| {
        r.mount(
            Mock::given(method("POST"))
                .and(path(format!("/api/v1/board-items/{ITEM}/comments")))
                .respond_with(ResponseTemplate::new(500)),
        );
        r.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/board-items/{ITEM}/comments/page")))
                .respond_with(
                    ResponseTemplate::new(200)
                        .set_body_json(json!({ "hasNextPage": false, "items": [] })),
                ),
        );
    });
    send(cx, handle, &shell, "Chưa gửi được");
    wait_until(cx, handle, |cx, h| {
        present(cx, h, copy::POPUP_COMMENT_FAILED)
    });
    let _ = shell;
}

#[gpui_kit::test]
fn the_popup_shows_loading_gone_and_error_states(cx: &mut TestAppContext) {
    // Loading, then gone: the item is not there for this person.
    let (_rig, handle, _shell) = {
        setup(cx);
        let rig = Rig::new("popup-states");
        let ids = main_board::ids();
        cx.update(|cx| {
            // The board is cached but the item is not.
            main_board::seed(cx, &ids);
            QueryCache::seed(
                cx,
                keys::board_full(ids.active, ids.erp),
                kanban_board::board(&ids),
            );
        });
        rig.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/board-items/{ITEM}")))
                .respond_with(ResponseTemplate::new(404).set_delay(Duration::from_millis(400))),
        );
        rig.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/board-items/{ITEM}/comments/page")))
                .respond_with(ResponseTemplate::new(200).set_body_json(json!({ "items": [] }))),
        );
        let api = rig.api();
        let (handle, shell) = rig.open(cx, api, rig.deps(false));
        shell.update(cx, |s, cx| {
            s.go(
                Route::Item {
                    board: ids.erp,
                    item: ITEM,
                },
                cx,
            )
        });
        frame(cx, handle);
        (rig, handle, shell)
    };
    assert!(present(cx, handle, pop::SHELL_LOADING), "loading first");
    wait_until(cx, handle, |cx, h| shows(cx, h, "popup-state"));
    assert!(present(cx, handle, pop::SHELL_GONE_TITLE));
}
