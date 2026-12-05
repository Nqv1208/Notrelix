//! Item-Popup: one item over the board, with its fields and its comments. The title, the description, the status, the
//! people in charge and the due date are edited in place; a comment is added from the composer.
//!
//! Every write names the version the item was read at, and one write is in flight at a time (the next waits for the
//! item to be read again, so it never names a stale version of its own making). A write is optimistic: the item and
//! its card on the board change at once, and a refused write puts both back. A stale version (someone else changed
//! the item first) shows the conflict banner and reads the item and the board again.
use crate::{board_catalog as pop_copy, copy, deps::Deps, format, home_catalog as cat, queries};
use chrono::{DateTime, Utc};
use gpui_kit::{
    AnyElement, App, AppContext, BoxShadow, ClickEvent, Context, Entity, EventEmitter, FocusHandle,
    FontWeight, InteractiveElement, IntoElement, ParentElement, Render, Role, SharedString,
    StatefulInteractiveElement, Styled, Subscription, WeakEntity, Window,
    base::TestSupportExt,
    component::input::{Escape, Input, InputEvent, InputState, Textarea, TextareaState},
    div, point,
    prelude::FluentBuilder,
    px,
};
use nx_api::{
    Api, ApiError, ErrorKind,
    board::{Board, Comment, Edit, Item, Person},
    cache::{Phase, Query, QueryCache},
    home::Bucket,
    keys,
};
use nx_ui::{Avatar, Button, Dismiss, Modal, PopoverShell, Skeleton, StatusTone, Theme, icon};
use std::pin::Pin;
use uuid::Uuid;

/// What the popup asks of the shell.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum PopupEvent {
    Close,
    /// Another item of the same lane (the arrows).
    Open(Uuid),
    /// The item on the web.
    OpenWeb,
}

/// A change to the item.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Op {
    Title(String),
    Description(String),
    Due(Option<DateTime<Utc>>),
    Status(Uuid),
    Assign(Uuid, bool),
    Complete,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Editing {
    Title,
    Description,
    Due,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Menu {
    Status,
    Assignee,
}

/// What the popup says after something went wrong.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Notice {
    /// Someone else changed the item first; it and the board were read again.
    Conflict,
    SaveFailed,
    CommentFailed,
}

pub struct Args {
    pub api: Api,
    pub workspace: Uuid,
    pub account: Option<Uuid>,
    pub board: Uuid,
    pub item: Uuid,
    /// The cards of the item's lane, in order: the arrows go to the one before and the one after.
    pub siblings: Vec<Uuid>,
    pub space_name: Option<String>,
    pub me: Person,
    pub deps: Deps,
}

pub struct ItemPopup {
    api: Api,
    deps: Deps,
    workspace: Uuid,
    account: Option<Uuid>,
    board_id: Uuid,
    item_id: Uuid,
    siblings: Vec<Uuid>,
    space_name: Option<String>,
    me: Person,
    item: Query<Item>,
    comments: Query<Vec<Comment>>,
    board: Query<Board>,
    focus: FocusHandle,
    title: Entity<InputState>,
    description: Entity<TextareaState>,
    due: Entity<InputState>,
    composer: Entity<InputState>,
    editing: Option<Editing>,
    menu: Option<Menu>,
    due_invalid: bool,
    busy: bool,
    queued: Option<Op>,
    notice: Option<Notice>,
    _subscriptions: Vec<Subscription>,
}

impl EventEmitter<PopupEvent> for ItemPopup {}

fn tone(bucket: Bucket) -> StatusTone {
    match bucket {
        Bucket::Todo => StatusTone::Todo,
        Bucket::Doing => StatusTone::Doing,
        Bucket::Review => StatusTone::Review,
        Bucket::Done => StatusTone::Done,
    }
}

impl ItemPopup {
    pub fn new(args: Args, window: &mut Window, cx: &mut Context<Self>) -> Self {
        let Args {
            api,
            workspace,
            account,
            board,
            item,
            siblings,
            space_name,
            me,
            deps,
        } = args;
        let item_q = queries::item(cx, &api, workspace, item);
        let comments = queries::item_comments(cx, &api, workspace, item);
        let board_q = queries::board_full(cx, &api, workspace, board);
        let title = cx.new(|cx| InputState::new(window, cx).placeholder(copy::POPUP_TITLE_LABEL));
        let description = cx.new(|cx| {
            TextareaState::new(window, cx)
                .auto_grow(3, 10)
                .placeholder(pop_copy::SECTIONS_DESCRIPTION_PLACEHOLDER)
        });
        let due = cx
            .new(|cx| InputState::new(window, cx).placeholder(pop_copy::PICKERS_DATES_PLACEHOLDER));
        let composer = cx.new(|cx| {
            InputState::new(window, cx).placeholder(pop_copy::RELATED_COMMENTS_COMPOSER_PLACEHOLDER)
        });
        let mut subscriptions =
            vec![
                cx.observe(&item_q.entity, |this, _, cx| {
                    this.flush(cx);
                    cx.notify();
                }),
                cx.observe(&comments.entity, |_, _, cx| cx.notify()),
                cx.observe(&board_q.entity, |_, _, cx| cx.notify()),
                cx.subscribe_in(&title, window, |this, _, event: &InputEvent, window, cx| {
                    match event {
                        InputEvent::PressEnter { .. } => this.commit_title(window, cx),
                        InputEvent::Blur => this.commit_title(window, cx),
                        _ => {}
                    }
                }),
                cx.subscribe_in(
                    &due,
                    window,
                    |this, _, event: &InputEvent, window, cx| match event {
                        InputEvent::PressEnter { .. } => this.commit_due(window, cx),
                        InputEvent::Change => {
                            this.due_invalid = false;
                            cx.notify();
                        }
                        _ => {}
                    },
                ),
                cx.subscribe_in(
                    &composer,
                    window,
                    |this, _, event: &InputEvent, window, cx| {
                        if let InputEvent::PressEnter { .. } = event {
                            this.send_comment(window, cx);
                        }
                    },
                ),
            ];
        subscriptions.shrink_to_fit();
        let focus = cx.focus_handle();
        focus.focus(window, cx);
        Self {
            api,
            deps,
            workspace,
            account,
            board_id: board,
            item_id: item,
            siblings,
            space_name,
            me,
            item: item_q,
            comments,
            board: board_q,
            focus,
            title,
            description,
            due,
            composer,
            editing: None,
            menu: None,
            due_invalid: false,
            busy: false,
            queued: None,
            notice: None,
            _subscriptions: subscriptions,
        }
    }

    /// The title the popup shows now.
    pub fn item_title(&self, cx: &App) -> Option<String> {
        self.data(cx).map(|i| i.title.clone())
    }

    pub fn item_id(&self) -> Uuid {
        self.item_id
    }

    pub fn board_id(&self) -> Uuid {
        self.board_id
    }

    /// Shows `notice` as if a write had just failed (the screenshot harness).
    pub fn show_notice(&mut self, notice: Notice, cx: &mut Context<Self>) {
        self.notice = Some(notice);
        cx.notify();
    }

    pub fn notice(&self) -> Option<&Notice> {
        self.notice.as_ref()
    }

