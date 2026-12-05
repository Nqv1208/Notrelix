//! Main: the Home of one workspace. Greeting, the Quá hạn / Hôm nay / Cần phản hồi cards, the Hôm nay list, the
//! requests waiting for the person's answer and the boards opened lately, read through the query cache. Each
//! section loads, fails and retries on its own, so one slow read never blanks the page.
//!
//! The approval buttons are optimistic: the request leaves the list at once, a refused decision puts it back with
//! the reason, and either way the keys the web refreshes after a feed write are refreshed.
use crate::{
    ListDown, ListOpen, ListUp, copy, deps::Deps, format, home_catalog as cat, queries,
    route::Route,
};
use gpui_kit::{
    AnyElement, App, AppContext, ClickEvent, Context, Div, Entity, EventEmitter, FocusHandle,
    FontWeight, HighlightStyle, InteractiveElement, IntoElement, ParentElement, Render, Role,
    ScrollStrategy, Stateful, StatefulInteractiveElement, Styled, StyledText,
    UniformListScrollHandle, Window, base::TestSupportExt, div, prelude::FluentBuilder, px,
    relative, uniform_list,
};
use nx_api::{
    Api, ApiError, ErrorKind,
    cache::{Key, Phase, Query, QueryCache},
    home::{
        Agenda, Board, Decision, Doc, HomeFeed, MyWork, Reply, ReplyKind, Space, SpaceProgress,
        TargetKind, WorkItem,
    },
    keys,
};
use nx_ui::{Avatar, Button, Skeleton, StatusTone, Theme};
use std::collections::HashMap;
use uuid::Uuid;

/// How many rows of the Hôm nay list show before the list scrolls inside its panel.
pub const LIST_ROWS_SHOWN: usize = 10;
/// How many recent boards Home lists.
const RECENT_SHOWN: usize = 3;
const ROW_HEIGHT: f32 = 54.;

/// What Home asks of the shell.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum HomeEvent {
    Open(Route),
    /// "Thêm việc".
    AddItem,
}

pub struct HomeView {
    api: Api,
    deps: Deps,
    workspace: Uuid,
    workspace_name: String,
    user_name: String,
    account_id: Option<Uuid>,
    my_work: Query<MyWork>,
    feed: Query<HomeFeed>,
    recents: Query<Vec<Uuid>>,
    boards: Query<Vec<Board>>,
    docs: Query<Vec<Doc>>,
    spaces: Query<Vec<Space>>,
    progress: HashMap<Uuid, Query<SpaceProgress>>,
    selected: Option<usize>,
    list_focus: FocusHandle,
    scroll: UniformListScrollHandle,
    /// Decisions a refusal sent back, by request: the line shown on the request's card.
    failed: HashMap<Uuid, &'static str>,
}

impl EventEmitter<HomeEvent> for HomeView {}

impl HomeView {
    pub fn new(
        api: Api,
        workspace: Uuid,
        workspace_name: String,
        user_name: String,
        account_id: Option<Uuid>,
        deps: Deps,
        cx: &mut Context<Self>,
    ) -> Self {
        let my_work = queries::my_work(cx, &api, workspace);
        let feed = queries::home_feed(cx, &api, workspace);
        let recents = queries::recent_boards(cx, &api, workspace);
        let boards = queries::boards(cx, &api, workspace);
        let docs = queries::docs(cx, &api, workspace);
        let spaces = queries::space_tree(cx, &api, workspace);
        cx.observe(&docs.entity, |_, _, cx| cx.notify()).detach();
        cx.observe(&spaces.entity, |_, _, cx| cx.notify()).detach();
        cx.observe(&my_work.entity, |_, _, cx| cx.notify()).detach();
        cx.observe(&feed.entity, |_, _, cx| cx.notify()).detach();
        cx.observe(&recents.entity, |this, _, cx| {
            this.ensure_progress(cx);
            cx.notify();
        })
        .detach();
        cx.observe(&boards.entity, |this, _, cx| {
            this.ensure_progress(cx);
            cx.notify();
        })
        .detach();
        let mut view = Self {
            api,
            deps,
            workspace,
            workspace_name,
            user_name,
            account_id,
            my_work,
            feed,
            recents,
            boards,
            docs,
            spaces,
            progress: HashMap::new(),
            selected: None,
            list_focus: cx.focus_handle(),
            scroll: UniformListScrollHandle::new(),
            failed: HashMap::new(),
        };
        view.ensure_progress(cx);
        view
    }

    /// The Spaces of the boards listed under "Board gần đây" need their overview for the progress bars.
    fn ensure_progress(&mut self, cx: &mut Context<Self>) {
        let wanted: Vec<Uuid> = self
            .recent_rows(cx)
            .iter()
            .filter_map(|r| r.space_id)
            .collect();
        for space in wanted {
            if self.progress.contains_key(&space) {
                continue;
            }
            let query = queries::space_progress(cx, &self.api, self.workspace, space);
            cx.observe(&query.entity, |_, _, cx| cx.notify()).detach();
            self.progress.insert(space, query);
        }
    }

