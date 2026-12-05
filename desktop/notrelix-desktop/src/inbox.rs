//! Inbox: the person's notifications of one workspace. A list on the left (grouped by day, filtered by the tabs) and
//! the notification open on the right, with what can be done to it: mark it read or unread, snooze it, mark it done,
//! open the work it is about, and, for an approval request still waiting, approve it or send it back.
//!
//! Everything reads through the query cache. Writes are optimistic: the row changes at once, a refused write puts it
//! back with a line saying so, and either way the keys the web refreshes after an inbox write are refreshed. The list is
//! virtual (`gpui::list`): only the rows in view are drawn.
use crate::{
    ListDown, ListUp, chat_state, copy, deps::Deps, format, inbox_catalog as cat, queries,
    route::Route,
};
use chrono::{
    DateTime, Datelike, Duration, FixedOffset, NaiveTime, TimeZone, Timelike, Utc, Weekday,
};
use gpui_kit::{
    AnyElement, App, AppContext, Context, Entity, EventEmitter, FocusHandle, FontWeight,
    InteractiveElement, IntoElement, ListAlignment, ListState, ParentElement, Render, Role,
    StatefulInteractiveElement, Styled, Window, base::TestSupportExt, div, list,
    prelude::FluentBuilder, px,
};
use nx_api::{
    Api, ApiError, ErrorKind,
    cache::{Key, Phase, Query, QueryCache},
    home::{Decision, InboxSummary},
    inbox::{ApprovalStatus, Entry, Filter, Inbox, Kind, TargetKind},
    keys,
};
use nx_ui::{Avatar, Button, Chip, Dismiss, PopoverShell, Skeleton, Theme, icon};
use std::collections::HashMap;
use uuid::Uuid;

/// What Inbox asks of the shell.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum InboxEvent {
    Open(Route),
}

// ─── Pure helpers ───────────────────────────────────────────────────────────────────────────────────────────────

/// When a snoozed notification comes back, as the menu offers it.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Snooze {
    Hour,
    Tomorrow,
    NextWeek,
}

impl Snooze {
    pub const ALL: [Snooze; 3] = [Self::Hour, Self::Tomorrow, Self::NextWeek];

    pub fn label(self) -> &'static str {
        match self {
            Self::Hour => cat::INBOX_READ_SNOOZE_OPTIONS_HOUR,
            Self::Tomorrow => cat::INBOX_READ_SNOOZE_OPTIONS_TOMORROW,
            Self::NextWeek => cat::INBOX_READ_SNOOZE_OPTIONS_NEXT_WEEK,
        }
    }
}

/// The moment a choice stands for: an hour from now, 08:00 tomorrow, or 08:00 next Monday, in the person's own day.
pub fn snooze_until(choice: Snooze, now: DateTime<Utc>, offset: FixedOffset) -> DateTime<Utc> {
    let local = now.with_timezone(&offset);
    let morning = NaiveTime::from_hms_opt(8, 0, 0).unwrap_or(NaiveTime::MIN);
    let at = |days: i64| {
        let date = local.date_naive() + Duration::days(days);
        offset
            .from_local_datetime(&date.and_time(morning))
            .single()
            .map_or(now + Duration::days(days), |t| t.with_timezone(&Utc))
    };
    match choice {
        Snooze::Hour => now + Duration::hours(1),
        Snooze::Tomorrow => at(1),
        Snooze::NextWeek => {
            // The Monday after today, never today.
            let ahead = match local.weekday() {
                Weekday::Mon => 7,
                day => i64::from(7 - day.num_days_from_monday()),
            };
            at(ahead)
        }
    }
}

/// The time on a row: "vừa xong", "12 phút", "2 giờ", then the clock time of today, "Hôm qua", or the date.
pub fn when_label(at: DateTime<Utc>, now: DateTime<Utc>, offset: FixedOffset) -> String {
    let (day, today) = (
        at.with_timezone(&offset).date_naive(),
        now.with_timezone(&offset).date_naive(),
    );
    let ago = now - at;
    if day == today {
        if ago < Duration::minutes(1) {
            return cat::INBOX_TIME_NOW.to_owned();
        }
        if ago < Duration::hours(1) {
            return copy::fill(
                cat::INBOX_TIME_MINUTES,
                &[("count", &ago.num_minutes().to_string())],
            );
        }
        if ago < Duration::hours(3) {
            return copy::fill(
                cat::INBOX_TIME_HOURS,
                &[("count", &ago.num_hours().to_string())],
            );
        }
        let local = at.with_timezone(&offset);
        return format!("{:02}:{:02}", local.hour(), local.minute());
    }
    if (today - day).num_days() == 1 {
        return cat::INBOX_DAYS_YESTERDAY.to_owned();
    }
    let local = at.with_timezone(&offset);
    format!("{:02}/{:02}", local.day(), local.month())
}

/// One row of the list.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Row {
    Day(String),
    Entry(Uuid),
}

/// The visible entries with a divider at each new day.
pub fn rows(entries: &[&Entry], now: DateTime<Utc>, offset: FixedOffset) -> Vec<Row> {
    let mut rows = Vec::with_capacity(entries.len() + 2);
    let mut last = None;
    for entry in entries {
        let day = entry.created_at.with_timezone(&offset).date_naive();
        if last != Some(day) {
            rows.push(Row::Day(chat_state::day_label(
                entry.created_at,
                now,
                offset,
                cat::INBOX_DAYS_TODAY,
                cat::INBOX_DAYS_YESTERDAY,
            )));
            last = Some(day);
        }
        rows.push(Row::Entry(entry.id));
    }
    rows
}