    pub fn editing(&self) -> Option<Editing> {
        self.editing
    }

    pub fn menu(&self) -> Option<Menu> {
        self.menu
    }

    pub fn focus_handle(&self) -> &FocusHandle {
        &self.focus
    }

    fn data<'a>(&self, cx: &'a App) -> Option<&'a Item> {
        match self.item.read(cx).phase() {
            Phase::Ready { data, .. } => Some(data),
            _ => None,
        }
    }

    fn board_data<'a>(&self, cx: &'a App) -> Option<&'a Board> {
        match self.board.read(cx).phase() {
            Phase::Ready { data, .. } => Some(data),
            _ => None,
        }
    }

    // ─── Closing and Esc ────────────────────────────────────────────────────────────────────────────────────

    /// Esc: closes the open menu, else leaves the field being edited, else closes the popup.
    pub fn dismiss(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        if self.menu.take().is_some() {
            self.focus.focus(window, cx);
        } else if self.editing.take().is_some() {
            self.due_invalid = false;
            self.focus.focus(window, cx);
        } else {
            cx.emit(PopupEvent::Close);
        }
        cx.notify();
    }

    // ─── Editing ────────────────────────────────────────────────────────────────────────────────────────────

    pub fn begin_edit(&mut self, what: Editing, window: &mut Window, cx: &mut Context<Self>) {
        let Some(item) = self.data(cx).cloned() else {
            return;
        };
        self.menu = None;
        self.editing = Some(what);
        match what {
            Editing::Title => {
                self.title.update(cx, |i, cx| {
                    i.set_value(item.title.clone(), window, cx);
                    i.focus(window, cx);
                });
            }
            Editing::Description => {
                self.description.update(cx, |i, cx| {
                    i.set_value(item.description.clone(), window, cx);
                    i.focus(window, cx);
                });
            }
            Editing::Due => {
                let text = item
                    .due
                    .map(|d| format::full_date(d, self.deps.offset))
                    .unwrap_or_default();
                self.due.update(cx, |i, cx| {
                    i.set_value(text, window, cx);
                    i.focus(window, cx);
                });
            }
        }
        cx.notify();
    }

    pub fn commit_title(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        if self.editing != Some(Editing::Title) {
            return;
        }
        self.editing = None;
        let text = self.title.read(cx).value().trim().to_owned();
        let changed = self.data(cx).is_some_and(|i| i.title != text);
        if !text.is_empty() && changed {
            self.write(Op::Title(text), cx);
        }
        self.focus.focus(window, cx);
        cx.notify();
    }

    pub fn save_description(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        if self.editing != Some(Editing::Description) {
            return;
        }
        self.editing = None;
        let text = self.description.read(cx).value().trim_end().to_owned();
        if self.data(cx).is_some_and(|i| i.description != text) {
            self.write(Op::Description(text), cx);
        }
        self.focus.focus(window, cx);
        cx.notify();
    }

    pub fn cancel_edit(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        self.editing = None;
        self.due_invalid = false;
        self.focus.focus(window, cx);
        cx.notify();
    }

    /// Saves the day typed as "dd/mm/yyyy"; empty clears it.
    pub fn commit_due(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        if self.editing != Some(Editing::Due) {
            return;
        }
        let text = self.due.read(cx).value().trim().to_owned();
        let due = if text.is_empty() {
            None
        } else {
            match format::parse_day(&text, self.deps.now(), self.deps.offset) {
                Some(day) => Some(day),
                None => {
                    self.due_invalid = true;
                    cx.notify();
                    return;
                }
            }
        };
        self.editing = None;
        self.write(Op::Due(due), cx);
        self.focus.focus(window, cx);
        cx.notify();
    }

    pub fn clear_due(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        self.editing = None;
        self.write(Op::Due(None), cx);
        self.focus.focus(window, cx);
        cx.notify();
    }

    pub fn set_status(&mut self, status: Uuid, window: &mut Window, cx: &mut Context<Self>) {
        self.menu = None;
        if self.data(cx).is_some_and(|i| i.status != Some(status)) {
            self.write(Op::Status(status), cx);
        }
        self.focus.focus(window, cx);
        cx.notify();
    }

    pub fn toggle_assignee(&mut self, user: Uuid, window: &mut Window, cx: &mut Context<Self>) {
        self.menu = None;
        let assigned = self
            .data(cx)
            .is_some_and(|i| i.assignees.iter().any(|p| p.id == Some(user)));
        self.write(Op::Assign(user, !assigned), cx);
        self.focus.focus(window, cx);
        cx.notify();
    }

    pub fn complete(&mut self, cx: &mut Context<Self>) {
        if self.data(cx).is_some_and(|i| !i.completed) {
            self.write(Op::Complete, cx);
        }
    }

    pub fn open_menu(&mut self, menu: Menu, cx: &mut Context<Self>) {
        self.editing = None;
        self.menu = if self.menu == Some(menu) {
            None
        } else {
            Some(menu)
        };
        cx.notify();
    }

    // ─── Writing ────────────────────────────────────────────────────────────────────────────────────────────

    /// Runs `op` now, or after the write in flight and the read that follows it.
    pub fn write(&mut self, op: Op, cx: &mut Context<Self>) {
        if self.busy || self.item.read(cx).fetching {
            self.queued = Some(op);
            return;
        }
        let Some(item) = self.data(cx).cloned() else {
            return;
        };
        let Some(board) = self.board_data(cx).cloned() else {
            return;
        };
        let done_status = board
            .statuses
            .iter()
            .rev()
            .find(|s| s.bucket == Bucket::Done)
            .map(|s| s.id);
        let op = match (op, done_status) {
            (Op::Complete, Some(_)) => Op::Complete,
            (op, _) => op,
        };
        self.busy = true;
        self.notice = None;
        let (item_key, board_key) = (
            keys::item(self.workspace, self.item_id),
            keys::board_full(self.workspace, self.board_id),
        );
        let person = |user: Uuid| {
            board
                .members
                .iter()
                .find(|p| p.id == Some(user))
                .cloned()
                .unwrap_or(Person {
                    id: Some(user),
                    name: String::new(),
                })
        };
        let id = self.item_id;
        let mut rollbacks = Vec::new();
        rollbacks.extend(QueryCache::update::<Item>(cx, &item_key, |i| match &op {
            Op::Title(t) => i.title = t.clone(),
            Op::Description(d) => i.description = d.clone(),
            Op::Due(d) => i.due = *d,
            Op::Status(s) => i.status = Some(*s),
            Op::Assign(u, true) => {
                if !i.assignees.iter().any(|p| p.id == Some(*u)) {
                    i.assignees.push(person(*u));
                }
            }
            Op::Assign(u, false) => i.assignees.retain(|p| p.id != Some(*u)),
            Op::Complete => {
                i.completed = true;
                i.status = done_status.or(i.status);
            }
        }));
        rollbacks.extend(QueryCache::update::<Board>(cx, &board_key, |b| {
            if let Some(card) = b.card_mut(id) {
                match &op {
                    Op::Title(t) => card.title = t.clone(),
                    Op::Due(d) => card.due = *d,
                    Op::Status(s) => card.status = Some(*s),
                    Op::Assign(u, true) => {
                        if !card.assignees.iter().any(|p| p.id == Some(*u)) {
                            card.assignees.push(person(*u));
                        }
                    }
                    Op::Assign(u, false) => card.assignees.retain(|p| p.id != Some(*u)),
                    Op::Complete => card.status = done_status.or(card.status),
                    Op::Description(_) => {}
                }
            }
        }));
        let api = self.api.clone();
        let version = item.version;
        let call: Pin<Box<dyn std::future::Future<Output = Result<i64, ApiError>>>> = {
            let op = op.clone();
            Box::pin(async move {
                match op {
                    Op::Title(title) => {
                        api.edit_item(
                            id,
                            version,
                            Edit {
                                title: Some(title),
                                description: None,
                            },
                        )
                        .await
                    }
                    Op::Description(text) => {
                        api.edit_item(
                            id,
                            version,
                            Edit {
                                title: None,
                                description: Some(text),
                            },
                        )
                        .await
                    }
                    Op::Due(due) => api.set_due(id, version, due).await,
                    Op::Status(status) => api.set_status(id, version, status).await,
                    Op::Assign(user, assigned) => {
                        api.set_assigned(id, version, user, assigned).await
                    }
                    Op::Complete => api.complete_item(id, version).await,
                }
            })
        };
        let view = cx.entity().downgrade();
        let invalidate = keys::item_write_scope(self.account, self.workspace, self.board_id, id);
        QueryCache::mutate(cx, call, rollbacks, invalidate, move |result, cx| {
            if let Some(view) = view.upgrade() {
                view.update(cx, |this, cx| {
                    this.busy = false;
                    if let Err(error) = result {
                        this.notice = Some(match error.kind {
                            ErrorKind::Conflict => Notice::Conflict,
                            _ => Notice::SaveFailed,
                        });
                    }
                    this.flush(cx);
                    cx.notify();
                });
            }
        });
        cx.notify();
    }

    /// Runs the write that waited, once the item has been read again.
    fn flush(&mut self, cx: &mut Context<Self>) {
        if self.busy || self.item.read(cx).fetching {
            return;
        }
        if let Some(op) = self.queued.take() {
            self.write(op, cx);
        }
    }

    /// "Tải lại thẻ": reads the item and the board again.
    pub fn reload(&mut self, cx: &mut Context<Self>) {
        self.notice = None;
        self.item.refetch(cx);
        self.board.refetch(cx);
        self.comments.refetch(cx);
        cx.notify();
    }

    /// Puts `text` in the composer, as typed (tests and the journey).
    pub fn fill_comment(&mut self, text: &str, window: &mut Window, cx: &mut Context<Self>) {
        self.composer
            .update(cx, |i, cx| i.set_value(text.to_owned(), window, cx));
    }

    /// Whether a write is in flight or waiting for the item to be read again.
    pub fn saving(&self, cx: &App) -> bool {
        self.busy || self.queued.is_some() || self.item.read(cx).fetching
    }

    /// Adds the comment in the composer. It shows at once, marked as sending; a refusal takes it back and puts the
    /// text back in the composer.
    pub fn send_comment(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let text = self.composer.read(cx).value().trim().to_owned();
        if text.is_empty() {
            return;
        }
        self.notice = None;
        let key = keys::item_comments(self.workspace, self.item_id);
        let comment = Comment {
            id: None,
            author: self.me.clone(),
            text: text.clone(),
            at: Some(self.deps.now()),
            pending: true,
        };
        let rollbacks: Vec<_> =
            QueryCache::update::<Vec<Comment>>(cx, &key, |all| all.push(comment.clone()))
                .into_iter()
                .collect();
        self.composer
            .update(cx, |i, cx| i.set_value("", window, cx));
        let (api, id, idem) = (self.api.clone(), self.item_id, Uuid::new_v4().to_string());
        let sent = text.clone();
        let view = cx.entity().downgrade();
        let mut invalidate =
            keys::item_write_scope(self.account, self.workspace, self.board_id, id);
        invalidate.push(key);
        let window_handle = window.window_handle();
        QueryCache::mutate(
            cx,
            Box::pin(async move { api.add_comment(id, sent, idem).await }),
            rollbacks,
            invalidate,
            move |result, cx| {
                if let (Err(_), Some(view)) = (result, view.upgrade()) {
                    window_handle
                        .update(cx, |_, window, cx| {
                            view.update(cx, |this, cx| {
                                this.composer
                                    .update(cx, |i, cx| i.set_value(text, window, cx));
                                this.notice = Some(Notice::CommentFailed);
                                cx.notify();
                            });
                        })
                        .ok();
                }
            },
        );
        cx.notify();
    }

    fn step(&mut self, delta: i32, cx: &mut Context<Self>) {
        let Some(at) = self.siblings.iter().position(|i| *i == self.item_id) else {
            return;
        };
        let to = at as i32 + delta;
        if let Some(next) = usize::try_from(to).ok().and_then(|i| self.siblings.get(i)) {
            cx.emit(PopupEvent::Open(*next));
        }
    }
}

