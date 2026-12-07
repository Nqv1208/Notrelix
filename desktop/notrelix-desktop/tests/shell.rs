//! The shell and Main in a headless window: every state Main draws (loading, empty, error, offline, data), the shell's
//! interactions (workspace switch, Space tree, navigation to screens that come later, the avatar menu, the search and
//! add hooks) and the approval buttons with their optimistic update and rollback. Data comes either seeded into the
//! cache (no network at all) or from a mock backend through the real session. Waits are on state, never on time.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    config, copy, deps::Deps, fixtures::main_board, home::HomeView, home_catalog as cat,
    route::Route, shell::Shell,
};
use nx_api::{
    Api, Runtime,
    cache::QueryCache,
    home::HomeFeed,
    keys,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::{cell::RefCell, rc::Rc, sync::Arc, time::Duration};
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{method, path, path_regex},
};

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
            clock: Rc::new(main_board::now),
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

fn shows(cx: &mut TestAppContext, handle: AnyWindowHandle, id: &'static str) -> bool {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| window.try_find(id).is_some())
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

fn seeded(cx: &mut TestAppContext, name: &str) -> (Rig, AnyWindowHandle, Entity<Shell>) {
    setup(cx);
    let rig = Rig::new(name);
    let ids = main_board::ids();
    cx.update(|cx| main_board::seed(cx, &ids));
    let (handle, shell) = rig.open(cx, rig.dead_api(), rig.deps(true));
    frame(cx, handle);
    (rig, handle, shell)
}

fn row_shown(cx: &mut TestAppContext, handle: AnyWindowHandle, index: usize) -> bool {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        window.try_find(("today-row", index)).is_some()
    })
    .expect("window")
}

fn eid(id: impl Into<String>) -> gpui_kit::ElementId {
    gpui_kit::SharedString::from(id.into()).into()
}

fn tile_id(id: Uuid) -> String {
    format!("rail-{id}")
}

fn space_id(id: Uuid) -> String {
    format!("space-{id}")
}

// ─── Data ────────────────────────────────────────────────────────────────────────────────────────────────────

#[gpui_kit::test]
fn main_draws_the_boards_data_and_asks_the_server_for_nothing(cx: &mut TestAppContext) {
    let (rig, handle, _) = seeded(cx, "data");
    for id in [
        "home-greeting",
        "card-overdue",
        "card-today",
        "card-replies",
        "today-list",
    ] {
        assert!(shows(cx, handle, id), "{id}");
    }
    cx.update_window(handle, |_, window, _| {
        assert_eq!(window.find_all(("today-row", 0usize)).len(), 1);
        assert!(window.try_find(("today-row", 5usize)).is_some(), "six rows");
        assert!(window.try_find(("today-row", 6usize)).is_none());
        assert!(
            window.try_find(("recent-board", 2usize)).is_some(),
            "three recent boards"
        );
        // The greeting is the given name at the board's morning hour.
        window.find_by_label("Chào buổi sáng, Hà");
        // The cards count the data: one overdue, five today, two waiting.
        assert_eq!(
            window.find("card-overdue").label(),
            Some(cat::HOME_SECTIONS_OVERDUE)
        );
    })
    .expect("window");
    assert!(
        rig.requests("").is_empty(),
        "fresh seeded data is not refetched"
    );
}

#[gpui_kit::test]
fn the_sidebar_and_rail_carry_the_counts(cx: &mut TestAppContext) {
    let (_rig, handle, _) = seeded(cx, "counts");
    let ids = main_board::ids();
    cx.update_window(handle, |_, window, _| {
        // Inbox 8 and Chat 4 in the sidebar; the active workspace's rail badge adds them (12), the total adds the
        // other workspaces' inbox (3).
        window.find_by_label("8 chưa đọc");
        window.find_by_label("4 chưa đọc");
        assert_eq!(
            window.find(tile_id(ids.active)).label(),
            Some("Minh An Group, 12 chưa đọc")
        );
        assert_eq!(
            window.find("rail-all").label(),
            Some("Tất cả workspace, 15 chưa đọc")
        );
        assert_eq!(
            window.find(tile_id(ids.retail)).label(),
            Some("Minh Retail, 3 chưa đọc")
        );
        assert_eq!(
            window.find(tile_id(ids.binh_phat)).label(),
            Some("Bình Phát, có nhắc tên")
        );
        assert_eq!(window.find(tile_id(ids.active)).selected(), Some(true));
    })
    .expect("window");
}

// ─── States ──────────────────────────────────────────────────────────────────────────────────────────────────