/// The first line of a row: who (or what) in bold, then what happened. A notification of a kind this version does not
/// know has no bold part and says the catalog's plain line.
pub fn headline(entry: &Entry) -> (String, String) {
    let actor = entry
        .actor
        .as_ref()
        .map(|a| a.name.clone())
        .unwrap_or_default();
    let item = entry
        .target
        .key
        .clone()
        .filter(|k| !k.is_empty())
        .unwrap_or_else(|| entry.target.title.clone());
    let (subject, verb) = match entry.kind {
        Kind::ApprovalRequested => (actor, cat::INBOX_VERB_APPROVAL),
        Kind::ApprovalApproved => (actor, cat::INBOX_VERB_APPROVAL_APPROVED),
        Kind::ApprovalRejected => (actor, cat::INBOX_VERB_APPROVAL_REJECTED),
        Kind::Mention | Kind::ChatMention => (actor, cat::INBOX_VERB_MENTION),
        Kind::Assigned => (actor, cat::INBOX_VERB_ASSIGNED),
        Kind::FollowedStatus => (actor, cat::INBOX_VERB_FOLLOWED_STATUS),
        Kind::FollowedComment => (actor, cat::INBOX_VERB_FOLLOWED_COMMENT),
        Kind::FollowedAssignee => (actor, cat::INBOX_VERB_FOLLOWED_ASSIGNEE),
        Kind::CommentReply => (actor, cat::INBOX_VERB_COMMENT_REPLY),
        Kind::Nudge => (actor, cat::INBOX_VERB_NUDGE),
        Kind::ChatDirect => (actor, cat::INBOX_VERB_CHAT_DIRECT),
        Kind::ChatThread => (actor, cat::INBOX_VERB_CHAT_THREAD),
        Kind::ChatBroadcast => (actor, cat::INBOX_VERB_CHAT_BROADCAST),
        Kind::Overdue => (item, cat::INBOX_VERB_OVERDUE),
        Kind::DueTomorrow => (item, cat::INBOX_VERB_DUE_TOMORROW),
        Kind::DueReminder => (item, cat::INBOX_VERB_DUE_REMINDER),
        _ => (String::new(), cat::INBOX_FEED_SYSTEM_PLAIN),
    };
    (subject, verb.to_owned())
}

/// The second line of a row: what it is about, with the quoted words when there are some.
pub fn detail_line(entry: &Entry) -> String {
    let title = entry.target.title.as_str();
    match (&entry.excerpt, title.is_empty()) {
        (Some(words), false) => format!("{title}: “{words}”"),
        (Some(words), true) => format!("“{words}”"),
        (None, _) => [Some(title), entry.target.key.as_deref()]
            .into_iter()
            .flatten()
            .filter(|s| !s.is_empty())
            .collect::<Vec<_>>()
            .join(" · "),
    }
}

fn failure_line(error: &ApiError) -> &'static str {
    match error.kind {
        ErrorKind::Conflict | ErrorKind::NotFound => copy::DECISION_CONFLICT,
        ErrorKind::Forbidden => copy::DECISION_FORBIDDEN,
        _ => copy::DECISION_FAILED,
    }
}

fn route_of(entry: &Entry) -> Option<Route> {
    let id = entry.target.id?;
    match entry.target.kind {
        TargetKind::Item => Some(Route::Item {
            board: entry.target.board_id?,
            item: id,
        }),
        TargetKind::Doc => Some(Route::Doc(id)),
        TargetKind::Board => Some(Route::Board(id)),
        TargetKind::Chat => Some(Route::Chat),
    }
}

// ─── The view ───────────────────────────────────────────────────────────────────────────────────────────────────

pub struct InboxView {
    api: Api,
    deps: Deps,
    workspace: Uuid,
    account: Option<Uuid>,
    inbox: Query<Inbox>,
    boards: Query<Vec<nx_api::home::Board>>,
    filter: Filter,
    selected: Option<Uuid>,
    list: ListState,
    /// The rows the list was last told about, so it is told again only when they change.
    shown: Vec<Row>,
    snooze_open: bool,
    /// The line a refused write left on the open notification.
    failed: HashMap<Uuid, &'static str>,
    focus: FocusHandle,
    menu_focus: FocusHandle,
}

impl EventEmitter<InboxEvent> for InboxView {}

impl InboxView {
    pub fn new(
        api: Api,
        workspace: Uuid,
        account: Option<Uuid>,
        deps: Deps,
        cx: &mut Context<Self>,
    ) -> Self {
        let inbox = queries::inbox(cx, &api, workspace);
        let boards = queries::boards(cx, &api, workspace);
        cx.observe(&inbox.entity, |this, _, cx| {
            this.sync(cx);
            cx.notify();
        })
        .detach();
        cx.observe(&boards.entity, |_, _, cx| cx.notify()).detach();
        let mut view = Self {
            api,
            deps,
            workspace,
            account,
            inbox,
            boards,
            filter: Filter::All,
            selected: None,
            list: ListState::new(0, ListAlignment::Top, px(240.)),
            shown: Vec::new(),
            snooze_open: false,
            failed: HashMap::new(),
            focus: cx.focus_handle(),
            menu_focus: cx.focus_handle(),
        };
        view.sync(cx);
        view
    }

    // ─── State the tests and the shell read ─────────────────────────────────────────────────────────────────────

    pub fn selected(&self) -> Option<Uuid> {
        self.selected
    }

    pub fn filter(&self) -> Filter {
        self.filter
    }

    pub fn focus_handle(&self) -> FocusHandle {
        self.focus.clone()
    }