// ─── Drawing ────────────────────────────────────────────────────────────────────────────────────────────────

fn ib(
    t: Theme,
    id: &'static str,
    label: &'static str,
    name: &'static str,
    enabled: bool,
    on_click: impl Fn(&ClickEvent, &mut Window, &mut App) + 'static,
) -> AnyElement {
    div()
        .id(id)
        .role(Role::Button)
        .aria_label(label)
        .test_support()
        .flex()
        .items_center()
        .justify_center()
        .flex_none()
        .size(px(28.))
        .rounded(px(7.))
        .when(enabled, |d| {
            d.cursor_pointer()
                .tab_index(0)
                .hover(move |s| s.bg(t.hover()))
                .focus_visible(move |s| s.bg(t.hover()).border_1().border_color(t.ring()))
                .on_click(on_click)
        })
        .when(!enabled, |d| d.opacity(0.4))
        .child(icon(name, 16., t.muted()))
        .into_any_element()
}

fn caption(t: Theme, text: &'static str) -> AnyElement {
    div()
        .text_size(px(13.))
        .line_height(px(20.))
        .font_weight(FontWeight::SEMIBOLD)
        .text_color(t.text())
        .child(text)
        .into_any_element()
}

impl ItemPopup {
    fn header(
        &self,
        t: Theme,
        item: Option<&Item>,
        board: Option<&Board>,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let position = self.siblings.iter().position(|i| *i == self.item_id);
        let (has_prev, has_next) = match position {
            Some(at) => (at > 0, at + 1 < self.siblings.len()),
            None => (false, false),
        };
        let crumb = |text: String| div().truncate().child(text);
        let sep = || icon("chevron-right", 14., t.muted());
        div()
            .flex()
            .items_center()
            .justify_between()
            .flex_none()
            .h(px(52.))
            .pl(px(20.))
            .pr(px(12.))
            .border_b_1()
            .border_color(t.line())
            .text_size(px(12.5))
            .text_color(t.muted())
            .child(
                div()
                    .id("popup-breadcrumb")
                    .role(Role::Navigation)
                    .aria_label(copy::POPUP_BREADCRUMB)
                    .test_support()
                    .flex()
                    .items_center()
                    .gap(px(6.))
                    .min_w_0()
                    .when_some(self.space_name.clone(), |d, space| {
                        d.child(crumb(space)).child(sep())
                    })
                    .when_some(board.map(|b| b.title.clone()), |d, title| {
                        d.child(crumb(title)).child(sep())
                    })
                    .child(
                        div()
                            .font_family(nx_ui::FONT_MONO)
                            .text_color(t.text())
                            .children(item.and_then(|i| i.key.clone())),
                    ),
            )
            .child(
                div()
                    .flex()
                    .items_center()
                    .gap(px(2.))
                    .when(self.busy, |d| {
                        d.child(
                            div()
                                .id("popup-saving")
                                .role(Role::Status)
                                .aria_label(pop_copy::SHELL_SAVING)
                                .test_support()
                                .mr(px(8.))
                                .child(pop_copy::SHELL_SAVING),
                        )
                    })
                    .child(ib(
                        t,
                        "popup-previous",
                        copy::POPUP_PREVIOUS,
                        "chevron-up",
                        has_prev,
                        cx.listener(|this, _, _, cx| this.step(-1, cx)),
                    ))
                    .child(ib(
                        t,
                        "popup-next",
                        copy::POPUP_NEXT,
                        "chevron-down",
                        has_next,
                        cx.listener(|this, _, _, cx| this.step(1, cx)),
                    ))
                    .child(ib(
                        t,
                        "popup-web",
                        copy::OPEN_ON_WEB,
                        "external-link",
                        true,
                        cx.listener(|_, _, _, cx| cx.emit(PopupEvent::OpenWeb)),
                    ))
                    .child(ib(
                        t,
                        "popup-close",
                        pop_copy::SHELL_CLOSE,
                        "x",
                        true,
                        cx.listener(|_, _, _, cx| cx.emit(PopupEvent::Close)),
                    )),
            )
            .into_any_element()
    }