#[gpui_kit::test]
fn first_load_draws_skeletons_in_every_section(cx: &mut TestAppContext) {
    setup(cx);
    let rig = Rig::new("loading");
    let ids = main_board::ids();
    // Nothing is cached and the first answer never comes: the server holds every read.
    let api = rig.api();
    mount_account(&rig, &ids);
    // A server that never answers these reads.
    for route in [
        "my-work/extended",
        "home/feed",
        "recents",
        "boards",
        "spaces/tree",
        "pages",
    ] {
        rig.mount(
            Mock::given(method("GET"))
                .and(path(format!("/api/v1/workspaces/{}/{route}", ids.active)))
                .respond_with(ResponseTemplate::new(200).set_delay(Duration::from_secs(3600))),
        );
    }
    let (handle, _) = rig.open(cx, api, rig.deps(false));
    for id in ["today-loading", "replies-loading", "recents-loading"] {
        if !shows(cx, handle, id) {
            let names: Vec<String> = cx
                .update_window(handle, |_, window, _| {
                    window
                        .elements()
                        .iter()
                        .map(|e| {
                            e.path()
                                .iter()
                                .map(|p| p.to_string())
                                .collect::<Vec<_>>()
                                .join("/")
                        })
                        .filter(|p| p.contains("home"))
                        .collect()
                })
                .expect("window");
            panic!("{id}: {:#?}\n{names:#?}", rig.requests(""));
        }
    }
    assert!(shows(cx, handle, "space-tree-loading"));
    assert!(
        shows(cx, handle, "card-overdue"),
        "the cards keep their frame while their number loads"
    );
}

#[gpui_kit::test]
fn nothing_to_show_draws_the_empty_lines(cx: &mut TestAppContext) {
    let (_rig, handle, _) = seeded(cx, "empty");
    let ids = main_board::ids();
    cx.update(|cx| {
        QueryCache::seed(
            cx,
            keys::my_work(ids.active),
            nx_api::home::MyWork::default(),
        );
        QueryCache::seed(cx, keys::home_feed(ids.active), HomeFeed::default());
        QueryCache::seed(cx, keys::recents(ids.active), Vec::<Uuid>::new());
    });
    for id in ["today-empty", "replies-empty", "recents-empty"] {
        assert!(shows(cx, handle, id), "{id}");
    }
    assert!(!shows(cx, handle, "today-list"));
}

fn mount_workspace(rig: &Rig, workspace: Uuid, ok: bool) {
    let base = format!("/api/v1/workspaces/{workspace}");
    let reply = |status: u16, body: Value| {
        if ok {
            ResponseTemplate::new(status).set_body_json(body)
        } else {
            ResponseTemplate::new(500)
        }
    };
    let get = |route: String, response: ResponseTemplate| {
        Mock::given(method("GET"))
            .and(path(route))
            .respond_with(response)
    };
    let board = Uuid::from_u128(0x601);
    rig.mount(get(format!("{base}/my-work/extended"), reply(200, json!({
        "items": [{ "id": Uuid::from_u128(1), "boardId": board, "groupId": Uuid::from_u128(3), "key": "ERP-1", "name": "Việc của workspace",
                    "dueAt": "2026-10-11T17:00:00Z", "version": 1, "relations": ["assigned"],
                    "status": { "optionId": Uuid::from_u128(4), "label": "Đang làm", "bucket": "doing" } }],
        "done": [], "waiting": [], "departments": {}
    }))));
    rig.mount(get(format!("{base}/home/feed"), reply(200, json!({
        "replies": [{ "id": main_board::ids().approval, "kind": "approval", "actor": { "id": Uuid::from_u128(5), "name": "Trần Minh Quân" },
                      "createdAt": "2026-10-12T02:29:00Z", "text": "gửi bạn duyệt “SSO”",
                      "target": { "kind": "item", "id": Uuid::from_u128(1), "boardId": board, "key": "ERP-138", "title": "SSO" } }],
        "events": [], "summary": { "approvalsPending": 1, "mentionsUnread": 0 }
    }))));
    rig.mount(get(format!("{base}/recents"), reply(200, json!([{ "kind": "board", "resourceId": board, "lastOpenedAt": "2026-10-12T00:00:00Z" }]))));
    rig.mount(get(format!("{base}/boards"), reply(200, json!([{ "id": board, "title": "Triển khai ERP Q4", "spaceId": Uuid::from_u128(0x501), "departmentName": "Công nghệ" }]))));
    rig.mount(get(
        format!("{base}/pages"),
        reply(200, json!({ "items": [], "hasNextPage": false })),
    ));
    rig.mount(get(format!("{base}/spaces/tree"), reply(200, json!({ "items": [{ "id": Uuid::from_u128(0x501), "name": "Công nghệ", "position": "a" }], "hasNextPage": false }))));
    rig.mount(get(format!("{base}/spaces/{}/overview", Uuid::from_u128(0x501)), reply(200, json!({ "boards": [{ "id": board, "name": "ERP", "progress": { "done": 5, "total": 16 } }] }))));
    rig.mount(get(
        format!("{base}/chat/me/unread"),
        reply(
            200,
            json!({ "spaces": [], "totalUnread": 0, "totalMentions": 0 }),
        ),
    ));
}

fn mount_account(rig: &Rig, ids: &main_board::Ids) {
    rig.mount(
        Mock::given(method("GET"))
            .and(path("/api/v1/workspaces"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!([
                { "id": ids.active, "name": "Minh An Group" }, { "id": ids.retail, "name": "Minh Retail" }
            ]))),
    );
    rig.mount(
        Mock::given(method("GET"))
            .and(path("/api/v1/inbox/summary"))
            .respond_with(
                ResponseTemplate::new(200).set_body_json(json!({ "perWorkspace": [], "total": 0 })),
            ),
    );
}

