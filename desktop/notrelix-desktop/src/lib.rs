//! The Notrelix desktop app: windows, menus and app lifecycle. Screens come from the feature crates and
//! components from `nx-ui`.
pub mod app;
pub mod board;
#[rustfmt::skip]
pub mod board_catalog;
#[rustfmt::skip]
pub mod catalog;
pub mod chat;
#[rustfmt::skip]
pub mod chat_catalog;
pub mod chat_state;
pub mod config;
pub mod copy;
pub mod deps;
pub mod fixtures;
pub mod format;
pub mod gallery;
pub mod home;
pub mod hotkeys;
pub mod inbox;
pub mod item_popup;
#[rustfmt::skip]
pub mod inbox_catalog;
#[rustfmt::skip]
pub mod home_catalog;
pub mod menus;
pub mod palette;
pub mod preferences;
pub mod queries;
pub mod quick_add;
pub mod realtime;
pub mod route;
pub mod search;
pub mod shell;
pub mod shell_state;
pub mod shortcuts;
pub mod sidebar_tree;
pub mod sign_in;
pub mod window_state;

use app::AppRoot;
use gpui_kit::{
    Action, App, AppContext, Bounds, Context, Entity, Global, KeyBinding, TitlebarOptions, Window,
    WindowBounds, WindowOptions, actions, point, px, size,
};
use nx_api::{
    Api, Runtime,
    vault::{FileMarker, Vault},
};
use shell::Shell;
use shortcuts::Slot;
use std::sync::Arc;

actions!(
    notrelix,
    [
        Quit,
        CloseWindow,
        SignOut,
        /// Cmd+K: the Command Palette's way in.
        OpenSearch,
        ListUp,
        ListDown,
        ListOpen,
        /// Cmd+N: Quick-Add.
        NewItem,
        NewBoard,
        NewWindow,
        AllWorkspaces,
        AddWorkspace,
        ImportData,
        ExportCsv,
        GoInbox,
        OpenPreferences,
        ShowShortcuts,
        HideApp,
        MinimizeWindow,
        ToggleZoom,
        OpenWeb
    ]
);

/// Cmd+1 to Cmd+9: the workspace at that place in the rail (the menu's order).
#[derive(Clone, Debug, PartialEq, Action)]
#[action(namespace = notrelix, no_json)]
pub struct SwitchWorkspace(pub usize);

/// The key bindings of the app: the standard macOS ones, Cmd+K, Cmd+N and the arrows of a list. A shortcut written
/// here is shown by its menu item (GPUI reads the menu's shortcut from this keymap) and listed in
/// [`shortcuts::app_shortcuts`], which a system-wide shortcut is checked against.
pub fn bind_keys(cx: &mut App) {
    let mut keys = vec![
        KeyBinding::new("cmd-q", Quit, None),
        KeyBinding::new("cmd-w", CloseWindow, None),
        KeyBinding::new("cmd-k", OpenSearch, None),
        KeyBinding::new("cmd-n", NewItem, None),
        KeyBinding::new("shift-cmd-n", NewWindow, None),
        KeyBinding::new("shift-cmd-b", NewBoard, None),
        KeyBinding::new("alt-cmd-i", GoInbox, None),
        KeyBinding::new("cmd-,", OpenPreferences, None),
        KeyBinding::new("cmd-h", HideApp, None),
        KeyBinding::new("cmd-m", MinimizeWindow, None),
        KeyBinding::new("cmd-0", AllWorkspaces, None),
        KeyBinding::new("up", ListUp, Some("TodayList")),
        KeyBinding::new("down", ListDown, Some("TodayList")),
        KeyBinding::new("enter", ListOpen, Some("TodayList")),
    ];
    for (index, key) in [
        "cmd-1", "cmd-2", "cmd-3", "cmd-4", "cmd-5", "cmd-6", "cmd-7", "cmd-8", "cmd-9",
    ]
    .into_iter()
    .enumerate()
    {
        keys.push(KeyBinding::new(key, SwitchWorkspace(index), None));
    }
    cx.bind_keys(keys);
}

/// The tokio runtime for all network work, shared by every window.
pub struct Bridge(pub Arc<Runtime>);

impl Global for Bridge {}

/// The signed-in handle, for windows opened after the first.
pub struct ApiHandle(pub Api);

impl Global for ApiHandle {}

/// The root view of the window the person used last, for actions that come from outside any view (the app menu, a
/// system-wide shortcut).
pub struct RootHandle(pub Entity<AppRoot>);

impl Global for RootHandle {}