    fn banner(&self, t: Theme, cx: &mut Context<Self>) -> Option<AnyElement> {
        let notice = self.notice.clone()?;
        let (title, body, action): (
            String,
            Option<&'static str>,
            Option<(&'static str, &'static str)>,
        ) = match notice {
            Notice::Conflict => (
                copy::fill(
                    pop_copy::SHELL_CONFLICT_TITLE,
                    &[("who", pop_copy::SHELL_CONFLICT_SOMEONE)],
                ),
                Some(pop_copy::SHELL_CONFLICT_BODY),
                Some(("popup-reload", pop_copy::SHELL_CONFLICT_RELOAD)),
            ),
            Notice::SaveFailed => (
                pop_copy::SHELL_SAVE_FAILED.to_owned(),
                None,
                Some(("popup-reload", pop_copy::SHELL_RETRY)),
            ),
            Notice::CommentFailed => (copy::POPUP_COMMENT_FAILED.to_owned(), None, None),
        };
        Some(
            div()
                .id("popup-notice")
                .role(Role::Alert)
                .aria_label(title.clone())
                .test_support()
                .flex()
                .items_center()
                .gap(px(12.))
                .flex_none()
                .px(px(24.))
                .py(px(10.))
                .bg(t.c_danger_subtle())
                .border_b_1()
                .border_color(t.line())
                .child(
                    div()
                        .flex_1()
                        .flex()
                        .flex_col()
                        .child(
                            div()
                                .text_size(px(13.))
                                .font_weight(FontWeight::SEMIBOLD)
                                .child(title),
                        )
                        .when_some(body, |d, body| {
                            d.child(div().text_size(px(12.5)).text_color(t.muted()).child(body))
                        }),
                )
                .when_some(action, |d, (id, label)| {
                    d.child(
                        Button::new(id, label)
                            .small()
                            .on_click(cx.listener(|this, _, _, cx| this.reload(cx))),
                    )
                })
                .into_any_element(),
        )
    }

    fn status_button(
        &self,
        t: Theme,
        item: &Item,
        board: &Board,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let status = item.status.and_then(|s| board.status(s));
        let (name, bucket) = status
            .map(|s| (s.name.clone(), s.bucket))
            .unwrap_or_else(|| (pop_copy::LANE_NO_STATUS.to_owned(), Bucket::Todo));
        div()
            .id("popup-status")
            .role(Role::Button)
            .aria_label(format!("{}: {name}", copy::POPUP_STATUS_MENU))
            .aria_expanded(self.menu == Some(Menu::Status))
            .test_support()
            .flex()
            .items_center()
            .gap(px(8.))
            .h(px(28.))
            .px(px(10.))
            .rounded(px(8.))
            .shadow(vec![ring(t.line_strong())])
            .bg(t.surface())
            .text_size(px(12.5))
            .font_weight(FontWeight::SEMIBOLD)
            .cursor_pointer()
            .tab_index(0)
            .focus_visible(move |s| s.shadow(vec![ring(t.ring())]))
            .on_click(cx.listener(|this, _, _, cx| this.open_menu(Menu::Status, cx)))
            .child(
                div()
                    .size(px(8.))
                    .rounded_full()
                    .bg(t.status_dot(tone(bucket))),
            )
            .child(name)
            .child(icon("chevron-down", 14., t.muted()))
            .into_any_element()
    }

    fn subitems(&self, t: Theme, item: &Item) -> Option<AnyElement> {
        let (done, total) = item.progress();
        if total == 0 {
            return None;
        }
        Some(
            div()
                .flex()
                .flex_col()
                .mt(px(23.5))
                .child(
                    div()
                        .flex()
                        .items_baseline()
                        .gap(px(8.))
                        .h(px(33.5))
                        .child(caption(t, copy::POPUP_SUBITEMS))
                        .child(
                            div()
                                .text_size(px(13.))
                                .text_color(t.muted())
                                .child(copy::fill(
                                    copy::POPUP_SUBITEMS_PROGRESS,
                                    &[("done", &done.to_string()), ("total", &total.to_string())],
                                )),
                        ),
                )
                .children(
                    item.checklists
                        .iter()
                        .flat_map(|c| &c.items)
                        .enumerate()
                        .map(|(i, sub)| {
                            div()
                                .id(SharedString::from(format!("sub-{i}")))
                                .role(Role::ListItem)
                                .aria_label(sub.title.clone())
                                .test_support()
                                .flex()
                                .items_center()
                                .gap(px(10.))
                                .h(px(32.))
                                .text_size(px(13.))
                                .when(sub.done, |d| d.text_color(t.muted()).line_through())
                                .child(
                                    div()
                                        .size(px(18.))
                                        .flex_none()
                                        .flex()
                                        .items_center()
                                        .justify_center()
                                        .rounded(px(5.))
                                        .when(sub.done, |d| {
                                            d.bg(t.accent()).child(icon(
                                                "check",
                                                12.,
                                                t.on_accent(),
                                            ))
                                        })
                                        .when(!sub.done, |d| {
                                            d.shadow(vec![BoxShadow {
                                                inset: true,
                                                spread_radius: px(1.5),
                                                ..ring(t.line_strong())
                                            }])
                                        }),
                                )
                                .child(div().truncate().child(sub.title.clone()))
                        }),
                )
                .into_any_element(),
        )
    }