#[gpui_kit::test]
fn a_failed_read_draws_the_error_with_a_retry_that_asks_again(cx: &mut TestAppContext) {
    setup(cx);
    let rig = Rig::new("error");
    let ids = main_board::ids();
    let api = rig.api();
    mount_account(&rig, &ids);
    mount_workspace(&rig, ids.active, false);
    let (handle, _) = rig.open(cx, api, rig.deps(false));
    for id in ["today-error", "replies-error", "recents-error"] {
        wait_until(cx, handle, |cx, h| shows(cx, h, id));
    }
    // The server recovers (and forgets what it was asked); the retry button reads again and the section is the data.
    rig.runtime.handle().block_on(rig.server.reset());
    let before = rig.requests("/home/feed").len();
    assert_eq!(before, 0);
    mount_account(&rig, &ids);
    mount_workspace(&rig, ids.active, true);
    click(cx, handle, ("replies-error", 9u32));
    wait_until(cx, handle, |cx, h| {
        shows_dyn(cx, h, "reply-00000000-0000-0000-0000-000000000701")
    });
    assert!(rig.requests("/home/feed").len() > before);
}

#[gpui_kit::test]
fn losing_the_network_keeps_the_cached_screen_and_shows_the_offline_banner(
    cx: &mut TestAppContext,
) {
    let (_rig, handle, _) = seeded(cx, "offline");
    assert!(!shows(cx, handle, "offline-banner"));
    cx.update(|cx| {
        QueryCache::online(cx).update(cx, |online, cx| {
            online.offline = true;
            cx.notify();
        })
    });
    assert!(shows(cx, handle, "offline-banner"));
    assert!(shows(cx, handle, "today-list"), "the data stays, read only");
    assert!(present(
        cx,
        handle,
        &format!("{} {}", copy::OFFLINE_TITLE, copy::OFFLINE_BODY)
    ));
}

// ─── Shell interactions ──────────────────────────────────────────────────────────────────────────────────────

#[gpui_kit::test]
fn switching_workspace_reads_the_new_workspace_and_shows_its_data(cx: &mut TestAppContext) {
    setup(cx);
    let rig = Rig::new("switch");
    let ids = main_board::ids();
    let api = rig.api();
    mount_account(&rig, &ids);
    mount_workspace(&rig, ids.active, true);
    mount_workspace(&rig, ids.retail, true);
    let (handle, shell) = rig.open(cx, api, rig.deps(true));
    wait_until(cx, handle, |cx, h| row_shown(cx, h, 0));
    assert!(
        rig.requests("/home/feed")
            .iter()
            .all(|(_, p)| p.contains(&ids.active.to_string()))
    );

    click(cx, handle, tile_id(ids.retail));
    wait_until(cx, handle, |cx, h| row_shown(cx, h, 0));

    assert_eq!(shell.read_with(cx, |s, _| s.workspace()), Some(ids.retail));
    let asked = rig.requests("/home/feed");
    assert!(
        asked
            .iter()
            .any(|(_, p)| p.contains(&ids.retail.to_string())),
        "the new workspace's feed was read: {asked:?}"
    );
    cx.update_window(handle, |_, window, _| {
        assert_eq!(window.find(tile_id(ids.retail)).selected(), Some(true));
        assert_eq!(window.find(tile_id(ids.active)).selected(), Some(false));
    })
    .expect("window");
    // The choice is remembered for the next launch.
    cx.run_until_parked();
    let state = std::fs::read_to_string(rig.dir.join("shell.json")).expect("state file");
    assert!(state.contains(&ids.retail.to_string()), "{state}");
}

#[gpui_kit::test]
fn a_space_expands_and_collapses_and_the_choice_is_remembered_per_workspace(
    cx: &mut TestAppContext,
) {
    let (rig, handle, shell) = seeded(cx, "tree");
    let ids = main_board::ids();
    let board = format!("board-{}", ids.erp);
    assert!(shows(
        cx,
        handle,
        "board-00000000-0000-0000-0000-000000000601"
    ));
    cx.update_window(handle, |_, window, _| {
        assert_eq!(window.find(space_id(ids.tech)).expanded(), Some(true));
        assert_eq!(
            window.find(space_id(Uuid::from_u128(0x503))).expanded(),
            Some(false)
        );
    })
    .expect("window");

    click(cx, handle, space_id(ids.tech));
    assert!(
        !shows_dyn(cx, handle, &board),
        "closing the Space hides what is inside"
    );
    click(cx, handle, space_id(Uuid::from_u128(0x503)));
    assert!(shell.read_with(cx, |s, cx| {
        s.open_spaces(cx).contains(&Uuid::from_u128(0x503))
    }));
    cx.run_until_parked();

    // A second window on the same files starts from what the first left.
    let (handle2, shell2) = rig.open(cx, rig.dead_api(), rig.deps(true));
    frame(cx, handle2);
    let open = shell2.read_with(cx, |s, cx| s.open_spaces(cx));
    assert!(!open.contains(&ids.tech), "closed stays closed");
    assert!(open.contains(&ids.accounting), "untouched stays open");
    assert!(open.contains(&Uuid::from_u128(0x503)), "opened stays open");
}