    fn agenda(&self, cx: &App) -> Option<Agenda> {
        match self.my_work.read(cx).phase() {
            Phase::Ready { data, .. } => Some(Agenda::of(data, self.deps.now(), self.deps.offset)),
            _ => None,
        }
    }

    /// What the cards show once My work and the feed have loaded: the overdue and today counts and the ids of the
    /// approval requests waiting for an answer. The journey example reads it to report what the real backend gave.
    pub fn digest(&self, cx: &App) -> Option<(usize, usize, Vec<Uuid>)> {
        let agenda = self.agenda(cx)?;
        let Phase::Ready { data: feed, .. } = self.feed.read(cx).phase() else {
            return None;
        };
        let approvals = feed
            .replies
            .iter()
            .filter(|r| r.kind == ReplyKind::Approval)
            .map(|r| r.id)
            .collect();
        Some((agenda.overdue.len(), agenda.today.len(), approvals))
    }

    /// The Hôm nay list's focus: Tab reaches it, and so can a test.
    pub fn list_focus_handle(&self) -> FocusHandle {
        self.list_focus.clone()
    }

    pub fn selected(&self) -> Option<usize> {
        self.selected
    }

    /// The line a refused decision left on a request's card.
    pub fn failure_of(&self, request: Uuid) -> Option<&'static str> {
        self.failed.get(&request).copied()
    }

    fn open(&mut self, route: Route, cx: &mut Context<Self>) {
        cx.emit(HomeEvent::Open(route));
    }

    fn select(&mut self, index: usize, cx: &mut Context<Self>) {
        self.selected = Some(index);
        self.scroll.scroll_to_item(index, ScrollStrategy::Nearest);
        cx.notify();
    }

    fn list_len(&self, cx: &App) -> usize {
        self.agenda(cx).map_or(0, |a| a.list().count())
    }

    fn list_item(&self, index: usize, cx: &App) -> Option<WorkItem> {
        self.agenda(cx)?.list().nth(index).cloned()
    }

    fn move_selection(&mut self, down: bool, cx: &mut Context<Self>) {
        let len = self.list_len(cx);
        if len == 0 {
            return;
        }
        let next = match (self.selected, down) {
            (None, _) => 0,
            (Some(i), true) => (i + 1).min(len - 1),
            (Some(i), false) => i.saturating_sub(1),
        };
        self.select(next, cx);
    }

    fn open_selected(&mut self, cx: &mut Context<Self>) {
        if let Some(item) = self.selected.and_then(|i| self.list_item(i, cx)) {
            self.open(
                Route::Item {
                    board: item.board_id,
                    item: item.id,
                },
                cx,
            );
        }
    }

    /// Approves or sends back a request. The card leaves the list now; a refusal brings it back with the reason.
    pub fn decide(&mut self, request: Uuid, decision: Decision, cx: &mut Context<Self>) {
        self.failed.remove(&request);
        let feed_key = keys::home_feed(self.workspace);
        let rollbacks: Vec<_> =
            QueryCache::update::<HomeFeed>(cx, &feed_key, |feed| feed.without_approval(request))
                .into_iter()
                .collect();
        let (api, workspace) = (self.api.clone(), self.workspace);
        let invalidate: Vec<Key> = keys::feed_write_scope(self.account_id, workspace);
        let view = cx.entity().downgrade();
        QueryCache::mutate(
            cx,
            Box::pin(async move { api.decide_approval(workspace, request, decision).await }),
            rollbacks,
            invalidate,
            move |result, cx| {
                if let (Err(error), Some(view)) = (result, view.upgrade()) {
                    view.update(cx, |this, cx| {
                        this.failed.insert(request, failure_line(&error));
                        cx.notify();
                    });
                }
            },
        );
        cx.notify();
    }

    /// Where a request comes from: its item key, else the Space of its board or Doc.
    fn place_of(&self, reply: &Reply, cx: &App) -> Option<String> {
        if let Some(key) = &reply.key {
            return Some(key.clone());
        }
        let space_name = |space: Uuid| match self.spaces.read(cx).phase() {
            Phase::Ready { data, .. } => {
                data.iter().find(|s| s.id == space).map(|s| s.name.clone())
            }
            _ => None,
        };
        match (reply.target_kind, reply.board_id) {
            (TargetKind::Doc, _) => match self.docs.read(cx).phase() {
                Phase::Ready { data, .. } => data
                    .iter()
                    .find(|d| d.id == reply.target_id)
                    .and_then(|d| d.space_id)
                    .and_then(space_name),
                _ => None,
            },
            (TargetKind::Item, Some(board)) => match self.boards.read(cx).phase() {
                Phase::Ready { data, .. } => data
                    .iter()
                    .find(|b| b.id == board)
                    .and_then(|b| b.space_name.clone()),
                _ => None,
            },
            _ => None,
        }
    }

    fn recent_rows(&self, cx: &App) -> Vec<RecentRow> {
        let (Phase::Ready { data: ids, .. }, Phase::Ready { data: boards, .. }) =
            (self.recents.read(cx).phase(), self.boards.read(cx).phase())
        else {
            return Vec::new();
        };
        ids.iter()
            .filter_map(|id| boards.iter().find(|b| b.id == *id))
            .take(RECENT_SHOWN)
            .map(|b| RecentRow {
                id: b.id,
                title: b.title.clone(),
                space_id: b.space_id,
                space_name: b.space_name.clone(),
            })
            .collect()
    }
}

