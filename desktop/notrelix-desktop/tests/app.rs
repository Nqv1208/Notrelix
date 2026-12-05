//! The root view against a mock backend through the real session: launch with and without a stored token, the
//! account scope after sign-in, an ended session, and sign-out. Waits are on state, never on elapsed time.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    app::{Account, AppRoot},
    copy,
    fixtures::main_board,
    window_state::Mode,
};
use nx_api::{
    Api, ErrorKind, Runtime,
    cache::QueryCache,
    native_flow::Pkce,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{header, method, path},
};

const USER_ID: &str = "01a19d73-97cc-76c2-8b1e-7cf9459fe4f5";

fn session_body(access: &str, refresh: &str) -> Value {
    json!({
        "accessToken": access, "refreshToken": refresh,
        "user": { "id": USER_ID, "email": "demo@notrelix.com", "name": "demo", "emailConfirmed": true },
        "workspaceProvisioning": "pending"
    })
}

fn bootstrap_body() -> Value {
    json!({
        "user": { "id": USER_ID, "email": "demo@notrelix.com", "name": "demo", "emailConfirmed": true },
        "workspaces": [{ "id": "7d3b2f0e-0c1a-4a6e-8f0d-1f6f5d0f3b11", "name": "Minh An Group", "slug": "minh-an", "accountId": "c0a8a6f2-3f4b-4d57-9d3e-6f1c6f0c9a22" }],
        "personalWorkspace": { "status": "ready" }
    })
}

struct Rig {
    runtime: Arc<Runtime>,
    server: MockServer,
    store: MemoryStore,
}

impl Rig {
    fn new() -> Self {
        let runtime = Arc::new(Runtime::start().expect("runtime"));
        let server = runtime.handle().block_on(MockServer::start());
        Self {
            runtime,
            server,
            store: MemoryStore::default(),
        }
    }

    fn mount(&self, mock: Mock) {
        self.runtime.handle().block_on(mock.mount(&self.server));
    }

    fn refresh_ok(&self) {
        self.mount(
            Mock::given(method("POST"))
                .and(path("/api/v1/auth/refresh"))
                .respond_with(
                    ResponseTemplate::new(200).set_body_json(session_body("access-2", "refresh-2")),
                ),
        );
    }

    /// The JSON bodies of the requests the mock server received at `path`.
    fn requests(&self, path: &str) -> Vec<Value> {
        let received = self
            .runtime
            .handle()
            .block_on(self.server.received_requests())
            .unwrap_or_default();
        received
            .iter()
            .filter(|r| r.url.path() == path)
            .filter_map(|r| serde_json::from_slice(&r.body).ok())
            .collect()
    }

    fn bootstrap_ok(&self) {
        self.mount(
            Mock::given(method("GET"))
                .and(path("/api/v1/auth/bootstrap"))
                .and(header("authorization", "Bearer access-2"))
                .respond_with(ResponseTemplate::new(200).set_body_json(bootstrap_body())),
        );
    }

    fn open(&self, cx: &mut TestAppContext, base: &str) -> (AnyWindowHandle, Entity<AppRoot>, Api) {
        cx.update(nx_ui::init);
        cx.update(QueryCache::install);
        cx.update(notrelix_desktop::bind_keys);
        cx.executor().allow_parking();
        let vault = Arc::new(Vault::new(Box::new(self.store.clone())));
        let api = Api::new(
            base,
            self.runtime.handle().clone(),
            vault,
            Arc::new(AlwaysLaunched),
        )
        .expect("api");
        let spy = api.clone();
        let (handle, view) = cx.update(|cx| {
            gpui_kit::open_window(
                WindowOptions {
                    window_bounds: Some(WindowBounds::Windowed(Bounds {
                        origin: point(px(0.), px(0.)),
                        size: size(px(960.), px(640.)),
                    })),
                    ..Default::default()
                },
                cx,
                move |window, cx| {
                    cx.new(|cx| AppRoot::with_deps(api, main_board::deps(None), window, cx))
                },
            )
            .expect("window")
        });
        (handle, view, spy)
    }
}