/// Runs `f` on the root of the window used last.
fn with_root(cx: &mut App, f: impl FnOnce(&mut AppRoot, &mut Context<AppRoot>)) {
    if let Some(root) = cx.try_global::<RootHandle>().map(|h| h.0.clone()) {
        root.update(cx, f);
    }
}

/// Runs `f` on the shell of the window used last; nothing happens while it shows Sign-In.
fn with_shell(cx: &mut App, f: impl FnOnce(&mut Shell, &mut Context<Shell>)) {
    let shell = cx
        .try_global::<RootHandle>()
        .and_then(|h| h.0.read(cx).shell.clone());
    if let Some(shell) = shell {
        shell.update(cx, f);
    }
}

fn state_dir() -> Option<std::path::PathBuf> {
    window_state::support_dir()
}

/// Connects every action of the menus and shortcuts to what it does. Called once, from [`run`] (tests call it too).
pub fn register_actions(cx: &mut App) {
    cx.on_action(|_: &Quit, cx| cx.quit());
    cx.on_action(|_: &OpenSearch, cx| with_root(cx, |root, cx| root.open_search(cx)));
    cx.on_action(|_: &NewItem, cx| with_shell(cx, |shell, cx| shell.add_item(cx)));
    cx.on_action(|_: &NewBoard, cx| {
        with_shell(cx, |shell, cx| shell.open_page(Route::Home, cx));
    });
    cx.on_action(|_: &ImportData, cx| {
        with_shell(cx, |shell, cx| shell.open_page(Route::Home, cx));
    });
    cx.on_action(|_: &AddWorkspace, cx| {
        with_shell(cx, |shell, cx| shell.open_account_workspaces(cx));
    });
    cx.on_action(|_: &OpenWeb, cx| with_shell(cx, |shell, cx| shell.open_on_web(cx)));
    cx.on_action(|_: &AllWorkspaces, cx| {
        with_shell(cx, |shell, cx| shell.go(route::Route::AllWorkspaces, cx));
    });
    cx.on_action(|_: &GoInbox, cx| {
        with_shell(cx, |shell, cx| shell.go(route::Route::Inbox, cx));
    });
    cx.on_action(|action: &SwitchWorkspace, cx| {
        let id = cx
            .try_global::<menus::MenuState>()
            .and_then(|m| m.workspaces.get(action.0).map(|(id, _)| *id));
        if let Some(id) = id {
            with_shell(cx, |shell, cx| shell.switch_workspace(id, cx));
        }
    });
    cx.on_action(|_: &NewWindow, cx| open_extra_window(cx));
    cx.on_action(|_: &OpenPreferences, cx| {
        preferences::open(preferences::Pane::General, state_dir(), cx)
    });
    cx.on_action(|_: &ShowShortcuts, cx| {
        preferences::open(preferences::Pane::Shortcuts, state_dir(), cx)
    });
    cx.on_action(|_: &HideApp, cx| cx.hide());
    cx.on_action(|_: &MinimizeWindow, cx| on_active_window(cx, |w| w.minimize_window()));
    cx.on_action(|_: &ToggleZoom, cx| on_active_window(cx, |w| w.zoom_window()));
    cx.on_action(|_: &CloseWindow, cx| on_active_window(cx, |w| w.remove_window()));
    cx.on_action(|_: &SignOut, cx| with_root(cx, |root, cx| root.sign_out(cx)));
}

use route::Route;

/// Runs `f` on the window in front. An action handler runs inside the update of the window the action came from, which
/// cannot be updated again until it ends, so the work waits for the end of the current update.
fn on_active_window(cx: &mut App, f: impl FnOnce(&mut Window) + 'static) {
    if let Some(handle) = cx.active_window() {
        cx.defer(move |cx| {
            handle.update(cx, |_, window, _| f(window)).ok();
        });
    }
}

/// A press of a system-wide shortcut, from any app.
fn on_hotkey(id: u32, cx: &mut App) {
    match hotkeys::slot_of(cx, id) {
        Some(Slot::QuickAdd) => quick_add_from_anywhere(cx),
        Some(Slot::OpenApp) => bring_forward(cx),
        None => {}
    }
}

/// Opens Quick-Add over whatever is in front. The main window is not raised: the person is in another app. Before
/// sign-in there is no workspace to add to, so the sign-in window comes forward instead.
fn quick_add_from_anywhere(cx: &mut App) {
    let has_shell = cx
        .try_global::<RootHandle>()
        .is_some_and(|h| h.0.read(cx).shell.is_some());
    if has_shell {
        with_shell(cx, |shell, cx| shell.add_item(cx));
    } else {
        bring_forward(cx);
    }
}