    fn description(&self, t: Theme, item: &Item, cx: &mut Context<Self>) -> AnyElement {
        let editing = self.editing == Some(Editing::Description);
        div()
            .flex()
            .flex_col()
            .gap(px(6.5))
            .mt(px(20.))
            .child(caption(t, pop_copy::SECTIONS_DESCRIPTION_TITLE))
            .child(if editing {
                div()
                    .flex()
                    .flex_col()
                    .gap(px(8.))
                    .child(
                        div()
                            .px(px(4.))
                            .rounded(px(8.))
                            .shadow(vec![outline(t.accent(), 2.)])
                            .bg(t.surface())
                            .text_size(px(13.5))
                            .line_height(px(21.))
                            .child(
                                Textarea::new(&self.description)
                                    .aria_label(copy::POPUP_DESCRIPTION_LABEL)
                                    .appearance(false)
                                    .bordered(false),
                            ),
                    )
                    .child(
                        div()
                            .flex()
                            .gap(px(8.))
                            .child(
                                Button::new(
                                    "description-save",
                                    pop_copy::SECTIONS_DESCRIPTION_SAVE,
                                )
                                .small()
                                .primary()
                                .on_click(cx.listener(
                                    |this, _, window, cx| this.save_description(window, cx),
                                )),
                            )
                            .child(
                                Button::new(
                                    "description-cancel",
                                    pop_copy::SECTIONS_DESCRIPTION_CANCEL,
                                )
                                .small()
                                .on_click(
                                    cx.listener(|this, _, window, cx| this.cancel_edit(window, cx)),
                                ),
                            ),
                    )
                    .into_any_element()
            } else {
                let empty = item.description.trim().is_empty();
                div()
                    .id("popup-description")
                    .role(Role::Button)
                    .aria_label(pop_copy::SECTIONS_DESCRIPTION_EDIT)
                    .test_support()
                    .rounded(px(6.))
                    .mx(px(-6.))
                    .px(px(6.))
                    .text_size(px(13.5))
                    .line_height(px(21.))
                    .cursor_text()
                    .tab_index(0)
                    .hover(move |s| s.bg(t.hover()))
                    .focus_visible(move |s| s.bg(t.hover()).border_1().border_color(t.ring()))
                    .on_click(cx.listener(|this, _, window, cx| {
                        this.begin_edit(Editing::Description, window, cx)
                    }))
                    .when(empty, |d| {
                        d.text_color(t.muted())
                            .child(pop_copy::SECTIONS_DESCRIPTION_EMPTY_HINT)
                    })
                    .when(!empty, |d| d.child(item.description.clone()))
                    .into_any_element()
            })
            .into_any_element()
    }

    fn activity(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let now = self.deps.now();
        let offset = self.deps.offset;
        let body: AnyElement = match self.comments.read(cx).phase() {
            Phase::Loading => div()
                .id("popup-comments-loading")
                .role(Role::Status)
                .aria_label(pop_copy::RELATED_COMMENTS_LOADING)
                .test_support()
                .flex()
                .flex_col()
                .gap(px(10.))
                .children((0..2u32).map(|i| {
                    div()
                        .flex()
                        .gap(px(10.))
                        .child(Skeleton::new(("cmt-sk-a", i), 28.).width(28.).radius(14.))
                        .child(
                            div()
                                .flex_1()
                                .flex()
                                .flex_col()
                                .gap(px(6.))
                                .child(Skeleton::new(("cmt-sk-n", i), 10.).width(120.))
                                .child(Skeleton::new(("cmt-sk-t", i), 12.)),
                        )
                }))
                .into_any_element(),
            Phase::Failed(_) => div()
                .id("popup-comments-error")
                .role(Role::Alert)
                .aria_label(pop_copy::RELATED_COMMENTS_ERROR_TITLE)
                .test_support()
                .flex()
                .items_center()
                .justify_between()
                .gap(px(12.))
                .child(
                    div()
                        .flex()
                        .flex_col()
                        .child(
                            div()
                                .font_weight(FontWeight::SEMIBOLD)
                                .child(pop_copy::RELATED_COMMENTS_ERROR_TITLE),
                        )
                        .child(
                            div()
                                .text_color(t.muted())
                                .child(pop_copy::RELATED_COMMENTS_ERROR_BODY),
                        ),
                )
                .child(
                    Button::new("comments-retry", pop_copy::RELATED_COMMENTS_RETRY)
                        .small()
                        .on_click(cx.listener(|this, _, _, cx| this.comments.refetch(cx))),
                )
                .into_any_element(),
            Phase::Ready { data, .. } if data.is_empty() => div()
                .id("popup-comments-empty")
                .role(Role::Status)
                .aria_label(pop_copy::RELATED_COMMENTS_EMPTY_TITLE)
                .test_support()
                .text_color(t.muted())
                .child(pop_copy::RELATED_COMMENTS_EMPTY_BODY)
                .into_any_element(),
            Phase::Ready { data, .. } => div()
                .id("popup-comments")
                .role(Role::List)
                .aria_label(copy::POPUP_ACTIVITY)
                .test_support()
                .flex()
                .flex_col()
                .children(data.iter().enumerate().map(|(i, c)| {
                    let name = c.author.name.clone();
                    div()
                        .id(SharedString::from(format!("comment-{i}")))
                        .role(Role::ListItem)
                        .aria_label(format!("{name}: {}", c.text))
                        .test_support()
                        .flex()
                        .gap(px(10.))
                        .pb(px(14.))
                        .when(c.pending, |d| d.opacity(0.6))
                        .child(
                            Avatar::new(
                                SharedString::from(format!("comment-avatar-{i}")),
                                name.clone(),
                                format::person_initials(&name),
                            )
                            .size(28.)
                            .tone(format::person_tone(c.author.id)),
                        )
                        .child(
                            div()
                                .flex_1()
                                .min_w_0()
                                .child(
                                    div()
                                        .flex()
                                        .items_baseline()
                                        .gap(px(8.))
                                        .text_size(px(12.5))
                                        .child(div().font_weight(FontWeight::SEMIBOLD).child(name))
                                        .child(
                                            div().text_size(px(12.)).text_color(t.muted()).child(
                                                if c.pending {
                                                    copy::POPUP_COMMENT_SENDING.to_owned()
                                                } else {
                                                    c.at.map(|at| {
                                                        format::comment_time(at, now, offset)
                                                    })
                                                    .unwrap_or_default()
                                                },
                                            ),
                                        ),
                                )
                                .child(
                                    div()
                                        .mt(px(2.))
                                        .text_size(px(13.5))
                                        .line_height(px(20.))
                                        .child(c.text.clone()),
                                ),
                        )
                }))
                .into_any_element(),
        };
        div()
            .flex()
            .flex_col()
            .gap(px(8.))
            .mt(px(19.5))
            .pb(px(16.))
            .child(caption(t, copy::POPUP_ACTIVITY))
            .child(body)
            .into_any_element()
    }