/// Steps the UI until `done` holds. The bound only matters when something is broken.
fn wait_until(
    cx: &mut TestAppContext,
    handle: AnyWindowHandle,
    mut done: impl FnMut(&mut TestAppContext, AnyWindowHandle) -> bool,
) {
    for _ in 0..5000 {
        cx.executor().advance_clock(Duration::from_millis(10));
        cx.run_until_parked();
        cx.update_window(handle, |_, window, cx| window.render_frame(cx))
            .expect("window");
        if done(cx, handle) {
            return;
        }
        std::thread::sleep(Duration::from_millis(2));
    }
    panic!("the screen never reached the expected state");
}

fn shows(cx: &mut TestAppContext, handle: AnyWindowHandle, id: &'static str) -> bool {
    cx.update_window(handle, |_, window, _| window.try_find(id).is_some())
        .expect("window")
}

#[gpui_kit::test]
fn with_nothing_stored_launch_lands_on_sign_in(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let (handle, _, _) = rig.open(cx, &rig.server.uri());
    wait_until(cx, handle, |cx, h| shows(cx, h, "sign-in-email"));
}

#[gpui_kit::test]
fn a_stored_token_signs_in_silently_and_loads_the_account_scope(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.store.set_for_test("stored");
    rig.refresh_ok();
    rig.bootstrap_ok();
    let (handle, view, _) = rig.open(cx, &rig.server.uri());

    wait_until(cx, handle, |cx, h| shows(cx, h, "shell"));

    let account = view.read_with(cx, |v, _| v.account.clone());
    let Some(Account::Ready(scope)) = account else {
        panic!("{account:?}")
    };
    assert_eq!(scope.user.name, "demo");
    assert_eq!(scope.workspaces[0].name, "Minh An Group");
    assert!(
        shows(cx, handle, "home-greeting"),
        "Home is the first screen of the shell"
    );
    assert_eq!(
        rig.store.peek().as_deref(),
        Some("refresh-2"),
        "the rotated token is in the vault"
    );
    assert!(!shows(cx, handle, "sign-in-email"));
}

#[gpui_kit::test]
fn a_refused_token_lands_on_sign_in_with_the_expired_notice(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.store.set_for_test("revoked");
    rig.mount(
        Mock::given(method("POST"))
            .and(path("/api/v1/auth/refresh"))
            .respond_with(ResponseTemplate::new(401)),
    );
    let (handle, view, _) = rig.open(cx, &rig.server.uri());

    wait_until(cx, handle, |cx, h| shows(cx, h, "sign-in-notice"));

    assert_eq!(rig.store.peek(), None);
    assert!(view.read_with(cx, |v, _| v.account.is_none()));
}

#[gpui_kit::test]
fn sign_out_drops_the_account_and_the_keychain_item_and_returns_to_sign_in(
    cx: &mut TestAppContext,
) {
    let rig = Rig::new();
    rig.store.set_for_test("stored");
    rig.refresh_ok();
    rig.bootstrap_ok();
    rig.mount(
        Mock::given(method("POST"))
            .and(path("/api/v1/auth/logout"))
            .respond_with(ResponseTemplate::new(200)),
    );
    let (handle, view, _) = rig.open(cx, &rig.server.uri());
    wait_until(cx, handle, |cx, h| shows(cx, h, "shell"));

    view.update(cx, |root, cx| root.sign_out(cx));
    wait_until(cx, handle, |cx, h| shows(cx, h, "sign-in-email"));

    assert!(
        view.read_with(cx, |v, _| v.account.is_none()),
        "the account scope is dropped"
    );
    assert_eq!(rig.store.peek(), None);
    assert!(
        !shows(cx, handle, "sign-in-notice"),
        "a chosen sign-out is not an expiry"
    );
    assert!(
        cx.update(|cx| QueryCache::keys(cx)).is_empty(),
        "everything cached for the person is dropped with the session"
    );
    assert!(view.read_with(cx, |v, _| v.shell.is_none()));
}