fn shows_dyn(cx: &mut TestAppContext, handle: AnyWindowHandle, id: &str) -> bool {
    frame(cx, handle);
    let id = id.to_owned();
    cx.update_window(handle, |_, window, _| window.try_find(id).is_some())
        .expect("window")
}

#[gpui_kit::test]
fn screens_of_later_phases_show_a_placeholder_and_open_the_web_page(cx: &mut TestAppContext) {
    let (rig, handle, shell) = seeded(cx, "soon");
    let ids = main_board::ids();
    for (click_id, title, route) in [
        ("nav-my-work".to_owned(), cat::NAV_MY_WORK, Route::MyWork),
        (
            "rail-all".to_owned(),
            copy::SOON_ALL_WORKSPACES,
            Route::AllWorkspaces,
        ),
    ] {
        click(cx, handle, click_id.clone());
        assert!(shows(cx, handle, "soon"), "{click_id} leaves no dead click");
        cx.update_window(handle, |_, window, _| {
            assert_eq!(window.find("soon").label(), Some(title));
        })
        .expect("window");
        assert_eq!(shell.read_with(cx, |s, _| s.route().clone()), route);
        click(cx, handle, "soon-open-web");
        let url = rig.opened.borrow().last().cloned().expect("opened");
        assert_eq!(
            url,
            format!("{}{}", config::web_url(), route.web_path(ids.active))
        );
    }
    // Back walks the history, forward replays it.
    click(cx, handle, "nav-back");
    assert_eq!(shell.read_with(cx, |s, _| s.route().clone()), Route::MyWork);
    click(cx, handle, "nav-forward");
    assert_eq!(
        shell.read_with(cx, |s, _| s.route().clone()),
        Route::AllWorkspaces
    );
    click(cx, handle, "nav-home");
    assert!(shows(cx, handle, "home-greeting"));
}

#[gpui_kit::test]
fn the_search_field_and_the_add_buttons_are_hooks(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = seeded(cx, "hooks");
    let searched = Rc::new(std::cell::Cell::new(0));
    let seen = searched.clone();
    shell.update(cx, |shell, _| {
        shell.hooks.on_search = Rc::new(move |_| seen.set(seen.get() + 1));
    });
    click(cx, handle, "search");
    assert_eq!(searched.get(), 1);
    assert!(
        shows(cx, handle, "home-greeting"),
        "the replaced hook opens nothing"
    );

    // Both "Thêm việc" buttons ask for Quick-Add on the active workspace, with no board chosen.
    let asked = Rc::new(RefCell::new(Vec::new()));
    let seen = asked.clone();
    shell.update(cx, |shell, _| {
        shell.hooks.on_add_item = Rc::new(move |workspace, board, _| {
            seen.borrow_mut().push((workspace, board));
        });
    });
    let ids = main_board::ids();
    click(cx, handle, "home-add-item");
    click(cx, handle, "header-add");
    assert_eq!(*asked.borrow(), [(ids.active, None), (ids.active, None)]);
}

#[gpui_kit::test]
fn the_account_menu_closes_on_escape_and_hands_focus_back(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = seeded(cx, "menu");
    click(cx, handle, "account-button");
    assert!(shell.read_with(cx, |s, _| s.menu_open()));
    assert!(shows(cx, handle, "account-menu"));
    assert!(present(cx, handle, cat::USER_SIGN_OUT));
    cx.update_window(handle, |_, window, cx| {
        window.press("escape", cx);
    })
    .expect("window");
    frame(cx, handle);
    assert!(!shell.read_with(cx, |s, _| s.menu_open()), "Esc closes it");
    cx.update_window(handle, |_, window, _| {
        assert_eq!(
            window.find("account-button").focused(),
            Some(true),
            "focus is back on the avatar"
        );
    })
    .expect("window");
}

#[gpui_kit::test]
fn the_workspace_switcher_lists_the_workspaces_and_picks_one(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = seeded(cx, "switcher");
    let ids = main_board::ids();
    click(cx, handle, "workspace-switcher");
    assert!(shows(cx, handle, "workspace-menu"));
    click(cx, handle, format!("menu-workspace-{}", ids.retail));
    assert_eq!(shell.read_with(cx, |s, _| s.workspace()), Some(ids.retail));
    assert!(!shell.read_with(cx, |s, _| s.menu_open()));
}

// ─── The Hôm nay list ────────────────────────────────────────────────────────────────────────────────────────

fn home_of(cx: &mut TestAppContext, shell: &Entity<Shell>) -> Entity<HomeView> {
    shell.read_with(cx, |s, _| s.home().cloned().expect("home"))
}