    pub fn failure_of(&self, entry: Uuid) -> Option<&'static str> {
        self.failed.get(&entry).copied()
    }

    /// The rows the list shows now.
    pub fn rows(&self) -> &[Row] {
        &self.shown
    }

    fn entries(&self, cx: &App) -> Option<Inbox> {
        match self.inbox.read(cx).phase() {
            Phase::Ready { data, .. } => Some(data.clone()),
            _ => None,
        }
    }

    pub fn entry(&self, id: Uuid, cx: &App) -> Option<Entry> {
        self.entries(cx)?.get(id).cloned()
    }

    /// Tells the list about the rows the current data and filter produce, and keeps the selection on something that
    /// is still shown.
    fn sync(&mut self, cx: &App) {
        let now = self.deps.now();
        let Some(inbox) = self.entries(cx) else {
            if !self.shown.is_empty() {
                self.list.splice(0..self.shown.len(), 0);
                self.shown.clear();
            }
            return;
        };
        let visible = inbox.visible(self.filter);
        let next = rows(&visible, now, self.deps.offset);
        if self
            .selected
            .is_some_and(|id| !visible.iter().any(|e| e.id == id))
        {
            self.selected = None;
        }
        if next != self.shown {
            self.list.splice(0..self.shown.len(), next.len());
            self.shown = next;
        }
    }

    // ─── Actions ────────────────────────────────────────────────────────────────────────────────────────────────

    pub fn set_filter(&mut self, filter: Filter, cx: &mut Context<Self>) {
        self.filter = filter;
        self.sync(cx);
        cx.notify();
    }

    /// Opens a notification in the preview without marking it read (what a proof screenshot needs).
    pub fn show(&mut self, id: Uuid, cx: &mut Context<Self>) {
        self.selected = Some(id);
        cx.notify();
    }

    pub fn select(&mut self, id: Uuid, cx: &mut Context<Self>) {
        self.selected = Some(id);
        self.snooze_open = false;
        if let Some(index) = self.shown.iter().position(|r| *r == Row::Entry(id)) {
            self.list.scroll_to_reveal_item(index);
        }
        if self.entry(id, cx).is_some_and(|e| e.unread) {
            self.set_read(id, true, cx);
        }
        cx.notify();
    }

    fn move_selection(&mut self, down: bool, cx: &mut Context<Self>) {
        let Some(inbox) = self.entries(cx) else {
            return;
        };
        if let Some(next) = inbox.neighbour(self.filter, self.selected, down) {
            self.select(next, cx);
        }
    }

    /// The keys a write to the inbox refreshes: the list and the badges.
    fn inbox_keys(&self) -> Vec<Key> {
        let mut keys = vec![keys::inbox(self.workspace)];
        keys.extend(self.account.map(keys::inbox_summary));
        keys
    }

    fn badge_rollbacks(&self, delta: i32, cx: &mut Context<Self>) -> Vec<nx_api::cache::Rollback> {
        let Some(account) = self.account else {
            return Vec::new();
        };
        let workspace = self.workspace;
        QueryCache::update::<InboxSummary>(cx, &keys::inbox_summary(account), |s| {
            s.adjust(workspace, delta)
        })
        .into_iter()
        .collect()
    }

    /// Runs one inbox write: the change is already on screen, a refusal rolls it back and says why.
    fn write(
        &mut self,
        entry: Uuid,
        rollbacks: Vec<nx_api::cache::Rollback>,
        call: impl std::future::Future<Output = Result<(), ApiError>> + 'static,
        invalidate: Vec<Key>,
        cx: &mut Context<Self>,
    ) {
        self.failed.remove(&entry);
        let view = cx.entity().downgrade();
        QueryCache::mutate(
            cx,
            Box::pin(call),
            rollbacks,
            invalidate,
            move |result, cx| {
                if let (Err(error), Some(view)) = (result, view.upgrade()) {
                    view.update(cx, |this, cx| {
                        this.failed.insert(entry, failure_line(&error));
                        cx.notify();
                    });
                }
            },
        );
        self.sync(cx);
        cx.notify();
    }

    /// Marks one notification read or unread.
    pub fn set_read(&mut self, id: Uuid, read: bool, cx: &mut Context<Self>) {
        let Some(current) = self.entry(id, cx) else {
            return;
        };
        if current.unread == !read {
            // Already as asked.
        }
        let mut rollbacks: Vec<_> =
            QueryCache::update::<Inbox>(cx, &keys::inbox(self.workspace), |i| {
                i.set_unread(id, !read)
            })
            .into_iter()
            .collect();
        if current.unread == read {
            rollbacks.extend(self.badge_rollbacks(if read { -1 } else { 1 }, cx));
        }
        let (api, workspace) = (self.api.clone(), self.workspace);
        let keys = self.inbox_keys();
        self.write(
            id,
            rollbacks,
            async move { api.inbox_mark(workspace, id, read).await },
            keys,
            cx,
        );
    }

    pub fn toggle_read(&mut self, cx: &mut Context<Self>) {
        if let Some(entry) = self.selected.and_then(|id| self.entry(id, cx)) {
            self.set_read(entry.id, entry.unread, cx);
        }
    }

    /// Takes the notification off the list (done or snoozed) and moves to its neighbour.
    fn leave(&mut self, id: Uuid, cx: &mut Context<Self>) -> Vec<nx_api::cache::Rollback> {
        let was_unread = self.entry(id, cx).is_some_and(|e| e.unread);
        let next = self
            .entries(cx)
            .and_then(|i| i.neighbour(self.filter, Some(id), true))
            .filter(|n| *n != id);
        let mut rollbacks: Vec<_> =
            QueryCache::update::<Inbox>(cx, &keys::inbox(self.workspace), |i| i.remove(id))
                .into_iter()
                .collect();
        if was_unread {
            rollbacks.extend(self.badge_rollbacks(-1, cx));
        }
        self.selected = next;
        self.snooze_open = false;
        rollbacks
    }

    /// "Đã xử lý": the notification moves to the done list.
    pub fn mark_done(&mut self, cx: &mut Context<Self>) {
        let Some(id) = self.selected else { return };
        let rollbacks = self.leave(id, cx);
        let (api, workspace) = (self.api.clone(), self.workspace);
        let keys = self.inbox_keys();
        self.write(
            id,
            rollbacks,
            async move { api.inbox_done(workspace, id).await },
            keys,
            cx,
        );
    }

    /// "Nhắc lại sau": the notification leaves the list and comes back at the chosen time.
    pub fn snooze(&mut self, choice: Snooze, cx: &mut Context<Self>) {
        let Some(id) = self.selected else { return };
        let until = snooze_until(choice, self.deps.now(), self.deps.offset);
        let rollbacks = self.leave(id, cx);
        let (api, workspace) = (self.api.clone(), self.workspace);
        let keys = self.inbox_keys();
        self.write(
            id,
            rollbacks,
            async move { api.inbox_snooze(workspace, id, until).await },
            keys,
            cx,
        );
    }

    /// "Đánh dấu tất cả đã đọc".
    pub fn mark_all_read(&mut self, cx: &mut Context<Self>) {
        let unread = self.entries(cx).map_or(0, |i| i.count(Filter::Unread)) as i32;
        let mut rollbacks: Vec<_> =
            QueryCache::update::<Inbox>(cx, &keys::inbox(self.workspace), |i| i.mark_all_read())
                .into_iter()
                .collect();
        rollbacks.extend(self.badge_rollbacks(-unread, cx));
        let (api, workspace) = (self.api.clone(), self.workspace);
        let keys = self.inbox_keys();
        self.write(
            Uuid::nil(),
            rollbacks,
            async move { api.inbox_read_all(workspace).await },
            keys,
            cx,
        );
    }

    /// Approves the request of the open notification, or sends it back. The answer shows at once.
    pub fn decide(&mut self, decision: Decision, cx: &mut Context<Self>) {
        let Some(entry) = self.selected.and_then(|id| self.entry(id, cx)) else {
            return;
        };
        let Some(approval) = entry.approval.filter(|_| entry.awaits_approval()) else {
            return;
        };
        let id = entry.id;
        let status = match decision {
            Decision::Approve => ApprovalStatus::Approved,
            Decision::Reject => ApprovalStatus::Rejected,
        };
        let rollbacks: Vec<_> =
            QueryCache::update::<Inbox>(cx, &keys::inbox(self.workspace), |i| {
                if let Some(e) = i.items.iter_mut().find(|e| e.id == id) {
                    e.approval = e.approval.map(|a| nx_api::inbox::Approval { status, ..a });
                }
            })
            .into_iter()
            .collect();
        let (api, workspace) = (self.api.clone(), self.workspace);
        let keys = keys::feed_write_scope(self.account, workspace);
        self.write(
            id,
            rollbacks,
            async move {
                api.decide_approval(workspace, approval.request_id, decision)
                    .await
            },
            keys,
            cx,
        );
    }

    /// "Mở công việc".
    pub fn open_target(&mut self, cx: &mut Context<Self>) {
        if let Some(route) = self
            .selected
            .and_then(|id| self.entry(id, cx))
            .as_ref()
            .and_then(route_of)
        {
            cx.emit(InboxEvent::Open(route));
        }
    }

    fn board_name(&self, board: Option<Uuid>, cx: &App) -> Option<String> {
        let board = board?;
        match self.boards.read(cx).phase() {
            Phase::Ready { data, .. } => data
                .iter()
                .find(|b| b.id == board)
                .and_then(|b| b.space_name.clone()),
            _ => None,
        }
    }
}