fn bring_forward(cx: &mut App) {
    cx.activate(true);
    let window = cx
        .try_global::<RootHandle>()
        .map(|h| h.0.read(cx).window_handle());
    if let Some(window) = window {
        window
            .update(cx, |_, window, _| window.activate_window())
            .ok();
    }
}

/// Starts the app and blocks until it quits.
pub fn run() {
    run_with(Vault::keychain());
}

/// [`run`] with another place for the refresh token: the live example keeps it in a file, where the Keychain would ask
/// the person.
pub fn run_with(vault: Vault) {
    let vault = Arc::new(vault);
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
    // Presses of a system-wide shortcut arrive the same way.
    let (presses, press_queue) = tokio::sync::mpsc::unbounded_channel::<u32>();
    let app = gpui_kit::application().with_assets(nx_ui::NxAssets);
    app.on_open_urls(move |urls| {
        for url in urls {
            links.send(url).ok();
        }
    });
    app.run(move |cx| {
        nx_ui::init(cx);
        nx_api::cache::QueryCache::install(cx);
        let marker = window_state::support_dir().map(|dir| dir.join("launched"));
        let api = Api::new(
            &config::api_url(),
            runtime.handle().clone(),
            vault,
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
        cx.set_global(ApiHandle(api.clone()));
        bind_keys(cx);
        register_actions(cx);
        menus::update(cx, |_| {});
        let saved = state_dir()
            .map(|dir| shortcuts::load(&dir))
            .unwrap_or_default();
        hotkeys::start(&saved, cx);
        nx_native::hotkey::on_press(move |id| {
            presses.send(id).ok();
        });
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
        cx.spawn(async move |cx| {
            let mut queue = press_queue;
            while let Some(id) = queue.recv().await {
                cx.update(|cx| on_hotkey(id, cx));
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
    let window = root.read(cx).window_handle();
    window
        .update(cx, |_, window, cx| {
            root.update(cx, |root, cx| root.open_url(url, window, cx))
        })
        .ok();
}

/// "Mở cửa sổ mới": another window on the same session, a little below and right of the one in use.
fn open_extra_window(cx: &mut App) {
    let Some(api) = cx.try_global::<ApiHandle>().map(|h| h.0.clone()) else {
        return;
    };
    let current = cx
        .active_window()
        .and_then(|w| w.update(cx, |_, window, _| window.bounds()).ok());
    let bounds = match current {
        Some(b) => Bounds {
            origin: point(b.origin.x + px(26.), b.origin.y + px(26.)),
            size: b.size,
        },
        None => {
            let (width, height) = window_state::Mode::Shell.default_size();
            Bounds::centered(None, size(px(width), px(height)), cx)
        }
    };
    open_window_at(api, WindowBounds::Windowed(bounds), false, cx);
}

fn open_main_window(api: Api, cx: &mut App) {
    let displays = app::displays(cx);
    let saved = window_state::support_dir()
        .map(|dir| window_state::load(&dir))
        .unwrap_or_default();
    // The window opens as the mode the app quit in; the session then decides, and the root resizes if it differs.
    let mode = saved.last;
    let restored = saved
        .get(mode)
        .and_then(|state| window_state::fit(state, &displays));
    let window_bounds = match restored {
        Some(s) if s.maximized => WindowBounds::Maximized(Bounds {
            origin: point(px(s.x), px(s.y)),
            size: size(px(s.width), px(s.height)),
        }),
        Some(s) => WindowBounds::Windowed(Bounds {
            origin: point(px(s.x), px(s.y)),
            size: size(px(s.width), px(s.height)),
        }),
        None => {
            let (width, height) = mode.default_size();
            WindowBounds::Windowed(Bounds::centered(None, size(px(width), px(height)), cx))
        }
    };
    open_window_at(api, window_bounds, true, cx);
}

/// Opens a root window. Only the first (`primary`) restores the session and remembers its place; the others share the
/// session that is already running.
fn open_window_at(api: Api, window_bounds: WindowBounds, primary: bool, cx: &mut App) {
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
    if let Err(error) = gpui_kit::open_window(options, cx, move |window, cx| {
        nx_ui::theme::follow_system(window, cx);
        let view = cx.new(|cx| AppRoot::build(api, deps::Deps::system(), primary, window, cx));
        if primary {
            view.update(cx, |root, cx| root.remember_window(window, cx));
        }
        cx.set_global(RootHandle(view.clone()));
        view
    }) {
        eprintln!("notrelix: cannot open the window: {error}");
        if primary {
            cx.quit();
        }
    }
}