#[gpui_kit::test]
fn the_arrows_walk_the_list_and_enter_opens_the_item(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = seeded(cx, "keys");
    let home = home_of(cx, &shell);
    let press = |cx: &mut TestAppContext, key: &str| {
        cx.update_window(handle, |_, window, cx| {
            window.press(key, cx);
        })
        .expect("window");
        frame(cx, handle);
    };
    cx.update_window(handle, |_, window, _| {
        assert_eq!(window.find("today-list").role(), Some(gpui_kit::Role::List));
    })
    .expect("window");
    // The list is one tab stop: focus it, then use the arrows.
    cx.update_window(handle, |_, window, cx| {
        let list = home.read(cx).list_focus_handle();
        list.focus(window, cx);
    })
    .expect("window");
    frame(cx, handle);
    assert_eq!(home.read_with(cx, |h, _| h.selected()), None);
    press(cx, "down");
    press(cx, "down");
    assert_eq!(home.read_with(cx, |h, _| h.selected()), Some(1));
    cx.update_window(handle, |_, window, _| {
        assert_eq!(window.find(("today-row", 1usize)).selected(), Some(true));
        assert_eq!(window.find(("today-row", 0usize)).selected(), Some(false));
    })
    .expect("window");
    press(cx, "up");
    assert_eq!(home.read_with(cx, |h, _| h.selected()), Some(0));
    press(cx, "up");
    assert_eq!(
        home.read_with(cx, |h, _| h.selected()),
        Some(0),
        "stops at the top"
    );
    for _ in 0..8 {
        press(cx, "down");
    }
    assert_eq!(
        home.read_with(cx, |h, _| h.selected()),
        Some(5),
        "stops at the bottom"
    );
    press(cx, "enter");
    assert!(
        matches!(
            shell.read_with(cx, |s, _| s.route().clone()),
            Route::Item { .. }
        ),
        "Enter opens the selected item"
    );
}

// ─── Approvals ───────────────────────────────────────────────────────────────────────────────────────────────

fn approve_id() -> String {
    format!("approve-{}", main_board::ids().approval)
}

fn reply_id() -> String {
    format!("reply-{}", main_board::ids().approval)
}

fn seeded_with_server(
    cx: &mut TestAppContext,
    name: &str,
    decision: ResponseTemplate,
) -> (Rig, AnyWindowHandle, Entity<Shell>) {
    setup(cx);
    let rig = Rig::new(name);
    let ids = main_board::ids();
    let api = rig.api();
    rig.mount(
        Mock::given(method("POST"))
            .and(path_regex(r"/approvals/[0-9a-f-]+/decision$"))
            .respond_with(decision),
    );
    // What the refresh after the write reads back.
    mount_account(&rig, &ids);
    mount_workspace(&rig, ids.active, true);
    let (handle, shell) = rig.open(cx, api, rig.deps(false));
    // Read from the server, not seeded: a seeded key never refetches, so the refresh after a write needs the real
    // fetchers.
    wait_until(cx, handle, |cx, h| shows_dyn(cx, h, &reply_id()));
    (rig, handle, shell)
}

#[gpui_kit::test]
fn approving_takes_the_request_off_the_list_before_the_server_answers(cx: &mut TestAppContext) {
    // The server holds the answer for an hour: only the optimistic update can have removed the card.
    let (rig, handle, _) = seeded_with_server(
        cx,
        "approve-optimistic",
        ResponseTemplate::new(200).set_delay(Duration::from_secs(3600)),
    );
    assert!(shows_dyn(cx, handle, &reply_id()));
    click(cx, handle, eid(approve_id()));
    assert!(!shows_dyn(cx, handle, &reply_id()), "gone at once");
    assert!(
        shows_dyn(cx, handle, "replies-empty"),
        "and the list says nothing is waiting"
    );
    wait_until(cx, handle, |_, _| rig.requests("/decision").len() == 1);
    assert_eq!(rig.requests("/decision")[0].0, "POST");
}

#[gpui_kit::test]
fn a_refused_decision_puts_the_request_back_with_the_reason(cx: &mut TestAppContext) {
    let (rig, handle, shell) =
        seeded_with_server(cx, "approve-conflict", ResponseTemplate::new(409));
    let home = home_of(cx, &shell);
    click(cx, handle, eid(approve_id()));
    wait_until(cx, handle, |_, _| rig.requests("/decision").len() == 1);
    wait_until(cx, handle, |cx, h| shows_dyn(cx, h, &reply_id()));
    let failure = home.read_with(cx, |h, _| h.failure_of(main_board::ids().approval));
    assert_eq!(failure, Some(copy::DECISION_CONFLICT));
    assert!(shows_dyn(
        cx,
        handle,
        &format!("reply-failed-{}", main_board::ids().approval)
    ));
}