struct RecentRow {
    id: Uuid,
    title: String,
    space_id: Option<Uuid>,
    space_name: Option<String>,
}

fn failure_line(error: &ApiError) -> &'static str {
    match error.kind {
        ErrorKind::Conflict | ErrorKind::NotFound => copy::DECISION_CONFLICT,
        ErrorKind::Forbidden => copy::DECISION_FORBIDDEN,
        _ => copy::DECISION_FAILED,
    }
}

fn reply_route(reply: &Reply) -> Route {
    match (reply.target_kind, reply.board_id) {
        (TargetKind::Doc, _) => Route::Doc(reply.target_id),
        (TargetKind::Item, Some(board)) => Route::Item {
            board,
            item: reply.target_id,
        },
        (TargetKind::Item, None) => Route::Inbox,
    }
}

/// What a request says: the producer's text, else a line made from its kind.
fn reply_text(reply: &Reply) -> String {
    if !reply.text.is_empty() {
        return reply.text.clone();
    }
    let title = reply.title.as_deref().unwrap_or_default();
    let line = match reply.kind {
        ReplyKind::Approval => copy::REPLY_APPROVAL,
        ReplyKind::Mention => cat::HOME_REPLIES_MENTIONED_IN,
    };
    copy::fill(line, &[("title", title)])
}

// ─── Drawing ─────────────────────────────────────────────────────────────────────────────────────────────────

fn link(id: &'static str, label: &str) -> Stateful<Div> {
    div().id(id).role(Role::Link).aria_label(label.to_owned())
}

impl HomeView {
    fn header(&self, t: Theme, cx: &mut Context<Self>) -> impl IntoElement {
        let now = self.deps.now();
        let greeting = format::greeting(&self.user_name, format::local_hour(now, self.deps.offset));
        let date = format::date_line(now, self.deps.offset);
        let add = cx.entity();
        div()
            .flex()
            .items_end()
            .justify_between()
            .mb(px(20.))
            .child(
                div()
                    .child(
                        div()
                            .id("home-greeting")
                            .role(Role::Heading)
                            .aria_label(greeting.clone())
                            .text_size(px(24.))
                            .line_height(px(32.))
                            .font_weight(FontWeight::BOLD)
                            .child(greeting)
                            .test_support(),
                    )
                    .child(
                        div()
                            .mt(px(2.))
                            .text_size(px(14.))
                            .line_height(px(20.))
                            .text_color(t.muted())
                            .child(format!("{date} · {}", self.workspace_name)),
                    ),
            )
            .child(
                Button::new("home-add-item", copy::ADD_ITEM)
                    .primary()
                    .icon("plus")
                    .on_click(move |_, _, cx| add.update(cx, |_, cx| cx.emit(HomeEvent::AddItem))),
            )
    }

