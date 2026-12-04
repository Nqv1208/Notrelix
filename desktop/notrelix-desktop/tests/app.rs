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
};
use nx_api::{
    Api, ErrorKind, Runtime,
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
                move |window, cx| cx.new(|cx| AppRoot::new(api, window, cx)),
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

    wait_until(cx, handle, |cx, h| shows(cx, h, "account-ready"));

    let account = view.read_with(cx, |v, _| v.account.clone());
    let Some(Account::Ready(scope)) = account else {
        panic!("{account:?}")
    };
    assert_eq!(scope.user.name, "demo");
    assert_eq!(scope.workspaces[0].name, "Minh An Group");
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(&copy::greeting("demo"));
    })
    .expect("window");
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
    wait_until(cx, handle, |cx, h| shows(cx, h, "account-ready"));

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