    fn composer(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        div()
            .id("popup-composer")
            .role(Role::Group)
            .aria_label(pop_copy::RELATED_COMMENTS_COMPOSER_LABEL)
            .test_support()
            .flex_none()
            .mx(px(24.))
            .mb(px(20.))
            .rounded(px(10.))
            .border_1()
            .border_color(t.line_strong())
            .bg(t.surface())
            .child(
                div()
                    .px(px(6.))
                    .pt(px(6.))
                    .h(px(44.))
                    .text_size(px(13.5))
                    .line_height(px(20.))
                    .child(
                        Input::new(&self.composer)
                            .aria_label(pop_copy::RELATED_COMMENTS_COMPOSER_LABEL)
                            .appearance(false)
                            .bordered(false)
                            .focus_bordered(false),
                    ),
            )
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_end()
                    .px(px(8.))
                    .pt(px(4.5))
                    .pb(px(8.))
                    .child(
                        Button::new("comment-send", copy::POPUP_SEND)
                            .small()
                            .primary()
                            .on_click(
                                cx.listener(|this, _, window, cx| this.send_comment(window, cx)),
                            ),
                    ),
            )
            .into_any_element()
    }

    fn prop(
        &self,
        t: Theme,
        id: impl Into<gpui_kit::ElementId>,
        label: impl Into<SharedString>,
        value: AnyElement,
    ) -> AnyElement {
        let label: SharedString = label.into();
        div()
            .id(id)
            .role(Role::Group)
            .aria_label(label.clone())
            .test_support()
            .flex()
            .items_center()
            .h(px(36.))
            .gap(px(10.))
            .child(
                div()
                    .w(px(74.))
                    .flex_none()
                    .text_size(px(12.))
                    .text_color(t.muted())
                    .child(label),
            )
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .flex()
                    .flex_wrap()
                    .items_center()
                    .gap(px(8.))
                    .text_size(px(13.))
                    .font_weight(FontWeight::MEDIUM)
                    .child(value),
            )
            .into_any_element()
    }

    fn side(&self, t: Theme, item: &Item, board: &Board, cx: &mut Context<Self>) -> AnyElement {
        let now = self.deps.now();
        let offset = self.deps.offset;
        let status = item.status.and_then(|s| board.status(s));
        let overdue = item.due.is_some_and(|d| {
            d < now && !item.completed && status.is_none_or(|s| s.bucket != Bucket::Done)
        });
        let assignees: AnyElement = {
            let people = item.assignees.clone();
            div()
                .id("popup-assignee")
                .role(Role::Button)
                .aria_label(format!(
                    "{}: {}",
                    copy::POPUP_ASSIGNEE,
                    people
                        .iter()
                        .map(|p| p.name.as_str())
                        .collect::<Vec<_>>()
                        .join(", ")
                ))
                .aria_expanded(self.menu == Some(Menu::Assignee))
                .test_support()
                .flex()
                .items_center()
                .gap(px(8.))
                .cursor_pointer()
                .tab_index(0)
                .rounded(px(6.))
                .focus_visible(move |s| s.shadow(vec![ring(t.ring())]))
                .on_click(cx.listener(|this, _, _, cx| this.open_menu(Menu::Assignee, cx)))
                .when(people.is_empty(), |d| {
                    d.text_color(t.muted()).child(copy::POPUP_NO_ASSIGNEE)
                })
                .children(people.iter().take(1).map(|p| {
                    div()
                        .flex()
                        .items_center()
                        .gap(px(8.))
                        .child(
                            Avatar::new(
                                "popup-assignee-avatar",
                                p.name.clone(),
                                format::person_initials(&p.name),
                            )
                            .size(20.)
                            .tone(format::person_tone(p.id)),
                        )
                        .child(div().truncate().child(p.name.clone()))
                }))
                .when(people.len() > 1, |d| {
                    d.child(
                        div()
                            .text_color(t.muted())
                            .child(format!("+{}", people.len() - 1)),
                    )
                })
                .into_any_element()
        };
        let due_value: AnyElement = if self.editing == Some(Editing::Due) {
            div()
                .flex()
                .flex_col()
                .gap(px(6.))
                .w_full()
                .child(
                    div()
                        .px(px(4.))
                        .h(px(28.))
                        .flex()
                        .items_center()
                        .rounded(px(8.))
                        .bg(t.surface())
                        .shadow(vec![outline(
                            if self.due_invalid {
                                t.danger()
                            } else {
                                t.accent()
                            },
                            if self.due_invalid { 1. } else { 2. },
                        )])
                        .text_size(px(13.))
                        .child(
                            Input::new(&self.due)
                                .aria_label(copy::POPUP_DUE)
                                .appearance(false)
                                .bordered(false)
                                .focus_bordered(false),
                        ),
                )
                .when(self.due_invalid, |d| {
                    d.child(
                        div()
                            .id("popup-due-invalid")
                            .role(Role::Alert)
                            .aria_label(pop_copy::PICKERS_DATES_INVALID)
                            .test_support()
                            .text_size(px(12.))
                            .text_color(t.danger())
                            .child(pop_copy::PICKERS_DATES_INVALID),
                    )
                })
                .child(
                    div()
                        .flex()
                        .gap(px(6.))
                        .child(
                            Button::new("due-save", pop_copy::PICKERS_DATES_SAVE)
                                .small()
                                .primary()
                                .on_click(
                                    cx.listener(|this, _, window, cx| this.commit_due(window, cx)),
                                ),
                        )
                        .when(item.due.is_some(), |d| {
                            d.child(
                                Button::new("due-clear", pop_copy::PICKERS_DATES_CLEAR)
                                    .small()
                                    .on_click(cx.listener(|this, _, window, cx| {
                                        this.clear_due(window, cx)
                                    })),
                            )
                        }),
                )
                .into_any_element()
        } else {
            div()
                .id("popup-due")
                .role(Role::Button)
                .aria_label(format!(
                    "{}: {}",
                    copy::POPUP_DUE,
                    item.due
                        .map(|d| format::full_date(d, offset))
                        .unwrap_or_else(|| copy::POPUP_NO_DUE.to_owned())
                ))
                .test_support()
                .flex()
                .items_center()
                .gap(px(8.))
                .cursor_pointer()
                .tab_index(0)
                .rounded(px(6.))
                .focus_visible(move |s| s.shadow(vec![ring(t.ring())]))
                .on_click(
                    cx.listener(|this, _, window, cx| this.begin_edit(Editing::Due, window, cx)),
                )
                .when(item.due.is_none(), |d| {
                    d.text_color(t.muted()).child(copy::POPUP_NO_DUE)
                })
                .when_some(item.due, |d, due| {
                    d.child(format::day_month(due, offset)).when(overdue, |d| {
                        d.child(
                            div()
                                .px(px(8.))
                                .h(px(18.))
                                .flex()
                                .items_center()
                                .rounded_full()
                                .bg(t.c_danger_subtle())
                                .text_color(t.danger())
                                .text_size(px(11.))
                                .font_weight(FontWeight::SEMIBOLD)
                                .child(copy::POPUP_OVERDUE),
                        )
                    })
                })
                .into_any_element()
        };
        let priority = item
            .priority
            .and_then(|p| board.option_names.get(&p).cloned());
        let extras = board.extra_fields(item);
        div()
            .id("popup-side")
            .role(Role::Group)
            .aria_label(cat::NAV_HOME)
            .test_support()
            .relative()
            .w(px(272.))
            .flex_none()
            .px(px(18.))
            .py(px(16.))
            .border_l_1()
            .border_color(t.line())
            .bg(t.canvas())
            .overflow_hidden()
            .child(
                self.prop(
                    t,
                    "prop-status",
                    copy::POPUP_STATUS,
                    match status {
                        Some(s) => div()
                            .flex()
                            .items_center()
                            .gap(px(8.))
                            .child(
                                div()
                                    .size(px(8.))
                                    .rounded_full()
                                    .bg(t.status_dot(tone(s.bucket))),
                            )
                            .child(s.name.clone())
                            .into_any_element(),
                        None => div()
                            .text_color(t.muted())
                            .child(pop_copy::LANE_NO_STATUS)
                            .into_any_element(),
                    },
                ),
            )
            .child(self.prop(t, "prop-assignee", copy::POPUP_ASSIGNEE, assignees))
            .child(self.prop(t, "prop-due", copy::POPUP_DUE, due_value))
            .when_some(priority, |d, name| {
                d.child(
                    self.prop(
                        t,
                        "prop-priority",
                        copy::POPUP_PRIORITY,
                        div()
                            .flex()
                            .items_center()
                            .gap(px(6.))
                            .child(icon("flag", 14., t.danger()))
                            .child(div().text_color(t.danger()).child(name))
                            .into_any_element(),
                    ),
                )
            })
            .children(extras.into_iter().enumerate().map(|(i, (name, value))| {
                self.prop(
                    t,
                    SharedString::from(format!("prop-field-{i}")),
                    name,
                    div().child(value).into_any_element(),
                )
            }))
            .when(!item.labels.is_empty(), |d| {
                d.child(
                    self.prop(
                        t,
                        "prop-labels",
                        pop_copy::SHELL_LABELS,
                        div()
                            .flex()
                            .flex_wrap()
                            .gap(px(6.))
                            .children(item.labels.iter().map(|l| {
                                div()
                                    .px(px(8.))
                                    .h(px(20.))
                                    .flex()
                                    .items_center()
                                    .rounded_full()
                                    .bg(t.hover())
                                    .text_color(t.muted())
                                    .text_size(px(11.5))
                                    .child(l.clone())
                            }))
                            .into_any_element(),
                    ),
                )
            })
            .child(self.prop(
                t,
                "prop-board",
                copy::POPUP_BOARD,
                div().child(board.title.clone()).into_any_element(),
            ))
            .when_some(item.created, |d, at| {
                d.child(
                    self.prop(
                        t,
                        "prop-created",
                        pop_copy::SHELL_CREATED,
                        div()
                            .child(format::day_month(at, offset))
                            .into_any_element(),
                    ),
                )
            })
            .into_any_element()
    }

    fn menu_panel(
        &self,
        t: Theme,
        item: &Item,
        board: &Board,
        cx: &mut Context<Self>,
    ) -> Option<AnyElement> {
        let menu = self.menu?;
        let row = |id: SharedString, label: String, dot: Option<Bucket>, selected: bool| {
            div()
                .id(id)
                .role(Role::MenuItem)
                .aria_label(label.clone())
                .test_support()
                .flex()
                .items_center()
                .justify_between()
                .gap(px(8.))
                .h(px(32.))
                .mx(px(4.))
                .px(px(8.))
                .rounded(px(7.))
                .text_size(px(13.))
                .cursor_pointer()
                .tab_index(0)
                .hover(move |s| s.bg(t.hover()))
                .focus_visible(move |s| s.bg(t.hover()).border_1().border_color(t.ring()))
                .child(
                    div()
                        .flex()
                        .items_center()
                        .gap(px(8.))
                        .min_w_0()
                        .when_some(dot, |d, b| {
                            d.child(
                                div()
                                    .size(px(8.))
                                    .rounded_full()
                                    .flex_none()
                                    .bg(t.status_dot(tone(b))),
                            )
                        })
                        .child(div().truncate().child(label)),
                )
                .when(selected, |d| d.child(icon("check", 14., t.accent())))
        };
        let (panel, place): (AnyElement, _) = match menu {
            Menu::Status => (
                PopoverShell::new("status-menu", copy::POPUP_STATUS_MENU)
                    .width(220.)
                    .child(div().py(px(4.)).children(board.statuses.iter().map(|s| {
                        let id = s.id;
                        row(
                            SharedString::from(format!("status-{id}")),
                            s.name.clone(),
                            Some(s.bucket),
                            item.status == Some(id),
                        )
                        .on_click(
                            cx.listener(move |this, _, window, cx| this.set_status(id, window, cx)),
                        )
                    })))
                    .into_any_element(),
                div()
                    .absolute()
                    .left(px(24.))
                    .top(px(52. + 20. + 38. + 48.)),
            ),
            Menu::Assignee => (
                PopoverShell::new("assignee-menu", copy::POPUP_ASSIGNEE)
                    .width(240.)
                    .child(
                        div()
                            .py(px(4.))
                            .children(board.members.iter().filter_map(|p| {
                                let user = p.id?;
                                let assigned = item.assignees.iter().any(|a| a.id == Some(user));
                                let label = copy::fill(
                                    if assigned {
                                        pop_copy::PICKERS_PEOPLE_REMOVE_ONE
                                    } else {
                                        pop_copy::PICKERS_PEOPLE_ASSIGN_ONE
                                    },
                                    &[("name", &p.name)],
                                );
                                Some(
                                    row(
                                        SharedString::from(format!("assign-{user}")),
                                        label,
                                        None,
                                        assigned,
                                    )
                                    .on_click(cx.listener(
                                        move |this, _, window, cx| {
                                            this.toggle_assignee(user, window, cx)
                                        },
                                    )),
                                )
                            })),
                    )
                    .when(board.members.is_empty(), |d| {
                        d.child(
                            div()
                                .px(px(12.))
                                .py(px(10.))
                                .text_size(px(12.5))
                                .text_color(t.muted())
                                .child(pop_copy::PICKERS_PEOPLE_EMPTY),
                        )
                    })
                    .into_any_element(),
                div()
                    .absolute()
                    .right(px(18.))
                    .top(px(52. + 16. + 36. + 8.)),
            ),
        };
        Some(
            div()
                .id("popup-menu-backdrop")
                .absolute()
                .inset_0()
                .on_click(cx.listener(|this, _, window, cx| this.dismiss(window, cx)))
                .child(
                    place.child(
                        div()
                            .id("popup-menu")
                            .on_click(|_, _, cx| cx.stop_propagation())
                            .child(panel),
                    ),
                )
                .into_any_element(),
        )
    }

    fn state_body(
        &self,
        t: Theme,
        title: &'static str,
        body: &'static str,
        action: Option<(&'static str, &'static str, bool)>,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        div()
            .id("popup-state")
            .role(Role::Alert)
            .aria_label(title)
            .test_support()
            .flex_1()
            .flex()
            .flex_col()
            .items_start()
            .gap(px(8.))
            .p(px(32.))
            .child(
                div()
                    .text_size(px(20.))
                    .line_height(px(28.))
                    .font_weight(FontWeight::BOLD)
                    .child(title),
            )
            .child(
                div()
                    .max_w(px(480.))
                    .text_size(px(14.))
                    .line_height(px(22.))
                    .text_color(t.muted())
                    .child(body),
            )
            .when_some(action, |d, (id, label, retry)| {
                d.child(
                    div()
                        .mt(px(8.))
                        .child(Button::new(id, label).primary().on_click(cx.listener(
                            move |this, _, _, cx| {
                                if retry {
                                    this.reload(cx);
                                } else {
                                    cx.emit(PopupEvent::Close);
                                }
                            },
                        ))),
                )
            })
            .into_any_element()
    }

    fn loading(&self, t: Theme) -> AnyElement {
        div()
            .id("popup-loading")
            .role(Role::Status)
            .aria_label(pop_copy::SHELL_LOADING)
            .test_support()
            .flex_1()
            .flex()
            .child(
                div()
                    .flex_1()
                    .flex()
                    .flex_col()
                    .gap(px(14.))
                    .px(px(24.))
                    .pt(px(20.))
                    .child(Skeleton::new("popup-sk-title", 26.).width(420.))
                    .child(Skeleton::new("popup-sk-status", 28.).width(130.).radius(8.))
                    .child(Skeleton::new("popup-sk-d1", 12.))
                    .child(Skeleton::new("popup-sk-d2", 12.).width(300.)),
            )
            .child(
                div()
                    .w(px(272.))
                    .flex_none()
                    .flex()
                    .flex_col()
                    .gap(px(18.))
                    .px(px(18.))
                    .py(px(16.))
                    .border_l_1()
                    .border_color(t.line())
                    .bg(t.canvas())
                    .children((0..5u32).map(|i| Skeleton::new(("popup-sk-p", i), 14.).width(150.))),
            )
            .into_any_element()
    }
}