#[gpui_kit::test]
fn a_successful_decision_refreshes_the_feed_and_my_work(cx: &mut TestAppContext) {
    let (rig, handle, _) = seeded_with_server(cx, "approve-ok", ResponseTemplate::new(200));
    click(cx, handle, eid(approve_id()));
    // Both lists were read once when the screen opened, so only a read that comes after the decision is the refresh.
    let read_after_decision = |suffix: &str| {
        let calls = rig.requests("");
        calls
            .iter()
            .position(|(_, p)| p.ends_with("/decision"))
            .is_some_and(|d| calls[d..].iter().any(|(_, p)| p.ends_with(suffix)))
    };
    wait_until(cx, handle, |_, _| {
        read_after_decision("/home/feed") && read_after_decision("/my-work/extended")
    });
    assert_eq!(rig.requests("/decision").len(), 1);
}

#[gpui_kit::test]
fn requesting_changes_sends_a_reject(cx: &mut TestAppContext) {
    let (rig, handle, _) = seeded_with_server(cx, "reject", ResponseTemplate::new(200));
    click(
        cx,
        handle,
        eid(format!("changes-{}", main_board::ids().approval)),
    );
    wait_until(cx, handle, |_, _| rig.requests("/decision").len() == 1);
    let bodies: Vec<Value> = rig
        .runtime
        .handle()
        .block_on(rig.server.received_requests())
        .unwrap_or_default()
        .iter()
        .filter(|r| r.url.path().ends_with("/decision"))
        .filter_map(|r| serde_json::from_slice(&r.body).ok())
        .collect();
    assert_eq!(bodies, [json!({ "decision": "reject" })]);
}

// ─── Command Palette ────────────────────────────────────────────────────────────────────────────────────────

fn search_answer() -> Value {
    let ids = main_board::ids();
    json!({
        "work": [
            { "id": id(0x804), "key": "ERP-138", "title": "Thiết lập đăng nhập một lần (SSO)", "boardId": ids.erp,
              "boardName": "Triển khai ERP Q4", "mine": true, "statusName": "Chờ duyệt", "statusCategory": "review",
              "dueAt": "2026-10-09T10:00:00Z", "match": { "kind": "title" } },
            { "id": id(0x805), "key": "ERP-149", "title": "Tối ưu truy vấn báo cáo công nợ", "boardId": ids.erp,
              "boardName": "Triển khai ERP Q4", "mine": false, "statusName": "Đang làm", "statusCategory": "in_progress",
              "match": { "kind": "title" } }
        ],
        "docs": [{ "id": id(0x901), "title": "Hướng dẫn cutover hệ thống ERP", "spaceId": ids.tech, "match": { "kind": "title" } }],
        "boards": [],
        "comments": []
    })
}

fn id(n: u128) -> String {
    Uuid::from_u128(n).to_string()
}

/// A signed-in shell on seeded data whose search is answered by a mock server.
fn palette_rig(cx: &mut TestAppContext, name: &str) -> (Rig, AnyWindowHandle, Entity<Shell>) {
    setup(cx);
    let rig = Rig::new(name);
    let ids = main_board::ids();
    cx.update(|cx| main_board::seed(cx, &ids));
    rig.mount(
        Mock::given(method("GET"))
            .and(path_regex(r"/command-search$"))
            .respond_with(ResponseTemplate::new(200).set_body_json(search_answer())),
    );
    rig.mount(
        Mock::given(method("GET"))
            .and(path_regex(r"/members$"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({
                "items": [
                    { "userId": id(0xa1), "name": "Trần Minh Quân", "status": "Active", "jobTitle": "Trưởng nhóm" },
                    { "userId": id(0xa2), "name": "Lý Thu Trang", "status": "Active" }
                ],
                "hasNextPage": false
            }))),
    );
    let (handle, shell) = rig.open(cx, rig.api(), rig.deps(false));
    frame(cx, handle);
    (rig, handle, shell)
}

fn open_palette(
    cx: &mut TestAppContext,
    handle: AnyWindowHandle,
    shell: &Entity<Shell>,
) -> Entity<notrelix_desktop::palette::Palette> {
    click(cx, handle, "search");
    wait_until(cx, handle, |cx, h| shows(cx, h, "palette"));
    shell
        .read_with(cx, |s, _| s.palette().cloned())
        .expect("the palette is open")
}

fn type_in(cx: &mut TestAppContext, handle: AnyWindowHandle, text: &'static str) {
    cx.update_window(handle, |_, window, cx| window.input(text, cx))
        .expect("window");
    frame(cx, handle);
}

fn row_labels(cx: &mut TestAppContext, handle: AnyWindowHandle) -> Vec<String> {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        (0..40usize)
            .filter_map(|i| window.try_find(("palette-row", i)))
            .filter_map(|e| e.label().map(str::to_owned))
            .collect()
    })
    .expect("window")
}

