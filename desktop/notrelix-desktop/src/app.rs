//! The root view: Sign-In until a session exists, then the shell. It owns the account scope the app works inside, and
//! drops it, with everything cached for the person, the moment the session ends.
use crate::{
    catalog, copy,
    deps::Deps,
    menus,
    shell::Shell,
    sign_in::{SignInBackend, SignInView, shell},
    window_state::{self, Display, Mode, Saved, WindowState},
};
use gpui_kit::{
    AnyWindowHandle, AppContext, Context, Entity, InteractiveElement, IntoElement, ParentElement,
    Render, Role, StatefulInteractiveElement, Styled, Window, WindowBounds, base::TestSupportExt,
    div, px, size,
};
use nx_api::{
    AccountScope, Api, ApiError, ErrorKind, SignedOutReason, Snapshot, Status, cache::QueryCache,
};
use nx_ui::{Button, Theme};
use std::rc::Rc;

/// What the app knows about the account, loaded by `GET /auth/bootstrap` after sign-in.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Account {
    Loading,
    Ready(AccountScope),
    Failed(ApiError),
}

enum Screen {
    /// The Keychain has not been read yet.
    Launching,
    SignIn(Entity<SignInView>),
    SignedIn,
}

pub struct AppRoot {
    handle: AnyWindowHandle,
    api: Api,
    deps: Deps,
    screen: Screen,
    pub account: Option<Account>,
    pub shell: Option<Entity<Shell>>,
    generation: u64,
    mode: Mode,
    windows: Saved,
}

impl AppRoot {
    pub fn new(api: Api, window: &mut Window, cx: &mut Context<Self>) -> Self {
        Self::with_deps(api, Deps::system(), window, cx)
    }

    pub fn with_deps(api: Api, deps: Deps, window: &mut Window, cx: &mut Context<Self>) -> Self {
        Self::build(api, deps, true, window, cx)
    }