/// A 1px outline drawn as a shadow, so it adds nothing to the box.
fn ring(color: gpui_kit::Hsla) -> BoxShadow {
    outline(color, 1.)
}

fn outline(color: gpui_kit::Hsla, width: f32) -> BoxShadow {
    BoxShadow {
        color,
        offset: point(px(0.), px(0.)),
        blur_radius: px(0.),
        spread_radius: px(width),
        inset: false,
    }
}

trait ThemeExt {
    fn c_danger_subtle(&self) -> gpui_kit::Hsla;
}

impl ThemeExt for Theme {
    fn c_danger_subtle(&self) -> gpui_kit::Hsla {
        nx_ui::theme::hsla(self.c.danger_subtle)
    }
}

impl Render for ItemPopup {
    fn render(&mut self, window: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let height = (window.viewport_size().height - px(88.)).max(px(360.));
        let item = self.data(cx).cloned();
        let board = self.board_data(cx).cloned();
        let header = self.header(t, item.as_ref(), board.as_ref(), cx);
        let view: WeakEntity<Self> = cx.entity().downgrade();
        let phase_failed = match self.item.read(cx).phase() {
            Phase::Failed(e) => Some(e.kind),
            _ => None,
        };
        let body: AnyElement = match (&item, &board, phase_failed) {
            (Some(item), Some(board), _) => {
                let editing_title = self.editing == Some(Editing::Title);
                let left = div()
                    .flex_1()
                    .min_w_0()
                    .flex()
                    .flex_col()
                    .children(self.banner(t, cx))
                    .child(
                        div()
                            .id("popup-scroll")
                            .flex_1()
                            .min_h_0()
                            .overflow_y_scroll()
                            .px(px(24.))
                            .pt(px(20.))
                            .child(if editing_title {
                                div()
                                    .px(px(4.))
                                    .h(px(36.))
                                    .flex()
                                    .items_center()
                                    .rounded(px(8.))
                                    .shadow(vec![outline(t.accent(), 2.)])
                                    .text_size(px(22.))
                                    .font_weight(FontWeight::BOLD)
                                    .child(
                                        Input::new(&self.title)
                                            .aria_label(copy::POPUP_TITLE_LABEL)
                                            .appearance(false)
                                            .bordered(false)
                                            .focus_bordered(false),
                                    )
                                    .into_any_element()
                            } else {
                                div()
                                    .id("popup-title")
                                    .role(Role::Heading)
                                    .aria_label(item.title.clone())
                                    .test_support()
                                    .rounded(px(6.))
                                    .mx(px(-6.))
                                    .px(px(6.))
                                    .text_size(px(22.))
                                    .line_height(px(30.))
                                    .font_weight(FontWeight::BOLD)
                                    .cursor_text()
                                    .tab_index(0)
                                    .hover(move |s| s.bg(t.hover()))
                                    .focus_visible(move |s| {
                                        s.bg(t.hover()).border_1().border_color(t.ring())
                                    })
                                    .on_click(cx.listener(|this, _, window, cx| {
                                        this.begin_edit(Editing::Title, window, cx)
                                    }))
                                    .child(item.title.clone())
                                    .into_any_element()
                            })
                            .child(
                                div()
                                    .flex()
                                    .items_center()
                                    .gap(px(8.))
                                    .mt(px(12.))
                                    .child(self.status_button(t, item, board, cx))
                                    .child(
                                        Button::new(
                                            "popup-complete",
                                            if item.completed {
                                                pop_copy::SHELL_REOPEN
                                            } else {
                                                pop_copy::SHELL_COMPLETE
                                            },
                                        )
                                        .small()
                                        .icon("check")
                                        .disabled(item.completed)
                                        .on_click(cx.listener(|this, _, _, cx| this.complete(cx))),
                                    ),
                            )
                            .child(self.description(t, item, cx))
                            .children(self.subitems(t, item))
                            .child(self.activity(t, cx)),
                    )
                    .child(self.composer(t, cx));
                div()
                    .flex_1()
                    .min_h_0()
                    .flex()
                    .child(left)
                    .child(self.side(t, item, board, cx))
                    .children(self.menu_panel(t, item, board, cx))
                    .into_any_element()
            }
            (_, _, Some(ErrorKind::NotFound | ErrorKind::Forbidden)) => self.state_body(
                t,
                pop_copy::SHELL_GONE_TITLE,
                pop_copy::SHELL_GONE_BODY,
                Some(("popup-gone-close", pop_copy::SHELL_GONE_CLOSE, false)),
                cx,
            ),
            (_, _, Some(_)) => self.state_body(
                t,
                pop_copy::SHELL_LOAD_ERROR_TITLE,
                pop_copy::SHELL_LOAD_ERROR_BODY,
                Some(("popup-retry", pop_copy::SHELL_LOAD_ERROR_RETRY, true)),
                cx,
            ),
            _ => self.loading(t),
        };
        let close = {
            let view = view.clone();
            move |window: &mut Window, cx: &mut App| {
                view.update(cx, |this, cx| this.dismiss(window, cx)).ok();
            }
        };
        Modal::new("item-popup", pop_copy::SHELL_DIALOG_LABEL, &self.focus)
            .width(940.)
            .on_close(close)
            .child(
                div()
                    .id("popup-body")
                    .flex()
                    .flex_col()
                    .relative()
                    .h(height)
                    .on_action(cx.listener(|this, _: &Escape, window, cx| this.dismiss(window, cx)))
                    .on_action(
                        cx.listener(|this, _: &Dismiss, window, cx| this.dismiss(window, cx)),
                    )
                    .child(header)
                    .child(body),
            )
    }
}