    fn card(
        &self,
        t: Theme,
        id: &'static str,
        label: &'static str,
        danger: bool,
        body: CardBody,
        on_click: impl Fn(&ClickEvent, &mut Window, &mut App) + 'static,
    ) -> impl IntoElement {
        let tone = if danger { t.danger() } else { t.muted() };
        link(id, label)
            .flex_1()
            .min_w_0()
            .flex()
            .flex_col()
            .px(px(16.))
            .py(px(14.))
            .rounded(px(12.))
            .border_1()
            .border_color(t.line())
            .bg(t.surface())
            .cursor_pointer()
            .tab_index(0)
            .hover(move |s| s.bg(t.hover()))
            .focus_visible(move |s| s.border_color(t.ring()))
            .on_click(on_click)
            .child(
                div()
                    .text_size(px(13.))
                    .line_height(px(18.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .text_color(tone)
                    .child(label),
            )
            .map(|d| match body {
                CardBody::Loading => d
                    .child(
                        div()
                            .mt(px(2.))
                            .h(px(36.))
                            .flex()
                            .items_center()
                            .child(Skeleton::new((id, 1u32), 24.).width(36.)),
                    )
                    .child(
                        div()
                            .mt(px(4.))
                            .h(px(18.))
                            .flex()
                            .items_center()
                            .child(Skeleton::new((id, 2u32), 12.)),
                    ),
                CardBody::Failed => d.child(
                    div()
                        .mt(px(2.))
                        .text_size(px(12.5))
                        .line_height(px(18.))
                        .text_color(t.muted())
                        .child(cat::HOME_SECTION_ERROR),
                ),
                CardBody::Ready { count, key, text } => d
                    .child(
                        div()
                            .mt(px(2.))
                            .text_size(px(28.))
                            .line_height(px(36.))
                            .font_weight(FontWeight::BOLD)
                            .text_color(if danger { t.danger() } else { t.text() })
                            .child(count.to_string()),
                    )
                    .child(
                        div()
                            .mt(px(4.))
                            .flex()
                            .gap(px(6.))
                            .min_w_0()
                            .text_size(px(12.5))
                            .line_height(px(18.))
                            .text_color(t.muted())
                            .when_some(key, |d, key| {
                                d.child(
                                    div()
                                        .flex_none()
                                        .whitespace_nowrap()
                                        .font_family(nx_ui::FONT_MONO)
                                        .child(key),
                                )
                            })
                            .child(div().flex_1().min_w_0().truncate().child(text)),
                    ),
            })
            .test_support()
    }

    fn cards(&mut self, t: Theme, cx: &mut Context<Self>) -> impl IntoElement {
        let now = self.deps.now();
        let offset = self.deps.offset;
        let (overdue, today) = match self.my_work.read(cx).phase() {
            Phase::Ready { data, .. } => {
                let agenda = Agenda::of(data, now, offset);
                (
                    CardBody::Ready {
                        count: agenda.overdue.len(),
                        key: agenda.overdue.first().and_then(|i| i.key.clone()),
                        text: agenda
                            .overdue
                            .first()
                            .map(|i| i.name.clone())
                            .unwrap_or_default(),
                    },
                    CardBody::Ready {
                        count: agenda.today.len(),
                        key: agenda.today.first().and_then(|i| i.key.clone()),
                        text: agenda
                            .today
                            .first()
                            .map(|i| {
                                let when = format::due_label(i.due_at, now, offset);
                                if when.contains(':') {
                                    format!("{} · {when}", i.name)
                                } else {
                                    i.name.clone()
                                }
                            })
                            .unwrap_or_default(),
                    },
                )
            }
            Phase::Failed(_) => (CardBody::Failed, CardBody::Failed),
            Phase::Loading => (CardBody::Loading, CardBody::Loading),
        };
        let replies = match self.feed.read(cx).phase() {
            Phase::Ready { data, .. } => CardBody::Ready {
                count: data.replies.len(),
                key: None,
                text: data
                    .replies
                    .first()
                    .map(|r| format!("{} {}", r.actor, reply_text(r)))
                    .unwrap_or_default(),
            },
            Phase::Failed(_) => CardBody::Failed,
            Phase::Loading => CardBody::Loading,
        };
        let go = |view: &Entity<Self>, route: Route| {
            let view = view.clone();
            move |_: &ClickEvent, _: &mut Window, cx: &mut App| {
                view.update(cx, |this, cx| this.open(route.clone(), cx))
            }
        };
        let view = cx.entity();
        div()
            .flex()
            .gap(px(16.))
            .mb(px(24.))
            .child(self.card(
                t,
                "card-overdue",
                cat::HOME_SECTIONS_OVERDUE,
                true,
                overdue,
                go(&view, Route::MyWork),
            ))
            .child(self.card(
                t,
                "card-today",
                cat::HOME_SECTIONS_TODAY,
                false,
                today,
                go(&view, Route::MyWork),
            ))
            .child(self.card(
                t,
                "card-replies",
                copy::CARD_REPLIES,
                false,
                replies,
                go(&view, Route::Inbox),
            ))
    }

    fn section_header(
        &self,
        t: Theme,
        title: &'static str,
        action: Option<(&'static str, &'static str, Route)>,
        cx: &mut Context<Self>,
    ) -> impl IntoElement {
        let view = cx.entity();
        div()
            .flex()
            .items_center()
            .justify_between()
            .h(px(22.))
            .mb(px(8.))
            .text_size(px(13.))
            .line_height(px(18.))
            .font_weight(FontWeight::SEMIBOLD)
            .text_color(t.muted())
            .child(title)
            .when_some(action, |d, (id, label, route)| {
                d.child(
                    link(id, label)
                        .font_weight(FontWeight::MEDIUM)
                        .text_color(t.accent())
                        .cursor_pointer()
                        .tab_index(0)
                        .focus_visible(move |s| s.text_decoration_1())
                        .on_click(move |_, _, cx| {
                            view.update(cx, |this, cx| this.open(route.clone(), cx))
                        })
                        .child(label),
                )
            })
    }

    /// A section that could not load: the line and "Thử lại".
    fn section_error(
        &self,
        t: Theme,
        id: &'static str,
        retry: impl Fn(&mut App) + 'static,
    ) -> AnyElement {
        div()
            .id(id)
            .role(Role::Alert)
            .aria_label(cat::HOME_SECTION_ERROR)
            .test_support()
            .flex()
            .items_center()
            .justify_between()
            .gap(px(12.))
            .px(px(16.))
            .py(px(14.))
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .text_color(t.muted())
                    .child(cat::HOME_SECTION_ERROR),
            )
            .child(
                Button::new((id, 9u32), cat::HOME_RETRY)
                    .small()
                    .on_click(move |_, _, cx| retry(cx)),
            )
            .into_any_element()
    }

    fn today_list(&mut self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let retry = {
            let (api, workspace) = (self.api.clone(), self.workspace);
            move |cx: &mut App| queries::my_work(cx, &api, workspace).refetch(cx)
        };
        let body: AnyElement = match self.my_work.read(cx).phase() {
            Phase::Loading => div()
                .id("today-loading")
                .role(Role::Status)
                .aria_label(cat::HOME_LOADING_SECTION)
                .test_support()
                .children((0..4u32).map(|i| {
                    div()
                        .h(px(ROW_HEIGHT))
                        .px(px(16.))
                        .flex()
                        .items_center()
                        .gap(px(12.))
                        .child(
                            Skeleton::new(("today-sk-box", i), 18.)
                                .width(18.)
                                .radius(9.),
                        )
                        .child(
                            div()
                                .flex_1()
                                .flex()
                                .flex_col()
                                .gap(px(6.))
                                .child(Skeleton::new(("today-sk-t", i), 12.).width(260.))
                                .child(Skeleton::new(("today-sk-m", i), 10.).width(150.)),
                        )
                }))
                .into_any_element(),
            Phase::Failed(_) => self.section_error(t, "today-error", retry),
            Phase::Ready { .. } => {
                let len = self.list_len(cx);
                if len == 0 {
                    div()
                        .id("today-empty")
                        .role(Role::Status)
                        .aria_label(cat::HOME_TODAY_EMPTY)
                        .test_support()
                        .h(px(ROW_HEIGHT))
                        .px(px(16.))
                        .flex()
                        .items_center()
                        .text_color(t.muted())
                        .child(cat::HOME_TODAY_EMPTY)
                        .into_any_element()
                } else {
                    let height = px(ROW_HEIGHT * len.min(LIST_ROWS_SHOWN) as f32);
                    div()
                        .id("today-list")
                        .role(Role::List)
                        .aria_label(copy::TODAY_LIST_LABEL)
                        .test_support()
                        .key_context("TodayList")
                        .track_focus(&self.list_focus)
                        .tab_index(0)
                        .focus_visible(move |s| s.bg(t.hover().opacity(0.4)))
                        .on_action(
                            cx.listener(|this, _: &ListDown, _, cx| this.move_selection(true, cx)),
                        )
                        .on_action(
                            cx.listener(|this, _: &ListUp, _, cx| this.move_selection(false, cx)),
                        )
                        .on_action(cx.listener(|this, _: &ListOpen, _, cx| this.open_selected(cx)))
                        .h(height)
                        .child(
                            uniform_list(
                                "today-rows",
                                len,
                                cx.processor(|this, range: std::ops::Range<usize>, _, cx| {
                                    range.map(|i| this.today_row(i, cx)).collect::<Vec<_>>()
                                }),
                            )
                            .track_scroll(&self.scroll)
                            .size_full(),
                        )
                        .into_any_element()
                }
            }
        };
        div()
            .child(self.section_header(
                t,
                cat::HOME_SECTIONS_TODAY,
                Some(("today-view-all", copy::VIEW_ALL, Route::MyWork)),
                cx,
            ))
            .child(panel(t, "today-panel", copy::TODAY_LIST_LABEL).child(body))
            .into_any_element()
    }

    fn today_row(&mut self, index: usize, cx: &mut Context<Self>) -> AnyElement {
        let t = Theme::of(cx);
        let Some(item) = self.list_item(index, cx) else {
            return div().into_any_element();
        };
        let now = self.deps.now();
        let offset = self.deps.offset;
        let overdue = matches!(
            nx_api::home::classify_due(item.due_at, now, offset),
            nx_api::home::Due::Overdue { .. }
        );
        let board_name = match self.boards.read(cx).phase() {
            Phase::Ready { data, .. } => data
                .iter()
                .find(|b| b.id == item.board_id)
                .map(|b| b.title.clone()),
            _ => None,
        };
        let status = item.status.as_ref().map(|s| {
            let label = if s.label.is_empty() {
                format::bucket_label(s.bucket).to_owned()
            } else {
                s.label.clone()
            };
            (label, bucket_tone(s.bucket))
        });
        let route = Route::Item {
            board: item.board_id,
            item: item.id,
        };
        let key_label = item.key.clone().unwrap_or_else(|| item.name.clone());
        let selected = self.selected == Some(index);
        let open = {
            let route = route.clone();
            cx.listener(move |this, _: &ClickEvent, _, cx| {
                this.selected = Some(index);
                this.open(route.clone(), cx)
            })
        };
        let complete = {
            let route = route.clone();
            cx.listener(move |this, _: &ClickEvent, _, cx| {
                cx.stop_propagation();
                this.open(route.clone(), cx)
            })
        };
        div()
            .id(("today-row", index))
            .w_full()
            .role(Role::ListItem)
            .aria_label(item.name.clone())
            .aria_selected(selected)
            .test_support()
            .relative()
            .flex()
            .items_center()
            .gap(px(12.))
            .h(px(ROW_HEIGHT))
            .px(px(16.))
            .cursor_pointer()
            .when(selected, |d| d.bg(t.selected()))
            .when(!selected, |d| d.hover(move |s| s.bg(t.hover())))
            .on_click(open)
            .when(index > 0, |d| {
                d.child(
                    div()
                        .absolute()
                        .left(px(46.))
                        .right_0()
                        .top_0()
                        .h(px(1.))
                        .bg(t.line()),
                )
            })
            .child(
                div()
                    .id(("today-complete", index))
                    .role(Role::Button)
                    .aria_label(copy::fill(copy::COMPLETE_ITEM, &[("key", &key_label)]))
                    .test_support()
                    .flex_none()
                    .size(px(18.))
                    .rounded_full()
                    .border_color(t.line_strong())
                    .border_2()
                    .cursor_pointer()
                    .tab_index(0)
                    .focus_visible(move |s| s.border_color(t.ring()))
                    .on_click(complete),
            )
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .child(
                        div()
                            .text_size(px(13.5))
                            .line_height(px(20.))
                            .font_weight(FontWeight::MEDIUM)
                            .truncate()
                            .child(item.name.clone()),
                    )
                    .child(
                        div()
                            .flex()
                            .gap(px(8.))
                            .text_size(px(12.))
                            .line_height(px(16.))
                            .text_color(t.muted())
                            .when_some(item.key.clone(), |d, key| {
                                d.child(div().font_family(nx_ui::FONT_MONO).child(key))
                            })
                            .when_some(board_name, |d, name| d.child(div().truncate().child(name))),
                    ),
            )
            .when_some(status, |d, (label, tone)| {
                d.child(
                    div()
                        .flex()
                        .items_center()
                        .gap(px(6.))
                        .flex_none()
                        .text_size(px(12.))
                        .font_weight(FontWeight::MEDIUM)
                        .text_color(t.muted())
                        .child(div().size(px(8.)).rounded_full().bg(t.status_dot(tone)))
                        .child(label),
                )
            })
            .child(
                div()
                    .flex_none()
                    .min_w(px(84.))
                    .flex()
                    .justify_end()
                    .whitespace_nowrap()
                    .text_size(px(12.))
                    .text_color(if overdue { t.danger() } else { t.muted() })
                    .when(overdue, |d| d.font_weight(FontWeight::SEMIBOLD))
                    .child(format::due_label(item.due_at, now, offset)),
            )
            .into_any_element()
    }