// ─── Drawing ────────────────────────────────────────────────────────────────────────────────────────────────────

fn tool_button(
    t: Theme,
    id: &'static str,
    label: &str,
    name: &'static str,
    on_click: impl Fn(&gpui_kit::ClickEvent, &mut Window, &mut App) + 'static,
) -> impl IntoElement {
    div()
        .id(id)
        .role(Role::Button)
        .aria_label(label.to_owned())
        .test_support()
        .flex()
        .items_center()
        .justify_center()
        .flex_none()
        .size(px(28.))
        .rounded(px(7.))
        .cursor_pointer()
        .tab_index(0)
        .hover(move |s| s.bg(t.hover()))
        .focus_visible(move |s| s.bg(t.hover()).border_1().border_color(t.ring()))
        .on_click(on_click)
        .child(icon(name, 16., t.muted()))
}

impl InboxView {
    fn tabs(&self, t: Theme, cx: &mut Context<Self>) -> impl IntoElement {
        let inbox = self.entries(cx);
        let unread = inbox.as_ref().map_or(0, |i| i.count(Filter::Unread));
        div()
            .id("inbox-tabs")
            .role(Role::Group)
            .aria_label(cat::INBOX_LIST_LABEL)
            .test_support()
            .flex()
            .gap(px(6.))
            .flex_none()
            .px(px(20.))
            .pb(px(10.))
            .children(Filter::ALL.into_iter().map(|filter| {
                let label = match filter {
                    Filter::All => cat::INBOX_TABS_ALL,
                    Filter::Unread => copy::INBOX_TAB_UNREAD,
                    Filter::Mention => cat::INBOX_TABS_MENTION,
                    Filter::Approval => copy::INBOX_TAB_APPROVAL,
                };
                let id = match filter {
                    Filter::All => "inbox-tab-all",
                    Filter::Unread => "inbox-tab-unread",
                    Filter::Mention => "inbox-tab-mention",
                    Filter::Approval => "inbox-tab-approval",
                };
                let count = (filter == Filter::Unread && unread > 0).then_some(unread);
                div().flex().items_center().gap(px(6.)).child(
                    Chip::new(id, label)
                        .outlined()
                        .selected(self.filter == filter)
                        .count(count.map(|n| n.to_string()))
                        .on_click(cx.listener(move |this, _, _, cx| this.set_filter(filter, cx))),
                )
            }))
            .child(div().w(px(0.)))
            .text_color(t.muted())
    }

