//! The root view: Sign-In until a session exists, then the signed-in placeholder (the real shell is built next).
//! It owns the account scope the app works inside, and drops it the moment the session ends.
use crate::{
    catalog, copy,
    sign_in::{SignInBackend, SignInView, shell},
};
use gpui_kit::{
    AppContext, Context, Entity, FontWeight, InteractiveElement, IntoElement, ParentElement,
    Render, Role, StatefulInteractiveElement, Styled, Window, base::TestSupportExt, div,
    prelude::FluentBuilder, px,
};
use nx_api::{AccountScope, Api, ApiError, ErrorKind, SignedOutReason, Snapshot, Status};
use nx_ui::{Button, Theme};
use std::rc::Rc;

/// The placeholder lists this many workspaces; the shell that replaces it has its own rail.
const WORKSPACES_SHOWN: usize = 5;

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
    api: Api,
    screen: Screen,
    pub account: Option<Account>,
    generation: u64,
}

impl AppRoot {
    pub fn new(api: Api, window: &mut Window, cx: &mut Context<Self>) -> Self {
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
        let restoring = api.clone();
        cx.spawn(async move |_, _| restoring.restore().await)
            .detach();
        Self {
            api,
            screen: Screen::Launching,
            account: None,
            generation: 0,
        }
    }

    fn follow(&mut self, snapshot: Snapshot, window: &mut Window, cx: &mut Context<Self>) {
        match snapshot.status {
            Status::Restoring => {}
            Status::SignedOut => {
                // Signing out drops everything held for the person: the account scope with it.
                self.account = None;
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
                    self.load_account(cx);
                }
            }
        }
        cx.notify();
    }

    pub fn load_account(&mut self, cx: &mut Context<Self>) {
        self.account = Some(Account::Loading);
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
                    Ok(scope) => Account::Ready(scope),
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
                let view = cx.entity();
                let body = match &self.account {
                    Some(Account::Ready(scope)) => div()
                        .id("account-ready")
                        .role(Role::Group)
                        .aria_label(copy::greeting(&scope.user.name))
                        .test_support()
                        .flex()
                        .flex_col()
                        .gap(px(8.))
                        .child(
                            div()
                                .text_size(px(24.))
                                .line_height(px(32.))
                                .font_weight(FontWeight::BOLD)
                                .child(copy::greeting(&scope.user.name)),
                        )
                        .child(
                            div()
                                .text_color(t.muted())
                                .child(copy::workspace_count(scope.workspaces.len())),
                        )
                        .children(
                            scope
                                .workspaces
                                .iter()
                                .take(WORKSPACES_SHOWN)
                                .map(|w| div().child(w.name.clone())),
                        )
                        .when(scope.workspaces.len() > WORKSPACES_SHOWN, |d| {
                            d.child(div().text_color(t.muted()).child(copy::more_workspaces(
                                scope.workspaces.len() - WORKSPACES_SHOWN,
                            )))
                        })
                        .into_any_element(),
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
