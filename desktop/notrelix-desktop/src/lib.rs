//! The Notrelix desktop app: windows, menus and app lifecycle. Screens come from the feature crates and
//! components from `nx-ui`.
pub mod app;
#[rustfmt::skip]
pub mod catalog;
pub mod config;
pub mod copy;
pub mod fixtures;
pub mod gallery;
pub mod sign_in;
pub mod window_state;

use app::AppRoot;
use gpui_kit::{
    App, AppContext, Bounds, Context, Entity, Global, KeyBinding, Menu, MenuItem, TitlebarOptions,
    Window, WindowBounds, WindowOptions, actions, point, px, size,
};
use nx_api::{
    Api, Runtime,
    vault::{FileMarker, Vault},
};
use std::sync::Arc;
use window_state::{Display, WindowState};

actions!(notrelix, [Quit, CloseWindow, SignOut]);

/// The tokio runtime for all network work, shared by every window.
pub struct Bridge(pub Arc<Runtime>);

impl Global for Bridge {}

/// The root view, for actions that come from outside it (the app menu).
struct RootHandle(Entity<AppRoot>);

impl Global for RootHandle {}

const DEFAULT_SIZE: (f32, f32) = (1440., 900.);

/// Starts the app and blocks until it quits.
pub fn run() {
    let runtime = match Runtime::start() {
        Ok(runtime) => Arc::new(runtime),
        Err(error) => {
            eprintln!("notrelix: cannot start the network runtime: {error}");
            std::process::exit(1);
        }
    };
    // The system hands `notrelix://` links over on its own thread of control, without an app context: they queue
    // here and the window drains them.
    let (links, link_queue) = tokio::sync::mpsc::unbounded_channel::<String>();
    let app = gpui_kit::application().with_assets(nx_ui::NxAssets);
    app.on_open_urls(move |urls| {
        for url in urls {
            links.send(url).ok();
        }
    });
    app.run(move |cx| {
        nx_ui::init(cx);
        let marker = window_state::support_dir().map(|dir| dir.join("launched"));
        let api = Api::new(
            &config::api_url(),
            runtime.handle().clone(),
            Arc::new(Vault::keychain()),
            match marker {
                Some(path) => Arc::new(FileMarker(path)),
                None => Arc::new(nx_api::vault::AlwaysLaunched),
            },
        );
        let api = match api {
            Ok(api) => api,
            Err(error) => {
                eprintln!("notrelix: cannot start the HTTP client: {error}");
                std::process::exit(1);
            }
        };
        cx.set_global(Bridge(runtime));
        cx.bind_keys([
            KeyBinding::new("cmd-q", Quit, None),
            KeyBinding::new("cmd-w", CloseWindow, None),
        ]);
        cx.on_action(|_: &Quit, cx| cx.quit());
        cx.on_action(|_: &CloseWindow, cx| {
            if let Some(window) = cx.active_window() {
                window
                    .update(cx, |_, window, _| window.remove_window())
                    .ok();
            }
        });
        cx.on_action(|_: &SignOut, cx| {
            if let Some(root) = cx.try_global::<RootHandle>().map(|h| h.0.clone()) {
                root.update(cx, |root, cx| root.sign_out(cx));
            }
        });
        cx.set_menus(vec![Menu {
            name: "Notrelix".into(),
            items: vec![
                MenuItem::action(copy::MENU_SIGN_OUT, SignOut),
                MenuItem::separator(),
                MenuItem::action(copy::MENU_QUIT, Quit),
            ],
            disabled: false,
        }]);
        cx.on_window_closed(|cx, _| {
            if cx.windows().is_empty() {
                cx.quit();
            }
        })
        .detach();
        open_main_window(api, cx);
        cx.spawn(async move |cx| {
            let mut queue = link_queue;
            while let Some(url) = queue.recv().await {
                cx.update(|cx| deliver_link(&url, cx));
            }
        })
        .detach();
        cx.activate(true);
    });
}

/// Hands a `notrelix://` link to the root view. It acts only if the Sign-In screen is waiting for the browser.
fn deliver_link(url: &str, cx: &mut App) {
    let Some(root) = cx.try_global::<RootHandle>().map(|h| h.0.clone()) else {
        return;
    };
    let Some(window) = cx.windows().into_iter().next() else {
        return;
    };
    window
        .update(cx, |_, window, cx| {
            root.update(cx, |root, cx| root.open_url(url, window, cx))
        })
        .ok();
}

fn open_main_window(api: Api, cx: &mut App) {
    let displays: Vec<Display> = cx
        .displays()
        .iter()
        .map(|d| {
            let b = d.bounds();
            Display {
                x: b.origin.x.into(),
                y: b.origin.y.into(),
                width: b.size.width.into(),
                height: b.size.height.into(),
            }
        })
        .collect();
    let saved = window_state::support_dir()
        .and_then(|dir| window_state::load(&dir))
        .and_then(|state| window_state::fit(state, &displays));
    let window_bounds = match saved {
        Some(s) if s.maximized => WindowBounds::Maximized(Bounds {
            origin: point(px(s.x), px(s.y)),
            size: size(px(s.width), px(s.height)),
        }),
        Some(s) => WindowBounds::Windowed(Bounds {
            origin: point(px(s.x), px(s.y)),
            size: size(px(s.width), px(s.height)),
        }),
        None => WindowBounds::Windowed(Bounds::centered(
            None,
            size(px(DEFAULT_SIZE.0), px(DEFAULT_SIZE.1)),
            cx,
        )),
    };
    let options = WindowOptions {
        window_bounds: Some(window_bounds),
        window_min_size: Some(size(
            px(window_state::MIN_WIDTH),
            px(window_state::MIN_HEIGHT),
        )),
        // Native traffic lights over our own title area, at the position the boards draw them.
        titlebar: Some(TitlebarOptions {
            title: Some("Notrelix".into()),
            appears_transparent: true,
            traffic_light_position: Some(point(px(14.), px(19.))),
        }),
        ..Default::default()
    };
    if let Err(error) = gpui_kit::open_window(options, cx, |window, cx| {
        nx_ui::theme::follow_system(window, cx);
        let view = cx.new(|cx| AppRoot::new(api, window, cx));
        view.update(cx, |_, cx| remember_window(window, cx));
        cx.set_global(RootHandle(view.clone()));
        view
    }) {
        eprintln!("notrelix: cannot open the window: {error}");
        cx.quit();
    }
}

/// Writes the window state off the UI thread whenever the window moves or resizes.
fn remember_window(window: &mut Window, cx: &mut Context<AppRoot>) {
    let Some(dir) = window_state::support_dir() else {
        return;
    };
    cx.observe_window_bounds(window, move |_, window, cx| {
        let (bounds, maximized) = match window.window_bounds() {
            WindowBounds::Windowed(b) => (b, false),
            WindowBounds::Maximized(b) => (b, true),
            WindowBounds::Fullscreen(b) => (b, false),
        };
        let state = WindowState {
            x: bounds.origin.x.into(),
            y: bounds.origin.y.into(),
            width: bounds.size.width.into(),
            height: bounds.size.height.into(),
            maximized,
        };
        let dir = dir.clone();
        cx.background_executor()
            .spawn(async move {
                if let Err(error) = window_state::save(&dir, &state) {
                    eprintln!("notrelix: cannot save the window state: {error}");
                }
            })
            .detach();
    })
    .detach();
}