    fn row(
        &self,
        row: &Row,
        inbox: &Inbox,
        t: Theme,
        view: &gpui_kit::WeakEntity<Self>,
    ) -> AnyElement {
        let now = self.deps.now();
        match row {
            Row::Day(label) => div()
                .id(gpui_kit::SharedString::from(format!("day-{label}")))
                .flex_none()
                .px(px(20.))
                .pt(px(12.))
                .pb(px(6.))
                .border_t_1()
                .border_color(t.line())
                .text_size(px(12.))
                .line_height(px(16.))
                .font_weight(FontWeight::SEMIBOLD)
                .text_color(t.muted())
                .child(label.clone())
                .into_any_element(),
            Row::Entry(id) => {
                let Some(entry) = inbox.get(*id) else {
                    return div().into_any_element();
                };
                let selected = self.selected == Some(*id);
                let (subject, verb) = headline(entry);
                let weak = view.clone();
                let id = *id;
                let name = entry
                    .actor
                    .as_ref()
                    .map(|a| a.name.clone())
                    .unwrap_or_default();
                let unread = entry.unread;
                let label = format!(
                    "{}{} {}",
                    if unread { cat::INBOX_UNREAD } else { "" },
                    subject,
                    verb
                );
                div()
                    .id(gpui_kit::SharedString::from(format!("inbox-row-{id}")))
                    .role(Role::ListItem)
                    .aria_label(label)
                    .aria_selected(selected)
                    .test_support()
                    .flex()
                    .gap(px(12.))
                    .flex_none()
                    .w_full()
                    .pl(px(12.))
                    .pr(px(20.))
                    .py(px(12.))
                    .border_l(px(4.))
                    .border_color(if selected {
                        t.accent()
                    } else {
                        gpui_kit::transparent_black()
                    })
                    .when(selected, |d| d.bg(t.selected()))
                    .when(!selected, |d| d.hover(move |s| s.bg(t.hover())))
                    .cursor_pointer()
                    .on_click(move |_, _, cx| {
                        weak.update(cx, |this, cx| this.select(id, cx)).ok();
                    })
                    .child(actor_mark(entry, &name, 32., t))
                    .child(
                        div()
                            .flex_1()
                            .min_w_0()
                            .child(
                                div()
                                    .flex()
                                    .justify_between()
                                    .gap(px(8.))
                                    .text_size(px(13.))
                                    .line_height(px(18.))
                                    .child(
                                        div()
                                            .flex()
                                            .gap(px(4.))
                                            .flex_1()
                                            .min_w_0()
                                            .child(
                                                div()
                                                    .flex_none()
                                                    .font_weight(if unread {
                                                        FontWeight::SEMIBOLD
                                                    } else {
                                                        FontWeight::MEDIUM
                                                    })
                                                    .child(subject),
                                            )
                                            .child(div().truncate().child(verb)),
                                    )
                                    .child(
                                        div()
                                            .flex_none()
                                            .text_size(px(12.))
                                            .text_color(t.muted())
                                            .child(when_label(
                                                entry.created_at,
                                                now,
                                                self.deps.offset,
                                            )),
                                    ),
                            )
                            .child(
                                div()
                                    .mt(px(2.))
                                    .text_size(px(12.5))
                                    .line_height(px(18.))
                                    .text_color(t.muted())
                                    .line_clamp(2)
                                    .child(detail_line(entry)),
                            ),
                    )
                    .child(if unread {
                        div()
                            .id(gpui_kit::SharedString::from(format!("unread-{id}")))
                            .role(Role::Status)
                            .aria_label(cat::INBOX_UNREAD.trim_end_matches(['.', ' ']).to_owned())
                            .flex_none()
                            .size(px(8.))
                            .mt(px(6.))
                            .rounded_full()
                            .bg(t.accent())
                            .into_any_element()
                    } else {
                        div().flex_none().w(px(8.)).into_any_element()
                    })
                    .into_any_element()
            }
        }
    }