    /// `primary` is the window that restores the session from the Keychain; a window opened later shares the session
    /// that is already running.
    pub fn build(
        api: Api,
        deps: Deps,
        primary: bool,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Self {
        let windows = deps
            .state_dir
            .as_deref()
            .map(window_state::load)
            .unwrap_or_default();
        // Coming back to the app refetches what went stale while it was in the background.
        cx.observe_window_activation(window, |this, window, cx| {
            if window.is_window_active() {
                // The window used last is the one the menu and the system-wide shortcuts act on.
                let me = cx.entity();
                cx.set_global(crate::RootHandle(me));
                this.sync_menus(cx);
                QueryCache::refetch_on_focus(cx);
            }
        })
        .detach();
        let mut changes = api.session().subscribe();
        cx.spawn_in(window, async move |this, cx| {
            // The session is the source of truth: every screen change below follows its snapshot.
            loop {
                let snapshot = changes.borrow_and_update().clone();
                if this
                    .update_in(cx, |this, window, cx| this.follow(snapshot, window, cx))
                    .is_err()
                    || changes.changed().await.is_err()
                {
                    break;
                }
            }
        })
        .detach();
        if primary {
            let restoring = api.clone();
            cx.spawn(async move |_, _| restoring.restore().await)
                .detach();
        }
        Self {
            handle: window.window_handle(),
            api,
            deps,
            screen: Screen::Launching,
            account: None,
            shell: None,
            generation: 0,
            mode: windows.last,
            windows,
        }
    }

    /// The window this root fills.
    pub fn window_handle(&self) -> AnyWindowHandle {
        self.handle
    }

    /// What the menu bar shows follows the window that is in use: its workspaces, or nothing before sign-in.
    fn sync_menus(&self, cx: &mut Context<Self>) {
        match &self.shell {
            Some(shell) => shell.update(cx, |shell, cx| shell.sync_menus(cx)),
            None => menus::update(cx, |m| *m = menus::MenuState::default()),
        }
    }

    pub fn mode(&self) -> Mode {
        self.mode
    }

    /// The saved window state: the size and place of each mode and the mode the app quit in.
    pub fn saved_window(&self) -> Saved {
        self.windows
    }

    /// Cmd+K and the header's search field.
    pub fn open_search(&mut self, cx: &mut Context<Self>) {
        if let Some(shell) = self.shell.clone() {
            shell.update(cx, |shell, cx| shell.open_search(cx));
        }
    }

    /// Resizes the window to what `mode` is drawn for. The window only resizes from its top-left corner, so a size
    /// that would end beyond the display is shrunk to fit; a maximized or full-screen window is left alone.
    fn enter_mode(&mut self, mode: Mode, window: &mut Window, cx: &mut Context<Self>) {
        if self.mode == mode {
            return;
        }
        self.mode = mode;
        self.windows.last = mode;
        if !matches!(window.window_bounds(), WindowBounds::Windowed(_)) {
            return;
        }
        let origin = window.bounds().origin;
        let displays = displays(cx);
        let (width, height) = window_state::size_for(
            mode,
            self.windows.get(mode),
            (origin.x.into(), origin.y.into()),
            &displays,
        );
        window.resize(size(px(width), px(height)));
    }

    /// Writes the window state off the UI thread whenever the window moves or resizes.
    pub fn remember_window(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let Some(dir) = self.deps.state_dir.clone() else {
            return;
        };
        cx.observe_window_bounds(window, move |this, window, cx| {
            let (bounds, maximized) = match window.window_bounds() {
                WindowBounds::Windowed(b) => (b, false),
                WindowBounds::Maximized(b) => (b, true),
                WindowBounds::Fullscreen(b) => (b, false),
            };
            this.windows.set(
                this.mode,
                WindowState {
                    x: bounds.origin.x.into(),
                    y: bounds.origin.y.into(),
                    width: bounds.size.width.into(),
                    height: bounds.size.height.into(),
                    maximized,
                },
            );
            let (saved, dir) = (this.windows, dir.clone());
            cx.background_executor()
                .spawn(async move {
                    if let Err(error) = window_state::save(&dir, &saved) {
                        eprintln!("notrelix: cannot save the window state: {error}");
                    }
                })
                .detach();
        })
        .detach();
    }

    fn follow(&mut self, snapshot: Snapshot, window: &mut Window, cx: &mut Context<Self>) {
        match snapshot.status {
            Status::Restoring => {}
            Status::SignedOut => {
                // Signing out drops everything held for the person: the account scope and the cache with it.
                self.account = None;
                self.shell = None;
                menus::update(cx, |m| *m = menus::MenuState::default());
                QueryCache::clear(cx);
                self.enter_mode(Mode::SignIn, window, cx);
                let already_there = matches!(self.screen, Screen::SignIn(_));
                if !already_there || snapshot.reason == Some(SignedOutReason::Expired) {
                    let notice = (snapshot.reason == Some(SignedOutReason::Expired))
                        .then_some(catalog::EMAIL_SESSION_ENDED);
                    let backend: Rc<dyn SignInBackend> = Rc::new(self.api.clone());
                    let view = cx.new(|cx| SignInView::new(backend, notice, window, cx));
                    self.screen = Screen::SignIn(view);
                }
            }
            Status::SignedIn => {
                let fresh = !matches!(self.screen, Screen::SignedIn)
                    || snapshot.generation != self.generation;
                self.screen = Screen::SignedIn;
                if fresh {
                    self.generation = snapshot.generation;
                    self.shell = None;
                    QueryCache::clear(cx);
                    self.enter_mode(Mode::Shell, window, cx);
                    self.load_account(cx);
                }
            }
        }
        cx.notify();
    }

    pub fn load_account(&mut self, cx: &mut Context<Self>) {
        self.account = Some(Account::Loading);
        self.shell = None;
        let api = self.api.clone();
        let generation = self.generation;
        cx.spawn(async move |this, cx| {
            let result = api.bootstrap().await;
            this.update(cx, |this, cx| {
                // An answer for a session that has since ended or been replaced is dropped.
                if this.generation != generation || !matches!(this.screen, Screen::SignedIn) {
                    return;
                }
                this.account = Some(match result {
                    Ok(scope) => {
                        let (api, deps) = (this.api.clone(), this.deps.clone());
                        let shell_scope = scope.clone();
                        this.shell = Some(cx.new(|cx| Shell::new(api, shell_scope, deps, cx)));
                        Account::Ready(scope)
                    }
                    Err(error) => Account::Failed(error),
                });
                cx.notify();
            })
            .ok();
        })
        .detach();
    }

    /// The Sign-In screen, while it is the one showing.
    pub fn sign_in_view(&self) -> Option<Entity<SignInView>> {
        match &self.screen {
            Screen::SignIn(view) => Some(view.clone()),
            _ => None,
        }
    }

    /// A `notrelix://` link arrived. Only the Sign-In screen waiting for the browser acts on it; with any other
    /// screen showing, the link is dropped.
    pub fn open_url(&mut self, url: &str, window: &mut Window, cx: &mut Context<Self>) {
        if let Some(view) = self.sign_in_view() {
            view.update(cx, |view, cx| view.open_url(url, window, cx));
        }
    }

    /// "Đăng xuất" in the app menu.
    pub fn sign_out(&mut self, cx: &mut Context<Self>) {
        let api = self.api.clone();
        cx.spawn(async move |_, _| api.sign_out().await).detach();
    }
}

fn failed_line(error: &ApiError) -> &'static str {
    match error.kind {
        ErrorKind::Network => catalog::EMAIL_UNREACHABLE,
        _ => copy::SERVER,
    }
}

impl Render for AppRoot {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        match &self.screen {
            Screen::Launching => shell(t, None).into_any_element(),
            Screen::SignIn(view) => view.clone().into_any_element(),
            Screen::SignedIn => {
                if let Some(shell) = &self.shell {
                    return shell.clone().into_any_element();
                }
                let view = cx.entity();
                let body = match &self.account {
                    Some(Account::Failed(error)) => div()
                        .id("account-failed")
                        .flex()
                        .flex_col()
                        .items_start()
                        .gap(px(12.))
                        .child(
                            div()
                                .id("account-error")
                                .role(Role::Alert)
                                .aria_label(failed_line(error))
                                .text_color(t.danger())
                                .child(failed_line(error))
                                .test_support(),
                        )
                        .child(
                            Button::new("account-retry", copy::RETRY)
                                .primary()
                                .on_click(move |_, _, cx| {
                                    view.update(cx, |this, cx| this.load_account(cx))
                                }),
                        )
                        .into_any_element(),
                    _ => div()
                        .id("account-loading")
                        .role(Role::Status)
                        .aria_label(copy::LOADING_ACCOUNT)
                        .test_support()
                        .text_color(t.muted())
                        .child(copy::LOADING_ACCOUNT)
                        .into_any_element(),
                };
                div()
                    .size_full()
                    .flex()
                    .items_center()
                    .justify_center()
                    .bg(t.surface())
                    .text_color(t.text())
                    .font_family(nx_ui::FONT_SANS)
                    .text_size(px(14.))
                    .line_height(px(22.))
                    .child(div().w(px(420.)).child(body))
                    .into_any_element()
            }
        }
    }
}

/// The connected displays, logical pixels.
pub fn displays(cx: &gpui_kit::App) -> Vec<Display> {
    cx.displays()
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
        .collect()
}