/// One window, two modes: the shell is drawn for the Main board's size and Sign-In for its own, and the window
/// follows the session between them.
#[gpui_kit::test]
fn the_window_takes_each_modes_size_and_remembers_the_mode(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.store.set_for_test("stored");
    rig.refresh_ok();
    rig.bootstrap_ok();
    rig.mount(
        Mock::given(method("POST"))
            .and(path("/api/v1/auth/logout"))
            .respond_with(ResponseTemplate::new(200)),
    );
    let (handle, view, _) = rig.open(cx, &rig.server.uri());
    // The window opened at 960x640 and the session says signed in: the shell's size.
    wait_until(cx, handle, |cx, h| shows(cx, h, "shell"));
    let size_of = |cx: &mut TestAppContext| {
        cx.update_window(handle, |_, window, _| {
            let s = window.bounds().size;
            (f32::from(s.width), f32::from(s.height))
        })
        .expect("window")
    };
    assert_eq!(size_of(cx), (1440., 900.));
    assert_eq!(view.read_with(cx, |v, _| v.mode()), Mode::Shell);

    view.update(cx, |root, cx| root.sign_out(cx));
    wait_until(cx, handle, |cx, h| shows(cx, h, "sign-in-email"));
    assert_eq!(size_of(cx), (960., 640.));
    let saved = view.read_with(cx, |v, _| v.saved_window());
    assert_eq!(saved.last, Mode::SignIn);
}

#[gpui_kit::test]
fn cmd_k_reaches_the_search_hook_through_the_root(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.store.set_for_test("stored");
    rig.refresh_ok();
    rig.bootstrap_ok();
    let (handle, view, _) = rig.open(cx, &rig.server.uri());
    wait_until(cx, handle, |cx, h| shows(cx, h, "shell"));
    let hits = std::rc::Rc::new(std::cell::Cell::new(0));
    let seen = hits.clone();
    let shell = view.read_with(cx, |v, _| v.shell.clone().expect("shell"));
    shell.update(cx, |s, _| {
        s.hooks.on_search = std::rc::Rc::new(move |_| seen.set(seen.get() + 1))
    });
    view.update(cx, |root, cx| root.open_search(cx));
    assert_eq!(hits.get(), 1);
}