    fn list_column(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let body = match self.inbox.read(cx).phase() {
            Phase::Loading => div()
                .id("inbox-loading")
                .role(Role::Status)
                .aria_label(cat::INBOX_LOADING)
                .test_support()
                .flex()
                .flex_col()
                .gap(px(14.))
                .px(px(20.))
                .py(px(16.))
                .children((0..5u32).map(|i| Skeleton::new(("inbox-sk", i), 36.).radius(8.)))
                .into_any_element(),
            Phase::Failed(_) => self.message(
                t,
                "inbox-error",
                cat::INBOX_ERROR,
                None,
                Some(("inbox-retry", cat::INBOX_RETRY)),
                cx,
            ),
            Phase::Ready { data, .. } => {
                if self.shown.is_empty() {
                    let (title, text) = if data.items.is_empty() {
                        (cat::INBOX_ALL_EMPTY_TITLE, cat::INBOX_ALL_EMPTY_TEXT)
                    } else if self.filter == Filter::Unread {
                        (
                            cat::INBOX_FILTERED_EMPTY_TITLE,
                            cat::INBOX_FILTERED_EMPTY_TEXT,
                        )
                    } else {
                        (cat::INBOX_EMPTY_TITLE, cat::INBOX_EMPTY_TEXT)
                    };
                    self.message(t, "inbox-empty", title, Some(text), None, cx)
                } else {
                    let inbox = data.clone();
                    let shown = self.shown.clone();
                    let weak = cx.entity().downgrade();
                    let this = cx.entity();
                    list(self.list.clone(), move |index, _, cx| {
                        let Some(row) = shown.get(index) else {
                            return div().into_any_element();
                        };
                        this.read(cx).row(row, &inbox, Theme::of(cx), &weak)
                    })
                    .size_full()
                    .into_any_element()
                }
            }
        };
        div()
            .id("inbox-list")
            .role(Role::Group)
            .aria_label(cat::INBOX_LIST_LABEL)
            .test_support()
            .key_context("InboxList")
            .track_focus(&self.focus)
            .on_action(cx.listener(|this, _: &ListUp, _, cx| this.move_selection(false, cx)))
            .on_action(cx.listener(|this, _: &ListDown, _, cx| this.move_selection(true, cx)))
            .flex()
            .flex_col()
            .flex_none()
            .w(px(420.))
            .h_full()
            .border_r_1()
            .border_color(t.line())
            .bg(t.page())
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_between()
                    .flex_none()
                    .h(px(56.))
                    .pl(px(20.))
                    .pr(px(12.))
                    .child(
                        div()
                            .text_size(px(17.))
                            .line_height(px(22.))
                            .font_weight(FontWeight::SEMIBOLD)
                            .child(cat::INBOX_TITLE),
                    )
                    .child(
                        Button::new("inbox-read-all", cat::INBOX_MARK_ALL_READ)
                            .ghost()
                            .small()
                            .accent_text()
                            .icon("check-check")
                            .on_click(cx.listener(|this, _, _, cx| this.mark_all_read(cx))),
                    ),
            )
            .child(self.tabs(t, cx))
            .child(div().flex_1().min_h_0().child(body))
            .into_any_element()
    }

    fn message(
        &self,
        t: Theme,
        id: &'static str,
        title: &str,
        text: Option<&str>,
        retry: Option<(&'static str, &'static str)>,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        div()
            .id(id)
            .role(if retry.is_some() {
                Role::Alert
            } else {
                Role::Status
            })
            .aria_label(title.to_owned())
            .test_support()
            .flex()
            .flex_col()
            .items_start()
            .gap(px(6.))
            .px(px(20.))
            .py(px(24.))
            .child(
                div()
                    .text_size(px(14.))
                    .line_height(px(20.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .child(title.to_owned()),
            )
            .when_some(text, |d, text| {
                d.child(
                    div()
                        .text_size(px(13.))
                        .line_height(px(19.))
                        .text_color(t.muted())
                        .child(text.to_owned()),
                )
            })
            .when_some(retry, |d, (id, label)| {
                d.child(
                    div().mt(px(6.)).child(
                        Button::new(id, label)
                            .small()
                            .on_click(cx.listener(|this, _, _, cx| this.inbox.refetch(cx))),
                    ),
                )
            })
            .into_any_element()
    }

    fn preview(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let shell = div()
            .id("inbox-preview")
            .role(Role::Group)
            .aria_label(copy::INBOX_PREVIEW_LABEL)
            .test_support()
            .relative()
            .flex()
            .flex_col()
            .flex_1()
            .min_w_0()
            .h_full()
            .bg(t.page());
        let Some(entry) = self.selected.and_then(|id| self.entry(id, cx)) else {
            let text = match self.inbox.read(cx).phase() {
                Phase::Ready { data, .. } if data.items.is_empty() => cat::INBOX_EMPTY_READ_TITLE,
                _ => copy::INBOX_SELECT_PROMPT,
            };
            return shell
                .child(
                    div()
                        .flex()
                        .flex_1()
                        .items_center()
                        .justify_center()
                        .text_size(px(14.))
                        .text_color(t.muted())
                        .child(text),
                )
                .into_any_element();
        };
        let now = self.deps.now();
        let id = entry.id;
        let (subject, verb) = headline(&entry);
        let name = entry
            .actor
            .as_ref()
            .map(|a| a.name.clone())
            .unwrap_or_default();
        let ago = format::ago_label(entry.created_at, now);
        let place = self.board_name(entry.target.board_id, cx);
        let top_line = match &place {
            Some(place) => format!("{ago} · {place}"),
            None => ago.clone(),
        };
        let route = route_of(&entry);
        let failure = self.failed.get(&id).copied();
        let approval = entry.awaits_approval();
        let answered = entry.approval.filter(|a| {
            a.status != ApprovalStatus::Pending && entry.kind == Kind::ApprovalRequested
        });
        let mono = [entry.target.key.clone(), place.clone()]
            .into_iter()
            .flatten()
            .collect::<Vec<_>>()
            .join(" · ");
        let weak_snooze = cx.entity().downgrade();
        shell
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_between()
                    .flex_none()
                    .h(px(56.))
                    .pl(px(28.))
                    .pr(px(16.))
                    .border_b_1()
                    .border_color(t.line())
                    .child(
                        div()
                            .text_size(px(12.5))
                            .text_color(t.muted())
                            .child(top_line),
                    )
                    .child(
                        div()
                            .flex()
                            .gap(px(2.))
                            .child(tool_button(
                                t,
                                "inbox-toggle-read",
                                if entry.unread {
                                    cat::INBOX_READ_HANDLED
                                } else {
                                    cat::INBOX_READ_MARK_UNREAD
                                },
                                "check",
                                cx.listener(|this, _, _, cx| this.toggle_read(cx)),
                            ))
                            .child(tool_button(
                                t,
                                "inbox-snooze",
                                cat::INBOX_READ_SNOOZE,
                                "clock",
                                cx.listener(|this, _, window, cx| {
                                    this.snooze_open = !this.snooze_open;
                                    if this.snooze_open {
                                        this.menu_focus.focus(window, cx);
                                    }
                                    cx.notify();
                                }),
                            ))
                            .child(tool_button(
                                t,
                                "inbox-done",
                                cat::INBOX_READ_DONE,
                                "archive",
                                cx.listener(|this, _, _, cx| this.mark_done(cx)),
                            ))
                            .when(route.is_some(), |d| {
                                d.child(tool_button(
                                    t,
                                    "inbox-open-target",
                                    cat::INBOX_READ_OPEN_ITEM,
                                    "external-link",
                                    cx.listener(|this, _, _, cx| this.open_target(cx)),
                                ))
                            }),
                    ),
            )
            .child(
                div()
                    .flex()
                    .flex_col()
                    .px(px(28.))
                    .py(px(24.))
                    .child(
                        div()
                            .flex()
                            .items_center()
                            .gap(px(12.))
                            .child(actor_mark(&entry, &name, 40., t))
                            .child(
                                div()
                                    .child(
                                        div().text_size(px(14.)).line_height(px(20.)).child(
                                            div()
                                                .flex()
                                                .gap(px(4.))
                                                .when(!subject.is_empty(), |d| {
                                                    d.child(
                                                        div()
                                                            .font_weight(FontWeight::SEMIBOLD)
                                                            .child(subject),
                                                    )
                                                })
                                                .child(verb),
                                        ),
                                    )
                                    .child(
                                        div().text_size(px(12.5)).text_color(t.muted()).child(ago),
                                    ),
                            ),
                    )
                    .child(
                        div()
                            .mt(px(20.))
                            .text_size(px(22.))
                            .line_height(px(30.))
                            .font_weight(FontWeight::BOLD)
                            .child(entry.target.title.clone()),
                    )
                    .when(!mono.is_empty(), |d| {
                        d.child(
                            div()
                                .mt(px(4.))
                                .font_family(nx_ui::FONT_MONO)
                                .text_size(px(12.))
                                .text_color(t.muted())
                                .child(mono),
                        )
                    })
                    .when_some(entry.excerpt.clone(), |d, words| {
                        d.child(
                            div()
                                .mt(px(16.))
                                .max_w(px(560.))
                                .text_size(px(14.))
                                .line_height(px(22.))
                                .child(words),
                        )
                    })
                    .child(
                        div()
                            .flex()
                            .items_center()
                            .gap(px(10.))
                            .mt(px(20.))
                            .when(approval, |d| {
                                d.child(
                                    Button::new("inbox-approve", cat::INBOX_READ_APPROVE)
                                        .primary()
                                        .on_click(cx.listener(|this, _, _, cx| {
                                            this.decide(Decision::Approve, cx)
                                        })),
                                )
                                .child(
                                    Button::new(
                                        "inbox-request-changes",
                                        cat::INBOX_READ_REQUEST_CHANGES,
                                    )
                                    .on_click(cx.listener(
                                        |this, _, _, cx| this.decide(Decision::Reject, cx),
                                    )),
                                )
                            })
                            .when_some(answered, |d, a| {
                                d.child(div().text_size(px(13.)).text_color(t.muted()).child(
                                    match a.status {
                                        ApprovalStatus::Approved => {
                                            cat::INBOX_VERB_APPROVAL_APPROVED
                                        }
                                        ApprovalStatus::Rejected => {
                                            cat::INBOX_VERB_APPROVAL_REJECTED
                                        }
                                        _ => cat::INBOX_READ_APPROVED_NOTE,
                                    },
                                ))
                            })
                            .when(route.is_some(), |d| {
                                d.child(
                                    Button::new("inbox-open-item", cat::INBOX_READ_OPEN_ITEM)
                                        .ghost()
                                        .accent_text()
                                        .on_click(
                                            cx.listener(|this, _, _, cx| this.open_target(cx)),
                                        ),
                                )
                            }),
                    )
                    .when_some(failure, |d, line| {
                        d.child(
                            div()
                                .id("inbox-failure")
                                .role(Role::Alert)
                                .aria_label(line)
                                .test_support()
                                .mt(px(12.))
                                .text_size(px(13.))
                                .text_color(t.danger())
                                .child(line),
                        )
                    }),
            )
            .when(self.snooze_open, |d| {
                d.child(
                    div()
                        .id("snooze-backdrop")
                        .absolute()
                        .inset_0()
                        .on_click(move |_, _, cx| {
                            weak_snooze
                                .update(cx, |this, cx| {
                                    this.snooze_open = false;
                                    cx.notify();
                                })
                                .ok();
                        })
                        .child(
                            div().absolute().top(px(48.)).right(px(16.)).child(
                                div()
                                    .id("snooze-menu")
                                    .key_context("NxOverlay")
                                    .track_focus(&self.menu_focus)
                                    .on_action(cx.listener(|this, _: &Dismiss, _, cx| {
                                        this.snooze_open = false;
                                        cx.notify();
                                    }))
                                    .on_click(|_, _, cx| cx.stop_propagation())
                                    .child(
                                        PopoverShell::new(
                                            "snooze-panel",
                                            cat::INBOX_READ_SNOOZE_MENU,
                                        )
                                        .width(220.)
                                        .child(
                                            div().py(px(4.)).children(Snooze::ALL.into_iter().map(
                                                |choice| {
                                                    div()
                                                        .id(gpui_kit::SharedString::from(format!(
                                                            "snooze-{choice:?}"
                                                        )))
                                                        .role(Role::MenuItem)
                                                        .aria_label(choice.label())
                                                        .test_support()
                                                        .flex()
                                                        .items_center()
                                                        .h(px(32.))
                                                        .mx(px(4.))
                                                        .px(px(8.))
                                                        .rounded(px(7.))
                                                        .text_size(px(13.))
                                                        .cursor_pointer()
                                                        .tab_index(0)
                                                        .hover(move |s| s.bg(t.hover()))
                                                        .focus_visible(move |s| {
                                                            s.bg(t.hover())
                                                                .border_1()
                                                                .border_color(t.ring())
                                                        })
                                                        .on_click(cx.listener(
                                                            move |this, _, _, cx| {
                                                                this.snooze(choice, cx)
                                                            },
                                                        ))
                                                        .child(choice.label())
                                                },
                                            )),
                                        ),
                                    ),
                            ),
                        ),
                )
            })
            .into_any_element()
    }
}