    fn replies_section(&mut self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let retry = {
            let (api, workspace) = (self.api.clone(), self.workspace);
            move |cx: &mut App| queries::home_feed(cx, &api, workspace).refetch(cx)
        };
        let body: AnyElement = match self.feed.read(cx).phase() {
            Phase::Loading => div()
                .id("replies-loading")
                .role(Role::Status)
                .aria_label(cat::HOME_LOADING_SECTION)
                .test_support()
                .children((0..2u32).map(|i| {
                    div()
                        .flex()
                        .gap(px(12.))
                        .px(px(16.))
                        .py(px(14.))
                        .child(Skeleton::new(("reply-sk-a", i), 32.).width(32.).radius(16.))
                        .child(
                            div()
                                .flex_1()
                                .flex()
                                .flex_col()
                                .gap(px(8.))
                                .child(Skeleton::new(("reply-sk-t", i), 12.))
                                .child(Skeleton::new(("reply-sk-s", i), 10.).width(120.)),
                        )
                }))
                .into_any_element(),
            Phase::Failed(_) => self.section_error(t, "replies-error", retry),
            Phase::Ready { data, .. } if data.replies.is_empty() => div()
                .id("replies-empty")
                .role(Role::Status)
                .aria_label(copy::REPLIES_EMPTY)
                .test_support()
                .px(px(16.))
                .py(px(14.))
                .text_color(t.muted())
                .child(copy::REPLIES_EMPTY)
                .into_any_element(),
            Phase::Ready { data, .. } => {
                let now = self.deps.now();
                let replies = data.replies.clone();
                div()
                    .children(
                        replies
                            .iter()
                            .enumerate()
                            .map(|(i, r)| self.reply_card(t, i, r, now, cx)),
                    )
                    .into_any_element()
            }
        };
        div()
            .child(self.section_header(t, copy::REPLIES_SECTION, None, cx))
            .child(panel(t, "replies-panel", copy::REPLIES_SECTION).child(body))
            .into_any_element()
    }