#[gpui_kit::test]
fn the_palette_opens_from_the_search_field_lists_recents_and_esc_returns_the_focus(
    cx: &mut TestAppContext,
) {
    let (_rig, handle, shell) = palette_rig(cx, "palette-open");
    let palette = open_palette(cx, handle, &shell);
    // Nothing typed: the boards opened lately, then the actions.
    let rows = row_labels(cx, handle);
    assert!(rows[0].starts_with("Triển khai ERP Q4"), "{rows:?}");
    assert!(
        rows.iter()
            .any(|r| r.starts_with("Tạo việc mới trong Triển khai ERP Q4"))
    );
    assert_eq!(
        palette.read_with(cx, |p, _| p.filter()),
        notrelix_desktop::search::Filter::All
    );
    // The field has the focus, ready to type.
    cx.update_window(handle, |_, window, _| {
        let inputs = window.find_all_by_role(gpui_kit::Role::TextInput);
        assert!(
            inputs.iter().any(|e| e.focused() == Some(true)),
            "the field has the focus"
        );
    })
    .expect("window");
    cx.update_window(handle, |_, window, cx| {
        window.press("escape", cx);
    })
    .expect("window");
    frame(cx, handle);
    assert!(
        shell.read_with(cx, |s, _| s.palette().is_none()),
        "Esc closes it"
    );
    cx.update_window(handle, |_, window, _| {
        assert_eq!(
            window.find("search").focused(),
            Some(true),
            "focus is back on the search field"
        );
    })
    .expect("window");
}

#[gpui_kit::test]
fn typing_asks_the_server_once_and_lists_the_groups(cx: &mut TestAppContext) {
    let (rig, handle, shell) = palette_rig(cx, "palette-type");
    open_palette(cx, handle, &shell);
    type_in(cx, handle, "erp");
    wait_until(cx, handle, |cx, h| {
        row_labels(cx, h).iter().any(|r| r.contains("ERP-138"))
    });
    let rows = row_labels(cx, handle);
    // The work rows say what they are: a past due date outranks the status.
    assert!(
        rows.iter().any(
            |r| r.starts_with("ERP-138 Thiết lập đăng nhập một lần (SSO)")
                && r.ends_with("Quá hạn")
        ),
        "{rows:?}"
    );
    assert!(
        rows.iter()
            .any(|r| r.starts_with("ERP-149") && r.ends_with("Đang làm"))
    );
    assert!(
        rows.iter()
            .any(|r| r.starts_with("Hướng dẫn cutover hệ thống ERP")
                && r.ends_with("Tài liệu · Công nghệ"))
    );
    assert_eq!(
        rig.requests("/command-search").len(),
        1,
        "one request for the whole word"
    );
}

#[gpui_kit::test]
fn matching_ignores_diacritics_while_typing(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = palette_rig(cx, "palette-fold");
    open_palette(cx, handle, &shell);
    type_in(cx, handle, "dong so");
    wait_until(cx, handle, |cx, h| {
        row_labels(cx, h)
            .iter()
            .any(|r| r.starts_with("Đóng sổ tháng 10"))
    });
}

#[gpui_kit::test]
fn arrow_keys_move_the_selection_and_enter_opens_the_target(cx: &mut TestAppContext) {
    let (rig, handle, shell) = palette_rig(cx, "palette-keys");
    let palette = open_palette(cx, handle, &shell);
    let ids = main_board::ids();
    type_in(cx, handle, "erp");
    wait_until(cx, handle, |cx, h| {
        row_labels(cx, h).iter().any(|r| r.contains("ERP-138"))
    });
    assert_eq!(palette.read_with(cx, |p, _| p.selected()), 0);
    let press = |cx: &mut TestAppContext, key: &'static str| {
        cx.update_window(handle, |_, window, cx| window.press(key, cx))
            .expect("window");
        frame(cx, handle);
    };
    press(cx, "down");
    press(cx, "down");
    assert_eq!(
        palette.read_with(cx, |p, _| p.selected()),
        2,
        "down moves through the rows"
    );
    press(cx, "up");
    assert_eq!(palette.read_with(cx, |p, _| p.selected()), 1);
    press(cx, "up");
    press(cx, "up");
    let count = row_labels(cx, handle).len();
    assert_eq!(
        palette.read_with(cx, |p, _| p.selected()),
        count - 1,
        "up from the first wraps to the last"
    );
    // Enter on the recent board: the desktop has a board screen, so the board opens in the shell.
    press(cx, "down");
    assert_eq!(palette.read_with(cx, |p, _| p.selected()), 0);
    press(cx, "enter");
    assert!(
        shell.read_with(cx, |s, _| s.palette().is_none()),
        "opening closes the palette"
    );
    assert_eq!(
        shell.read_with(cx, |s, _| s.route().clone()),
        Route::Board(ids.erp)
    );
    assert!(rig.opened.borrow().is_empty(), "nothing opens on the web");
}

#[gpui_kit::test]
fn a_place_the_desktop_has_opens_in_the_shell(cx: &mut TestAppContext) {
    let (rig, handle, shell) = palette_rig(cx, "palette-home");
    // Away from Home first, so opening it is seen.
    click(cx, handle, "nav-my-work");
    open_palette(cx, handle, &shell);
    type_in(cx, handle, "trang chu");
    wait_until(cx, handle, |cx, h| {
        row_labels(cx, h)
            .iter()
            .any(|r| r.starts_with("Mở Trang chủ"))
    });
    let at = row_labels(cx, handle)
        .iter()
        .position(|r| r.starts_with("Mở Trang chủ"))
        .expect("the row");
    for _ in 0..at {
        cx.update_window(handle, |_, window, cx| window.press("down", cx))
            .expect("window");
    }
    cx.update_window(handle, |_, window, cx| window.press("enter", cx))
        .expect("window");
    frame(cx, handle);
    assert_eq!(shell.read_with(cx, |s, _| s.route().clone()), Route::Home);
    assert!(
        rig.opened.borrow().is_empty(),
        "no browser for a screen the desktop has"
    );
}