/// The circle at the start of a row: the actor's initials, or an icon for what has no actor.
fn actor_mark(entry: &Entry, name: &str, size: f32, t: Theme) -> AnyElement {
    if entry.actor.is_some() && !name.is_empty() {
        let id = entry.actor.as_ref().map(|a| a.id);
        return Avatar::new(
            gpui_kit::SharedString::from(format!("mark-{}-{}", entry.id, size as u32)),
            name.to_owned(),
            format::person_initials(name),
        )
        .size(size)
        .tone(format::person_tone(id))
        .into_any_element();
    }
    let name = match entry.kind {
        Kind::Overdue | Kind::DueTomorrow | Kind::DueReminder => "clock",
        _ => "inbox",
    };
    div()
        .flex()
        .items_center()
        .justify_center()
        .flex_none()
        .size(px(size))
        .rounded_full()
        .bg(t.hover())
        .child(icon(name, size * 0.5, t.muted()))
        .into_any_element()
}

impl Render for InboxView {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        div()
            .id("inbox")
            .role(Role::Group)
            .aria_label(cat::INBOX_TITLE)
            .test_support()
            .flex()
            .flex_1()
            .min_h_0()
            .bg(t.page())
            .child(self.list_column(t, cx))
            .child(self.preview(t, cx))
    }
}