    fn reply_card(
        &self,
        t: Theme,
        index: usize,
        reply: &Reply,
        now: chrono::DateTime<chrono::Utc>,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let text = reply_text(reply);
        let actor_len = reply.actor.len();
        let line = format!("{} {text}", reply.actor);
        let ago = format::ago_label(reply.created_at, now);
        let sub = match self.place_of(reply, cx) {
            Some(place) => format!("{ago} · {place}"),
            None => ago,
        };
        let request = reply.id;
        let route = reply_route(reply);
        let failure = self.failed.get(&request).copied();
        let approval = reply.kind == ReplyKind::Approval;
        let id = |name: &str| gpui_kit::SharedString::from(format!("{name}-{request}"));
        div()
            .id(id("reply"))
            .role(Role::ListItem)
            .aria_label(line.clone())
            .test_support()
            .relative()
            .flex()
            .gap(px(12.))
            .px(px(16.))
            .py(px(14.))
            .when(index > 0, |d| {
                d.child(
                    div()
                        .absolute()
                        .left(px(16.))
                        .right_0()
                        .top_0()
                        .h(px(1.))
                        .bg(t.line()),
                )
            })
            .child(
                Avatar::new(
                    id("reply-avatar"),
                    reply.actor.clone(),
                    format::person_initials(&reply.actor),
                )
                .size(32.)
                .tone(format::person_tone(reply.actor_id)),
            )
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .text_size(px(13.))
                    .line_height(px(19.))
                    .child(StyledText::new(line).with_highlights([(
                        0..actor_len,
                        HighlightStyle {
                            font_weight: Some(FontWeight::SEMIBOLD),
                            ..Default::default()
                        },
                    )]))
                    .child(
                        div()
                            .text_size(px(12.))
                            .line_height(px(19.))
                            .text_color(t.muted())
                            .child(sub),
                    )
                    .when_some(failure, |d, line| {
                        d.child(
                            div()
                                .id(id("reply-failed"))
                                .role(Role::Alert)
                                .aria_label(line)
                                .test_support()
                                .mt(px(6.))
                                .text_size(px(12.))
                                .line_height(px(16.))
                                .text_color(t.danger())
                                .child(line),
                        )
                    })
                    .child(
                        div()
                            .flex()
                            .gap(px(8.))
                            .mt(px(10.))
                            .when(approval, |d| {
                                d.child(
                                    Button::new(id("approve"), cat::HOME_REPLIES_APPROVE_ACTION)
                                        .primary()
                                        .small()
                                        .on_click(cx.listener(move |this, _, _, cx| {
                                            this.decide(request, Decision::Approve, cx)
                                        })),
                                )
                                .child(
                                    Button::new(id("changes"), cat::HOME_REPLIES_CHANGES_ACTION)
                                        .small()
                                        .on_click(cx.listener(move |this, _, _, cx| {
                                            this.decide(request, Decision::Reject, cx)
                                        })),
                                )
                            })
                            .when(!approval, |d| {
                                d.child(
                                    Button::new(id("reply-open"), cat::HOME_REPLIES_REPLY_ACTION)
                                        .small()
                                        .on_click(cx.listener(move |this, _, _, cx| {
                                            this.open(route.clone(), cx)
                                        })),
                                )
                            }),
                    ),
            )
            .into_any_element()
    }

    fn recent_section(&mut self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let retry = {
            let (api, workspace) = (self.api.clone(), self.workspace);
            move |cx: &mut App| {
                queries::recent_boards(cx, &api, workspace).refetch(cx);
                queries::boards(cx, &api, workspace).refetch(cx);
            }
        };
        let phases = (self.recents.read(cx).phase(), self.boards.read(cx).phase());
        let body: AnyElement = match phases {
            (Phase::Failed(_), _) | (_, Phase::Failed(_)) => {
                self.section_error(t, "recents-error", retry)
            }
            (Phase::Loading, _) | (_, Phase::Loading) => div()
                .id("recents-loading")
                .role(Role::Status)
                .aria_label(cat::HOME_LOADING_SECTION)
                .test_support()
                .children((0..2u32).map(|i| {
                    div()
                        .px(px(16.))
                        .py(px(12.))
                        .flex()
                        .flex_col()
                        .gap(px(8.))
                        .child(Skeleton::new(("recent-sk-t", i), 12.).width(180.))
                        .child(Skeleton::new(("recent-sk-s", i), 10.).width(120.))
                        .child(Skeleton::new(("recent-sk-p", i), 4.).radius(2.))
                }))
                .into_any_element(),
            _ => {
                let rows = self.recent_rows(cx);
                if rows.is_empty() {
                    div()
                        .id("recents-empty")
                        .role(Role::Status)
                        .aria_label(copy::BOARDS_EMPTY)
                        .test_support()
                        .px(px(16.))
                        .py(px(14.))
                        .text_color(t.muted())
                        .child(copy::BOARDS_EMPTY)
                        .into_any_element()
                } else {
                    let progress: Vec<Option<nx_api::home::Progress>> = rows
                        .iter()
                        .map(|r| {
                            let space = r.space_id?;
                            match self.progress.get(&space)?.read(cx).phase() {
                                Phase::Ready { data, .. } => data.boards.get(&r.id).copied(),
                                _ => None,
                            }
                        })
                        .collect();
                    div()
                        .children(
                            rows.into_iter()
                                .zip(progress)
                                .enumerate()
                                .map(|(i, (row, p))| self.recent_row(t, i, row, p, cx)),
                        )
                        .into_any_element()
                }
            }
        };
        div()
            .mt(px(24.))
            .child(self.section_header(t, copy::RECENT_BOARDS, None, cx))
            .child(panel(t, "recents-panel", copy::RECENT_BOARDS).child(body))
            .into_any_element()
    }

    fn recent_row(
        &self,
        t: Theme,
        index: usize,
        row: RecentRow,
        progress: Option<nx_api::home::Progress>,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let board = row.id;
        let sub = match (row.space_name.as_deref(), progress) {
            (Some(space), Some(p)) => format!(
                "{space} · {}",
                copy::fill(
                    copy::BOARD_PROGRESS,
                    &[
                        ("done", &p.done.to_string()),
                        ("total", &p.total.to_string())
                    ]
                )
            ),
            (Some(space), None) => space.to_owned(),
            (None, Some(p)) => copy::fill(
                copy::BOARD_PROGRESS,
                &[
                    ("done", &p.done.to_string()),
                    ("total", &p.total.to_string()),
                ],
            ),
            (None, None) => String::new(),
        };
        div()
            .id(("recent-board", index))
            .role(Role::Link)
            .aria_label(row.title.clone())
            .test_support()
            .relative()
            .px(px(16.))
            .py(px(12.))
            .cursor_pointer()
            .tab_index(0)
            .hover(move |s| s.bg(t.hover()))
            .focus_visible(move |s| s.bg(t.selected()))
            .on_click(cx.listener(move |this, _, _, cx| this.open(Route::Board(board), cx)))
            .when(index > 0, |d| {
                d.child(
                    div()
                        .absolute()
                        .left(px(16.))
                        .right_0()
                        .top_0()
                        .h(px(1.))
                        .bg(t.line()),
                )
            })
            .child(
                div()
                    .text_size(px(13.5))
                    .line_height(px(18.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .truncate()
                    .child(row.title),
            )
            .when(!sub.is_empty(), |d| {
                d.child(
                    div()
                        .text_size(px(12.))
                        .line_height(px(18.))
                        .text_color(t.muted())
                        .truncate()
                        .child(sub),
                )
            })
            .when_some(progress.filter(|p| p.total > 0), |d, p| {
                d.child(
                    div()
                        .mt(px(8.))
                        .h(px(4.))
                        .rounded(px(2.))
                        .bg(t.hover())
                        .overflow_hidden()
                        .child(
                            div()
                                .h_full()
                                .rounded(px(2.))
                                .bg(t.accent())
                                .w(relative((p.done as f32 / p.total as f32).clamp(0., 1.))),
                        ),
                )
            })
            .into_any_element()
    }
}

enum CardBody {
    Loading,
    Failed,
    Ready {
        count: usize,
        key: Option<String>,
        text: String,
    },
}

fn panel(t: Theme, id: &'static str, label: &'static str) -> Stateful<Div> {
    div()
        .id(id)
        .role(Role::Group)
        .aria_label(label)
        .rounded(px(12.))
        .border_1()
        .border_color(t.line())
        .bg(t.surface())
        .overflow_hidden()
}

fn bucket_tone(bucket: nx_api::home::Bucket) -> StatusTone {
    use nx_api::home::Bucket::*;
    match bucket {
        Todo => StatusTone::Todo,
        Doing => StatusTone::Doing,
        Review => StatusTone::Review,
        Done => StatusTone::Done,
    }
}

impl Render for HomeView {
    fn render(&mut self, window: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let narrow = window.viewport_size().width < px(1180.);
        let left = self.today_list(t, cx);
        let replies = self.replies_section(t, cx);
        let recents = self.recent_section(t, cx);
        let right = div()
            .when(!narrow, |d| d.w(px(360.)).flex_none())
            .when(narrow, |d| d.w_full())
            .child(replies)
            .child(recents);
        div()
            .id("home")
            .role(Role::Group)
            .aria_label(cat::NAV_HOME)
            .test_support()
            .flex_1()
            .min_h_0()
            .overflow_y_scroll()
            .px(px(32.))
            .pt(px(28.))
            .child(
                div()
                    .max_w(px(1060.))
                    .pb(px(28.))
                    .child(self.header(t, cx))
                    .child(self.cards(t, cx))
                    .child(
                        div()
                            .flex()
                            .gap(px(24.))
                            .items_start()
                            .when(narrow, |d| d.flex_col())
                            .child(
                                div()
                                    .flex_1()
                                    .min_w_0()
                                    .when(narrow, |d| d.w_full())
                                    .child(left),
                            )
                            .child(right),
                    ),
            )
    }
}

/// Used by the shell to build Home for a workspace.
pub fn new_view(
    api: Api,
    workspace: Uuid,
    workspace_name: String,
    user_name: String,
    account_id: Option<Uuid>,
    deps: Deps,
    cx: &mut App,
) -> Entity<HomeView> {
    cx.new(|cx| {
        HomeView::new(
            api,
            workspace,
            workspace_name,
            user_name,
            account_id,
            deps,
            cx,
        )
    })
}