/// Every shortcut of the menus, pressed in a signed-in window: it reaches its action and the action does its work.
#[gpui_kit::test]
fn every_menu_shortcut_does_its_work_in_a_signed_in_window(cx: &mut TestAppContext) {
    use notrelix_desktop::{ApiHandle, RootHandle, route::Route};
    let rig = Rig::new();
    rig.store.set_for_test("stored");
    let (first, second) = (
        "7d3b2f0e-0c1a-4a6e-8f0d-1f6f5d0f3b11",
        "7d3b2f0e-0c1a-4a6e-8f0d-1f6f5d0f3b12",
    );
    rig.mount(
        Mock::given(method("GET"))
            .and(path("/api/v1/auth/bootstrap"))
            .respond_with(ResponseTemplate::new(200).set_body_json(json!({
                "user": { "id": USER_ID, "email": "demo@notrelix.com", "name": "demo", "emailConfirmed": true },
                "workspaces": [
                    { "id": first, "name": "Minh An Group", "slug": "minh-an", "accountId": "c0a8a6f2-3f4b-4d57-9d3e-6f1c6f0c9a22" },
                    { "id": second, "name": "Minh An Retail", "slug": "retail", "accountId": "c0a8a6f2-3f4b-4d57-9d3e-6f1c6f0c9a22" }
                ],
                "personalWorkspace": { "status": "ready" }
            }))),
    );
    rig.refresh_ok();
    let (handle, view, api) = rig.open(cx, &rig.server.uri());
    wait_until(cx, handle, |cx, h| shows(cx, h, "shell"));
    let shell = view.read_with(cx, |v, _| v.shell.clone().expect("shell"));
    cx.update(|cx| {
        notrelix_desktop::register_actions(cx);
        cx.set_global(ApiHandle(api));
        cx.set_global(RootHandle(view.clone()));
    });
    shell.update(cx, |s, cx| s.sync_menus(cx));
    let press = |cx: &mut TestAppContext, key: &'static str| {
        cx.update_window(handle, |_, window, cx| window.press(key, cx))
            .expect("window");
        cx.run_until_parked();
    };
    let route = |cx: &mut TestAppContext| shell.read_with(cx, |s, _| s.route().clone());
    let adds = std::rc::Rc::new(std::cell::Cell::new(0));
    let seen = adds.clone();
    shell.update(cx, |s, _| {
        s.hooks.on_add_item = std::rc::Rc::new(move |_, _, _| seen.set(seen.get() + 1))
    });

    press(cx, "cmd-k");
    wait_until(cx, handle, |cx, h| shows(cx, h, "palette"));
    press(cx, "escape");
    wait_until(cx, handle, |cx, h| !shows(cx, h, "palette"));

    press(cx, "cmd-n");
    assert_eq!(adds.get(), 1, "cmd-n asks to add an item");

    press(cx, "alt-cmd-i");
    assert_eq!(route(cx), Route::Inbox);
    press(cx, "cmd-0");
    assert_eq!(route(cx), Route::AllWorkspaces);

    press(cx, "cmd-2");
    let active = shell.read_with(cx, |s, _| s.workspace());
    assert_eq!(
        active,
        Some(second.parse().expect("uuid")),
        "cmd-2 opens the second workspace"
    );
    press(cx, "cmd-1");
    let active = shell.read_with(cx, |s, _| s.workspace());
    assert_eq!(
        active,
        Some(first.parse().expect("uuid")),
        "cmd-1 opens the first workspace"
    );

    let windows = cx.update(|cx| cx.windows().len());
    press(cx, "shift-cmd-n");
    assert_eq!(
        cx.update(|cx| cx.windows().len()),
        windows + 1,
        "shift-cmd-n opens a second window"
    );
    let windows = windows + 1;
    press(cx, "cmd-,");
    assert_eq!(
        cx.update(|cx| cx.windows().len()),
        windows + 1,
        "cmd-, opens Preferences"
    );
}

#[gpui_kit::test]
fn offline_at_launch_stays_signed_in_and_offers_a_retry(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.store.set_for_test("stored");
    let closed = {
        let listener = std::net::TcpListener::bind("127.0.0.1:0").expect("bind");
        format!("http://{}", listener.local_addr().expect("address"))
    };
    let (handle, view, _) = rig.open(cx, &closed);

    wait_until(cx, handle, |cx, h| shows(cx, h, "account-error"));

    let account = view.read_with(cx, |v, _| v.account.clone());
    let Some(Account::Failed(error)) = account else {
        panic!("{account:?}")
    };
    assert_eq!(error.kind, ErrorKind::Network);
    assert_eq!(
        rig.store.peek().as_deref(),
        Some("stored"),
        "being offline keeps the token"
    );
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(copy::RETRY);
    })
    .expect("window");
}

const CODE: &str = "k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs";