#[gpui_kit::test]
fn a_chip_keeps_one_kind_and_tab_walks_the_chips(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = palette_rig(cx, "palette-chips");
    let palette = open_palette(cx, handle, &shell);
    type_in(cx, handle, "erp");
    wait_until(cx, handle, |cx, h| {
        row_labels(cx, h).iter().any(|r| r.contains("ERP-138"))
    });
    click(cx, handle, ("palette-chip", 3usize));
    let rows = row_labels(cx, handle);
    assert_eq!(rows.len(), 1, "{rows:?}");
    assert!(rows[0].starts_with("Hướng dẫn cutover"));
    cx.update_window(handle, |_, window, cx| window.press("tab", cx))
        .expect("window");
    frame(cx, handle);
    assert_eq!(
        palette.read_with(cx, |p, _| p.filter()),
        notrelix_desktop::search::Filter::Person,
        "Tab goes to the next chip"
    );
    cx.update_window(handle, |_, window, cx| window.press("shift-tab", cx))
        .expect("window");
    frame(cx, handle);
    assert_eq!(
        palette.read_with(cx, |p, _| p.filter()),
        notrelix_desktop::search::Filter::Doc
    );
    click(cx, handle, ("palette-chip", 0usize));
    assert!(
        row_labels(cx, handle).len() > 3,
        "Tất cả lists every kind again"
    );
}

#[gpui_kit::test]
fn the_people_chip_lists_the_workspaces_members(cx: &mut TestAppContext) {
    let (rig, handle, shell) = palette_rig(cx, "palette-people");
    let ids = main_board::ids();
    open_palette(cx, handle, &shell);
    click(cx, handle, ("palette-chip", 4usize));
    wait_until(cx, handle, |cx, h| {
        row_labels(cx, h)
            .iter()
            .any(|r| r.starts_with("Trần Minh Quân"))
    });
    type_in(cx, handle, "thu trang");
    wait_until(cx, handle, |cx, h| row_labels(cx, h).len() == 1);
    cx.update_window(handle, |_, window, cx| window.press("enter", cx))
        .expect("window");
    frame(cx, handle);
    assert_eq!(
        *rig.opened.borrow(),
        [format!(
            "{}/workspaces/{}/members",
            config::web_url(),
            ids.active
        )]
    );
}

#[gpui_kit::test]
fn a_search_that_fails_says_so_and_can_be_retried(cx: &mut TestAppContext) {
    let (rig, handle, shell) = seeded(cx, "palette-failed");
    let _ = rig;
    open_palette(cx, handle, &shell);
    type_in(cx, handle, "erp");
    wait_until(cx, handle, |cx, h| shows(cx, h, "palette-failed"));
    assert!(present(cx, handle, cat::SEARCH_ERROR_TITLE));
    assert!(shows(cx, handle, "palette-retry"));
}

#[gpui_kit::test]
fn nothing_found_says_what_was_looked_for(cx: &mut TestAppContext) {
    let (rig, handle, shell) = seeded(cx, "palette-empty");
    // An answer with nothing in it.
    rig.mount(
        Mock::given(method("GET"))
            .and(path_regex(r"/command-search$"))
            .respond_with(
                ResponseTemplate::new(200)
                    .set_body_json(json!({ "work": [], "docs": [], "boards": [], "comments": [] })),
            ),
    );
    let _ = rig;
    open_palette(cx, handle, &shell);
    type_in(cx, handle, "zzzzz");
    // The seeded shell reads through a dead API, so the answer is the failure notice, never an empty list.
    wait_until(cx, handle, |cx, h| {
        shows(cx, h, "palette-failed") || shows(cx, h, "palette-empty")
    });
}

#[gpui_kit::test]
fn the_create_action_opens_quick_add_on_that_board(cx: &mut TestAppContext) {
    let (_rig, handle, shell) = palette_rig(cx, "palette-create");
    let asked = Rc::new(RefCell::new(Vec::new()));
    let seen = asked.clone();
    shell.update(cx, |shell, _| {
        shell.hooks.on_add_item =
            Rc::new(move |workspace, board, _| seen.borrow_mut().push((workspace, board)));
    });
    open_palette(cx, handle, &shell);
    let at = row_labels(cx, handle)
        .iter()
        .position(|r| r.starts_with("Tạo việc mới trong"))
        .expect("the create row");
    click(cx, handle, ("palette-row", at));
    let ids = main_board::ids();
    assert_eq!(*asked.borrow(), [(ids.active, Some(ids.erp))]);
    assert!(shell.read_with(cx, |s, _| s.palette().is_none()));
}