pub fn new_view(
    api: Api,
    workspace: Uuid,
    account: Option<Uuid>,
    deps: Deps,
    cx: &mut Context<crate::shell::Shell>,
) -> Entity<InboxView> {
    cx.new(|cx| InboxView::new(api, workspace, account, deps, cx))
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::TimeZone;
    use nx_api::inbox::{Person, Target};

    fn utc(day: u32, h: u32, m: u32) -> DateTime<Utc> {
        Utc.with_ymd_and_hms(2026, 12, day, h, m, 0)
            .single()
            .expect("time")
    }

    const UTC: Option<FixedOffset> = FixedOffset::east_opt(0);

    fn off() -> FixedOffset {
        UTC.expect("offset")
    }

    #[test]
    fn a_time_reads_as_minutes_hours_the_clock_yesterday_then_the_date() {
        let now = utc(5, 12, 0);
        assert_eq!(when_label(utc(5, 12, 0), now, off()), cat::INBOX_TIME_NOW);
        assert_eq!(when_label(utc(5, 11, 48), now, off()), "12 phút");
        assert_eq!(when_label(utc(5, 10, 30), now, off()), "1 giờ");
        assert_eq!(when_label(utc(5, 8, 12), now, off()), "08:12");
        assert_eq!(
            when_label(utc(4, 20, 0), now, off()),
            cat::INBOX_DAYS_YESTERDAY
        );
        assert_eq!(when_label(utc(1, 20, 0), now, off()), "01/12");
    }

    #[test]
    fn a_snooze_comes_back_an_hour_later_tomorrow_morning_or_next_monday_morning() {
        // Saturday 5 December 2026, 12:00 UTC; the person is at UTC+7.
        let plus7 = FixedOffset::east_opt(7 * 3600).expect("offset");
        let now = utc(5, 12, 0);
        assert_eq!(snooze_until(Snooze::Hour, now, plus7), utc(5, 13, 0));
        assert_eq!(
            snooze_until(Snooze::Tomorrow, now, plus7),
            utc(6, 1, 0),
            "08:00 at UTC+7"
        );
        assert_eq!(
            snooze_until(Snooze::NextWeek, now, plus7),
            utc(7, 1, 0),
            "Monday 7 December"
        );
        // On a Monday, "next Monday" is a week away, never today.
        let monday = utc(7, 12, 0);
        assert_eq!(snooze_until(Snooze::NextWeek, monday, plus7), utc(14, 1, 0));
        // Late in the evening there, tomorrow is still the next local day.
        let late = utc(5, 18, 0);
        assert_eq!(snooze_until(Snooze::Tomorrow, late, plus7), utc(7, 1, 0));
    }

    fn entry(n: u128, at: DateTime<Utc>, kind: Kind, actor: Option<&str>, title: &str) -> Entry {
        Entry {
            id: Uuid::from_u128(n),
            created_at: at,
            unread: true,
            kind,
            actor: actor.map(|name| Person {
                id: Uuid::from_u128(9),
                name: name.into(),
            }),
            needs_reply: false,
            approval: None,
            muted: false,
            snoozed_until: None,
            target: Target {
                kind: TargetKind::Item,
                id: Some(Uuid::from_u128(5)),
                key: Some("ERP-138".into()),
                title: title.into(),
                board_id: Some(Uuid::from_u128(6)),
            },
            excerpt: None,
        }
    }

    #[test]
    fn the_list_has_a_divider_at_each_new_day() {
        let a = entry(1, utc(5, 10, 0), Kind::Mention, Some("A"), "x");
        let b = entry(2, utc(5, 9, 0), Kind::Mention, Some("A"), "x");
        let c = entry(3, utc(4, 9, 0), Kind::Mention, Some("A"), "x");
        let rows = rows(&[&a, &b, &c], utc(5, 12, 0), off());
        assert_eq!(
            rows,
            [
                Row::Day(cat::INBOX_DAYS_TODAY.into()),
                Row::Entry(a.id),
                Row::Entry(b.id),
                Row::Day(cat::INBOX_DAYS_YESTERDAY.into()),
                Row::Entry(c.id),
            ]
        );
    }

    #[test]
    fn a_rows_first_line_names_who_and_what_happened() {
        let approval = entry(
            1,
            utc(5, 10, 0),
            Kind::ApprovalRequested,
            Some("Trần Minh Quân"),
            "SSO",
        );
        assert_eq!(
            headline(&approval),
            ("Trần Minh Quân".into(), "gửi bạn duyệt".into())
        );
        let overdue = entry(2, utc(5, 10, 0), Kind::Overdue, None, "Chuyển dữ liệu");
        assert_eq!(headline(&overdue), ("ERP-138".into(), "đã quá hạn".into()));
        let unknown = entry(3, utc(5, 10, 0), Kind::System, None, "");
        assert_eq!(headline(&unknown).0, "");
        assert!(!headline(&unknown).1.is_empty());
    }

    #[test]
    fn a_rows_second_line_quotes_the_words_or_names_the_item() {
        let mut e = entry(1, utc(5, 10, 0), Kind::Mention, Some("A"), "Quy trình");
        assert_eq!(detail_line(&e), "Quy trình · ERP-138");
        e.excerpt = Some("chị xem giúp".into());
        assert_eq!(detail_line(&e), "Quy trình: “chị xem giúp”");
    }

    #[test]
    fn a_target_opens_where_it_lives() {
        let item = entry(1, utc(5, 10, 0), Kind::Assigned, Some("A"), "x");
        assert_eq!(
            route_of(&item),
            Some(Route::Item {
                board: Uuid::from_u128(6),
                item: Uuid::from_u128(5)
            })
        );
        let mut doc = item.clone();
        doc.target.kind = TargetKind::Doc;
        assert_eq!(route_of(&doc), Some(Route::Doc(Uuid::from_u128(5))));
        let mut none = item;
        none.target.id = None;
        assert_eq!(route_of(&none), None);
    }
}