/// The whole desktop chain with only the browser missing: the button asks the backend to start (a POST by the app),
/// the browser opens what the backend answered, the link the browser would send back is delivered to the root view,
/// the code is traded at the real endpoint path with the verifier of the challenge the start carried, and the
/// account scope loads.
#[gpui_kit::test]
fn a_github_sign_in_runs_from_the_button_through_the_callback_to_the_account(
    cx: &mut TestAppContext,
) {
    let rig = Rig::new();
    rig.mount(
        Mock::given(method("POST"))
            .and(path("/api/v1/auth/oauth/github/start"))
            .and(header("X-Notrelix-Client", "desktop"))
            .respond_with(ResponseTemplate::new(200).set_body_json(
                json!({ "authorizeUrl": "https://api.example.test/confirm/github", "flowId": "flow-app" }),
            )),
    );
    rig.mount(
        Mock::given(method("POST"))
            .and(path("/api/v1/auth/native/exchange"))
            .and(header("X-Notrelix-Client", "desktop"))
            .respond_with(
                ResponseTemplate::new(200).set_body_json(session_body("access-2", "refresh-2")),
            ),
    );
    rig.bootstrap_ok();
    let (handle, root, _) = rig.open(cx, &rig.server.uri());
    wait_until(cx, handle, |cx, h| shows(cx, h, "sign-in-github"));

    cx.update_window(handle, |_, window, cx| window.click("sign-in-github", cx))
        .expect("window");
    wait_until(cx, handle, |cx, _| cx.opened_url().is_some());
    assert_eq!(
        cx.opened_url().as_deref(),
        Some("https://api.example.test/confirm/github"),
        "the browser opens what the backend answered"
    );
    let start = rig.requests("/api/v1/auth/oauth/github/start");
    assert_eq!(start.len(), 1);
    assert_eq!(start[0]["returnUri"], "notrelix://auth/callback");
    let challenge = start[0]["codeChallenge"]
        .as_str()
        .expect("a challenge")
        .to_owned();

    cx.update_window(handle, |_, window, cx| {
        root.update(cx, |root, cx| {
            root.open_url(
                &format!("notrelix://auth/callback?code={CODE}&flow=flow-app"),
                window,
                cx,
            )
        })
    })
    .expect("window");
    wait_until(cx, handle, |cx, h| shows(cx, h, "shell"));

    let sent = rig.requests("/api/v1/auth/native/exchange");
    assert_eq!(sent.len(), 1);
    assert_eq!(sent[0]["code"], CODE);
    let verifier = sent[0]["codeVerifier"].as_str().expect("a verifier");
    assert_eq!(
        Pkce::from_verifier(verifier).challenge(),
        challenge,
        "the verifier belongs to the challenge the start carried"
    );
    assert_eq!(rig.store.peek().as_deref(), Some("refresh-2"));
}

/// A deep link is never an action by itself: with no flow started in this process nothing is sent anywhere.
#[gpui_kit::test]
fn a_link_with_no_flow_started_here_sends_nothing(cx: &mut TestAppContext) {
    let rig = Rig::new();
    let (handle, root, _) = rig.open(cx, &rig.server.uri());
    wait_until(cx, handle, |cx, h| shows(cx, h, "sign-in-email"));
    cx.update_window(handle, |_, window, cx| {
        root.update(cx, |root, cx| {
            root.open_url(&format!("notrelix://auth/callback?code={CODE}"), window, cx);
            root.open_url(
                "notrelix://auth/callback?error=identity.oauth.denied",
                window,
                cx,
            );
        })
    })
    .expect("window");
    cx.run_until_parked();
    assert!(rig.requests("/api/v1/auth/native/exchange").is_empty());
    assert!(shows(cx, handle, "sign-in-email"));
    assert!(
        !shows(cx, handle, "sign-in-error"),
        "no error is shown for a link nobody asked for"
    );
}

/// With a session already open the link is dropped, whatever it carries.
#[gpui_kit::test]
fn a_link_while_signed_in_does_nothing(cx: &mut TestAppContext) {
    let rig = Rig::new();
    rig.store.set_for_test("stored");
    rig.refresh_ok();
    rig.bootstrap_ok();
    let (handle, root, _) = rig.open(cx, &rig.server.uri());
    wait_until(cx, handle, |cx, h| shows(cx, h, "shell"));
    cx.update_window(handle, |_, window, cx| {
        root.update(cx, |root, cx| {
            root.open_url(&format!("notrelix://auth/callback?code={CODE}"), window, cx)
        })
    })
    .expect("window");
    cx.run_until_parked();
    assert!(rig.requests("/api/v1/auth/native/exchange").is_empty());
    assert!(shows(cx, handle, "shell"));
}
