//! Chat: channels and direct conversations on the left, the conversation in the middle, a thread on the right. Reads go
//! through the query cache and the realtime socket keeps them fresh, so a message sent from the web shows here within a
//! moment and the other way round.
//!
//! - The message list is virtual (`gpui::list`). It follows a new message or the typing line when the reader was at the
//!   end *before* it arrived ([`crate::chat_state::Tail`]), and otherwise leaves the reader where they are and offers
//!   "Xem tin mới nhất".
//! - A send shows at once as "Đang gửi", and as "Chưa gửi được" with "Gửi lại" and "Bỏ" when it fails. A retry goes under
//!   the same client id, so the server never posts it twice.
//! - Typing is both ways: the composer tells the gateway (at most every 3 s, a stop at once), and the gateway's typing
//!   frames show as "<tên> đang nhập…" at the end of the list.
use crate::{
    chat_catalog as cat,
    chat_state::{Failure, Outbox, Pending, Row, SendState, Tail, TypingSignal, rows},
    copy,
    deps::Deps,
    format, queries,
    realtime::Realtime,
};
use chrono::{DateTime, Datelike, Timelike, Utc};
use gpui_kit::{
    AnyElement, App, AppContext, Context, Entity, EventEmitter, Focusable, FontWeight,
    InteractiveElement, IntoElement, ListAlignment, ListState, ParentElement, Render, Role,
    SharedString, StatefulInteractiveElement, Styled, Subscription, Window,
    base::TestSupportExt,
    component::input::{Input, InputEvent, InputState},
    div, list,
    prelude::FluentBuilder,
    px,
};
use nx_api::{
    Api,
    cache::{Phase, Query, QueryCache},
    chat::{Channel, Conversation, Message, MessageKind, MessagePage, Thread, Unread},
    keys,
    search::Member,
};
use nx_ui::{Avatar, Badge, Skeleton, Theme, icon};
use std::{collections::HashMap, rc::Rc, time::Instant};
use uuid::Uuid;

/// A place the person can talk: a channel or a conversation.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Space {
    pub id: Uuid,
    pub name: String,
    pub channel: bool,
    pub subtitle: Option<String>,
    pub can_post: bool,
}

struct ThreadPanel {
    root: Uuid,
    query: Query<Thread>,
    composer: Entity<InputState>,
    also_to_channel: bool,
    _subscription: Subscription,
}

pub struct ChatView {
    api: Api,
    deps: Deps,
    workspace: Uuid,
    me: Uuid,
    realtime: Option<Entity<Realtime>>,
    channels: Query<Vec<Channel>>,
    conversations: Query<Vec<Conversation>>,
    unread: Query<Unread>,
    members: Query<Vec<Member>>,
    selected: Option<Uuid>,
    messages: Option<Query<MessagePage>>,
    list: ListState,
    tail: Tail,
    shown: Vec<Row>,
    outbox: Outbox,
    composer: Entity<InputState>,
    typing_signal: TypingSignal,
    thread: Option<ThreadPanel>,
    /// The newest sequence already told to the server as read, per space.
    read_to: HashMap<Uuid, i64>,
    _subscriptions: Vec<Subscription>,
}

/// What the view tells the shell.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum ChatEvent {
    /// The conversation on screen changed (the shell keeps the realtime subscription in step).
    Opened(Option<Uuid>),
}

impl EventEmitter<ChatEvent> for ChatView {}

impl ChatView {
    pub fn new(
        api: Api,
        workspace: Uuid,
        me: Uuid,
        realtime: Option<Entity<Realtime>>,
        deps: Deps,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Self {
        let channels = queries::chat_channels(cx, &api, workspace);
        let conversations = queries::chat_conversations(cx, &api, workspace);
        let unread = queries::chat_unread_summary(cx, &api, workspace);
        let members = queries::members(cx, &api, workspace);
        let composer = cx.new(|cx| InputState::new(window, cx));
        let mut subscriptions = vec![
            cx.observe(&channels.entity, |this, _, cx| this.listed(cx)),
            cx.observe(&conversations.entity, |this, _, cx| this.listed(cx)),
            cx.observe(&unread.entity, |_, _, cx| cx.notify()),
            cx.observe(&members.entity, |_, _, cx| cx.notify()),
            cx.subscribe_in(
                &composer,
                window,
                |this, _, event: &InputEvent, window, cx| match event {
                    InputEvent::PressEnter { .. } => this.send(window, cx),
                    InputEvent::Change => this.typed(window, cx),
                    InputEvent::Focus | InputEvent::Blur => cx.notify(),
                },
            ),
        ];
        if let Some(realtime) = &realtime {
            subscriptions.push(cx.observe(realtime, |this, _, cx| this.sync_rows(cx)));
        }
        // Anchored to the bottom, like a chat log: with no scroll position of its own the list rests at its end, so a
        // row or the typing line appended there moves no offset (nothing scrolls, nothing animates) and the older rows
        // are pushed up. A reader who scrolls away gets a position of their own, which later rows do not move.
        let list = ListState::new(0, ListAlignment::Bottom, px(400.));
        let weak = cx.entity().downgrade();
        list.set_scroll_handler(move |event, _, cx| {
            // Where the reader is now. The last row in view is the end; this is only ever written by the reader (or
            // a jump), never by rows being laid out, which is what keeps "was at the end" true to the reader.
            let at_end = event.visible_range.end >= event.count;
            weak.update(cx, |this, cx| {
                if this.tail.at_end() != at_end || at_end {
                    this.tail.scrolled(at_end);
                    cx.notify();
                }
            })
            .ok();
        });
        let mut view = Self {
            api,
            deps,
            workspace,
            me,
            realtime,
            channels,
            conversations,
            unread,
            members,
            selected: None,
            messages: None,
            list,
            tail: Tail::default(),
            shown: Vec::new(),
            outbox: Outbox::default(),
            composer,
            typing_signal: TypingSignal::default(),
            thread: None,
            read_to: HashMap::new(),
            _subscriptions: subscriptions,
        };
        view.listed(cx);
        view
    }

    // ─── State the tests and the shell read ─────────────────────────────────────────────────────────────────────

    pub fn selected(&self) -> Option<Uuid> {
        self.selected
    }

    pub fn tail(&self) -> Tail {
        self.tail
    }

    pub fn rows(&self) -> &[Row] {
        &self.shown
    }

    pub fn outbox(&self) -> &Outbox {
        &self.outbox
    }

    pub fn list_state(&self) -> ListState {
        self.list.clone()
    }

    pub fn open_thread_root(&self) -> Option<Uuid> {
        self.thread.as_ref().map(|t| t.root)
    }

    pub fn composer(&self) -> Entity<InputState> {
        self.composer.clone()
    }

    pub fn thread_composer(&self) -> Option<Entity<InputState>> {
        self.thread.as_ref().map(|t| t.composer.clone())
    }

    /// Every place the person can talk, channels first.
    pub fn spaces(&self, cx: &App) -> Vec<Space> {
        let mut spaces: Vec<Space> = match self.channels.read(cx).phase() {
            Phase::Ready { data, .. } => data
                .iter()
                .map(|c| Space {
                    id: c.id,
                    name: c.name.clone(),
                    channel: true,
                    subtitle: c.topic.clone(),
                    can_post: c.can_post && !c.archived,
                })
                .collect(),
            _ => Vec::new(),
        };
        if let Phase::Ready { data, .. } = self.conversations.read(cx).phase() {
            spaces.extend(data.iter().map(|c| Space {
                id: c.id,
                name: self.conversation_name(c, cx),
                channel: false,
                subtitle: None,
                can_post: true,
            }));
        }
        spaces
    }

    fn names(&self, cx: &App) -> HashMap<Uuid, String> {
        match self.members.read(cx).phase() {
            Phase::Ready { data, .. } => data.iter().map(|m| (m.id, m.name.clone())).collect(),
            _ => HashMap::new(),
        }
    }

    fn conversation_name(&self, c: &Conversation, cx: &App) -> String {
        if let Some(name) = &c.name {
            return name.clone();
        }
        let names = self.names(cx);
        c.participants
            .iter()
            .filter(|p| **p != self.me)
            .filter_map(|p| names.get(p).cloned())
            .collect::<Vec<_>>()
            .join(", ")
    }

    pub fn space(&self, id: Uuid, cx: &App) -> Option<Space> {
        self.spaces(cx).into_iter().find(|s| s.id == id)
    }

    // ─── Opening and reading ────────────────────────────────────────────────────────────────────────────────────

    /// The lists arrived or changed: with nothing open, the first channel opens.
    fn listed(&mut self, cx: &mut Context<Self>) {
        if self.selected.is_none()
            && let Some(first) = self.spaces(cx).first().map(|s| s.id)
        {
            self.open(first, cx);
        }
        cx.notify();
    }

    pub fn open(&mut self, space: Uuid, cx: &mut Context<Self>) {
        if self.selected == Some(space) {
            return;
        }
        self.selected = Some(space);
        self.thread = None;
        self.tail = Tail::default();
        if !self.shown.is_empty() {
            self.list.splice(0..self.shown.len(), 0);
            self.shown.clear();
        }
        let query = queries::chat_messages(cx, &self.api, self.workspace, space);
        let observed = cx.observe(&query.entity, |this, _, cx| this.page_changed(cx));
        self._subscriptions.push(observed);
        self.messages = Some(query);
        cx.emit(ChatEvent::Opened(Some(space)));
        self.sync_rows(cx);
        cx.notify();
    }

    fn page(&self, cx: &App) -> Option<MessagePage> {
        match self.messages.as_ref()?.read(cx).phase() {
            Phase::Ready { data, .. } => Some(data.clone()),
            _ => None,
        }
    }

    fn page_changed(&mut self, cx: &mut Context<Self>) {
        if let Some(page) = self.page(cx) {
            self.outbox.settle(&page.items);
        }
        self.sync_rows(cx);
        self.mark_read(cx);
        cx.notify();
    }

    /// Tells the server the newest message on screen is read, once per new newest message, when the reader is at the
    /// end of it.
    fn mark_read(&mut self, cx: &mut Context<Self>) {
        let (Some(space), Some(page)) = (self.selected, self.page(cx)) else {
            return;
        };
        let Some(last) = page.last_sequence() else {
            return;
        };
        if !self.tail.at_end() || self.read_to.get(&space).is_some_and(|read| *read >= last) {
            return;
        }
        self.read_to.insert(space, last);
        let (api, workspace) = (self.api.clone(), self.workspace);
        cx.spawn(async move |_, cx| {
            if api.chat_mark_read(workspace, space, last).await.is_ok() {
                cx.update(|cx| QueryCache::invalidate(cx, &keys::chat_unread(workspace)));
            }
        })
        .detach();
    }

    fn typers(&self, cx: &App) -> Vec<Uuid> {
        match (&self.realtime, self.selected) {
            (Some(realtime), Some(space)) => realtime
                .read(cx)
                .typing(space)
                .into_iter()
                .filter(|u| *u != self.me)
                .collect(),
            _ => Vec::new(),
        }
    }

    /// Builds the rows from what is cached now and tells the list. Where the reader was is read *before* the new rows
    /// are given to the list, and that alone decides whether the list follows them.
    pub fn sync_rows(&mut self, cx: &mut Context<Self>) {
        let Some(space) = self.selected else { return };
        let page = self.page(cx).unwrap_or_default();
        let pending = self.outbox.of(space, None);
        let typing = !self.typers(cx).is_empty();
        let next = rows(
            &page.items,
            &pending,
            typing,
            self.deps.now(),
            self.deps.offset,
            cat::CHAT_TIME_TODAY,
            cat::CHAT_TIME_YESTERDAY,
        );
        if next == self.shown {
            return;
        }
        let count = |rows: &[Row]| {
            rows.iter()
                .filter(|r| matches!(r, Row::Message(_) | Row::Pending(_)))
                .count()
        };
        let added_messages = count(&next).saturating_sub(count(&self.shown));
        let added_rows = next.len().saturating_sub(self.shown.len());
        let was_at_end = self.tail.at_end();
        self.list.splice(0..self.shown.len(), next.len());
        self.shown = next;
        // A reader at the end stays anchored to it by the list itself; one who scrolled away keeps their place and
        // gets the count of what they have not seen.
        self.tail.arrived(was_at_end, added_messages, added_rows);
        cx.notify();
    }

    /// Where the reader is now, as the list reports it when they scroll. A proof drives it directly.
    pub fn reader_scrolled(&mut self, at_end: bool, cx: &mut Context<Self>) {
        self.tail.scrolled(at_end);
        cx.notify();
    }

    /// "Xem tin mới nhất".
    pub fn jump_to_latest(&mut self, cx: &mut Context<Self>) {
        self.tail.jumped();
        self.list.scroll_to_end();
        self.mark_read(cx);
        cx.notify();
    }

    // ─── Writing ────────────────────────────────────────────────────────────────────────────────────────────────

    fn typed(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let (Some(space), Some(realtime)) = (self.selected, self.realtime.clone()) else {
            return;
        };
        if self.composer.read(cx).value().is_empty() {
            if self.typing_signal.stopped() {
                realtime.read(cx).signal_typing(space, true);
            }
        } else if self.typing_signal.keystroke(Instant::now()) {
            realtime.read(cx).signal_typing(space, false);
        }
        let _ = window;
    }

    /// Enter in the composer.
    pub fn send(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let Some(space) = self.selected else { return };
        let text = self.composer.read(cx).value().trim().to_owned();
        if text.is_empty() {
            return;
        }
        self.composer
            .update(cx, |input, cx| input.set_value("", window, cx));
        if self.typing_signal.stopped()
            && let Some(realtime) = &self.realtime
        {
            realtime.read(cx).signal_typing(space, true);
        }
        let pending = self.outbox.queue(space, None, text, self.deps.now());
        self.dispatch(pending, cx);
        self.sync_rows(cx);
        // The person sent it: the list shows it, wherever they were.
        self.jump_to_latest(cx);
    }

    /// Posts a pending send (a first try or a retry) and settles it.
    fn dispatch(&mut self, pending: Pending, cx: &mut Context<Self>) {
        let (api, workspace) = (self.api.clone(), self.workspace);
        cx.spawn(async move |this, cx| {
            let sent = match pending.thread {
                Some(root) => {
                    api.chat_reply(
                        workspace,
                        root,
                        pending.text.clone(),
                        pending.client_id.clone(),
                        false,
                    )
                    .await
                }
                None => {
                    api.chat_send(
                        workspace,
                        pending.space,
                        pending.text.clone(),
                        pending.client_id.clone(),
                    )
                    .await
                }
            };
            this.update(cx, |this, cx| {
                match sent {
                    Ok(stored) => {
                        // The stored copy joins the cached history now, so the row stays where it is and only its
                        // state changes; the realtime frame and the refetch then agree with it.
                        this.outbox.confirm(&pending.client_id);
                        let key = match pending.thread {
                            Some(root) => keys::chat_thread(workspace, root),
                            None => keys::chat_messages(workspace, pending.space),
                        };
                        if pending.thread.is_none() {
                            QueryCache::update::<MessagePage>(cx, &key, |page| {
                                if !page.items.iter().any(|m| m.id == stored.id) {
                                    page.items.push(stored.clone());
                                    page.items.sort_by_key(|m| m.sequence);
                                }
                            });
                        }
                        QueryCache::invalidate(cx, &key);
                        QueryCache::invalidate(cx, &keys::chat_conversations(workspace));
                    }
                    Err(error) => this
                        .outbox
                        .fail(&pending.client_id, Failure::of(error.kind)),
                }
                this.sync_rows(cx);
                cx.notify();
            })
            .ok();
        })
        .detach();
        cx.notify();
    }

    /// "Gửi lại".
    pub fn retry(&mut self, client_id: &str, cx: &mut Context<Self>) {
        if let Some(pending) = self.outbox.retry(client_id) {
            self.dispatch(pending, cx);
        }
    }

    /// "Bỏ".
    pub fn discard(&mut self, client_id: &str, cx: &mut Context<Self>) {
        self.outbox.discard(client_id);
        self.sync_rows(cx);
        cx.notify();
    }

    // ─── Thread ─────────────────────────────────────────────────────────────────────────────────────────────────

    pub fn open_thread(&mut self, root: Uuid, window: &mut Window, cx: &mut Context<Self>) {
        let query = queries::chat_thread(cx, &self.api, self.workspace, root);
        let composer = cx.new(|cx| InputState::new(window, cx));
        let subscription = cx.subscribe_in(
            &composer,
            window,
            |this, _, event: &InputEvent, window, cx| match event {
                InputEvent::PressEnter { .. } => this.reply(window, cx),
                InputEvent::Focus | InputEvent::Blur => cx.notify(),
                InputEvent::Change => {}
            },
        );
        let observed = cx.observe(&query.entity, |this, _, cx| {
            if let Some(Phase::Ready { data, .. }) =
                this.thread.as_ref().map(|t| t.query.read(cx).phase())
            {
                let stored = data.replies.clone();
                this.outbox.settle(&stored);
            }
            cx.notify();
        });
        self._subscriptions.push(observed);
        self.thread = Some(ThreadPanel {
            root,
            query,
            composer,
            also_to_channel: false,
            _subscription: subscription,
        });
        cx.notify();
    }

    pub fn close_thread(&mut self, cx: &mut Context<Self>) {
        self.thread = None;
        cx.notify();
    }

    pub fn toggle_also_to_channel(&mut self, cx: &mut Context<Self>) {
        if let Some(panel) = &mut self.thread {
            panel.also_to_channel = !panel.also_to_channel;
            cx.notify();
        }
    }

    /// Enter in the thread's composer.
    pub fn reply(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let (Some(space), Some(panel)) = (self.selected, &self.thread) else {
            return;
        };
        let (root, composer) = (panel.root, panel.composer.clone());
        let text = composer.read(cx).value().trim().to_owned();
        if text.is_empty() {
            return;
        }
        composer.update(cx, |input, cx| input.set_value("", window, cx));
        let pending = self.outbox.queue(space, Some(root), text, self.deps.now());
        self.dispatch(pending, cx);
    }
}

// ─── Drawing ────────────────────────────────────────────────────────────────────────────────────────────────────

/// "09:15", "Hôm qua 16:40" or "03/12 16:40".
pub fn stamp(at: DateTime<Utc>, now: DateTime<Utc>, offset: chrono::FixedOffset) -> String {
    let (local, today) = (
        at.with_timezone(&offset),
        now.with_timezone(&offset).date_naive(),
    );
    let clock = format!("{:02}:{:02}", local.hour(), local.minute());
    match (today - local.date_naive()).num_days() {
        0 => clock,
        1 => format!("{} {clock}", cat::CHAT_TIME_YESTERDAY),
        _ => format!("{:02}/{:02} {clock}", local.day(), local.month()),
    }
}

/// "Phan Ngọc Anh đang nhập…", "A và B đang nhập…" or "Nhiều người đang nhập…".
pub fn typing_line(names: &[String]) -> String {
    match names {
        [] => String::new(),
        [one] => copy::fill(cat::CHAT_TYPING_ONE, &[("name", one)]),
        [a, b] => copy::fill(cat::CHAT_TYPING_TWO, &[("first", a), ("second", b)]),
        _ => cat::CHAT_TYPING_SEVERAL.to_owned(),
    }
}

fn person_mark(id: Uuid, name: &str, size: f32) -> impl IntoElement {
    Avatar::new(
        SharedString::from(format!("who-{id}-{}", size as u32)),
        name.to_owned(),
        format::person_initials(name),
    )
    .size(size)
    .tone(format::person_tone(Some(id)))
}

struct Frame {
    messages: Vec<Message>,
    pending: Vec<Pending>,
    rows: Vec<Row>,
    names: HashMap<Uuid, String>,
    typing: String,
    now: DateTime<Utc>,
    offset: chrono::FixedOffset,
    me: Uuid,
}

impl ChatView {
    fn name_of(names: &HashMap<Uuid, String>, id: Uuid) -> String {
        names.get(&id).cloned().unwrap_or_default()
    }

    fn message_row(
        &self,
        frame: &Frame,
        index: usize,
        t: Theme,
        weak: &gpui_kit::WeakEntity<Self>,
    ) -> AnyElement {
        let message = &frame.messages[index];
        let author = Self::name_of(&frame.names, message.author);
        let id = message.id;
        let weak = weak.clone();
        let system = message.kind == MessageKind::System;
        let text = if message.deleted {
            cat::CHAT_LIST_DELETED.to_owned()
        } else {
            message.text.clone().unwrap_or_default()
        };
        div()
            .id(SharedString::from(format!("msg-{id}")))
            .role(Role::ListItem)
            .aria_label(format!("{author}: {text}"))
            .test_support()
            .flex()
            .gap(px(10.))
            .flex_none()
            .w_full()
            .px(px(20.))
            .py(px(6.))
            .hover(move |s| s.bg(t.sidebar_bg()))
            .child(person_mark(message.author, &author, 34.))
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .child(
                        div()
                            .flex()
                            .items_baseline()
                            .gap(px(8.))
                            .text_size(px(13.))
                            .child(
                                div()
                                    .font_weight(FontWeight::SEMIBOLD)
                                    .child(author.clone()),
                            )
                            .child(div().text_size(px(12.)).text_color(t.muted()).child(stamp(
                                message.created_at,
                                frame.now,
                                frame.offset,
                            ))),
                    )
                    .child(
                        div()
                            .mt(px(1.))
                            .text_size(px(13.5))
                            .line_height(px(20.))
                            .when(system || message.deleted, |d| d.text_color(t.muted()))
                            .child(text),
                    )
                    .children(message.attachments.iter().map(|file| file_card(file, t)))
                    .when(message.reply_count > 0, |d| {
                        let label = copy::fill(
                            cat::CHAT_THREAD_REPLIES_OTHER,
                            &[("count", &message.reply_count.to_string())],
                        );
                        d.child(
                            div()
                                .id(SharedString::from(format!("thread-link-{id}")))
                                .role(Role::Button)
                                .aria_label(label.clone())
                                .test_support()
                                .flex()
                                .items_center()
                                .gap(px(8.))
                                .mt(px(6.))
                                .h(px(28.))
                                .px(px(10.))
                                .rounded(px(8.))
                                .text_size(px(12.5))
                                .font_weight(FontWeight::SEMIBOLD)
                                .text_color(t.accent_ink())
                                .cursor_pointer()
                                .hover(move |s| s.bg(t.selected()))
                                .on_click(move |_, window, cx| {
                                    weak.update(cx, |this, cx| this.open_thread(id, window, cx))
                                        .ok();
                                })
                                .child(label)
                                .when_some(message.last_reply_at, |d, at| {
                                    d.child(
                                        div()
                                            .font_weight(FontWeight::NORMAL)
                                            .text_color(t.muted())
                                            .child(copy::fill(
                                                copy::CHAT_LATEST_REPLY,
                                                &[("time", &format::ago_label(at, frame.now))],
                                            )),
                                    )
                                }),
                        )
                    }),
            )
            .into_any_element()
    }

    fn pending_row(
        &self,
        frame: &Frame,
        index: usize,
        t: Theme,
        weak: &gpui_kit::WeakEntity<Self>,
    ) -> AnyElement {
        let entry = &frame.pending[index];
        let author = Self::name_of(&frame.names, frame.me);
        let client_id = entry.client_id.clone();
        let (retry_id, discard_id) = (client_id.clone(), client_id.clone());
        let (retry_weak, discard_weak) = (weak.clone(), weak.clone());
        let failed = matches!(entry.state, SendState::Failed(_));
        let refused = entry.state == SendState::Failed(Failure::Refused);
        div()
            .id(SharedString::from(format!("pending-{client_id}")))
            .role(Role::ListItem)
            .aria_label(format!(
                "{}: {}",
                if failed {
                    cat::CHAT_LIST_NOT_SENT
                } else {
                    cat::CHAT_LIST_SENDING
                },
                entry.text
            ))
            .test_support()
            .flex()
            .gap(px(10.))
            .flex_none()
            .w_full()
            .px(px(20.))
            .py(px(6.))
            .child(person_mark(frame.me, &author, 34.))
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .child(
                        div()
                            .flex()
                            .items_baseline()
                            .gap(px(8.))
                            .text_size(px(13.))
                            .child(div().font_weight(FontWeight::SEMIBOLD).child(author))
                            .child(
                                div()
                                    .text_size(px(12.))
                                    .text_color(if failed { t.danger() } else { t.muted() })
                                    .child(if failed {
                                        cat::CHAT_LIST_NOT_SENT
                                    } else {
                                        cat::CHAT_LIST_SENDING
                                    }),
                            ),
                    )
                    .child(
                        div()
                            .mt(px(1.))
                            .text_size(px(13.5))
                            .line_height(px(20.))
                            .when(!failed, |d| d.text_color(t.muted()))
                            .child(entry.text.clone()),
                    )
                    .when(failed, |d| {
                        d.child(
                            div()
                                .flex()
                                .items_center()
                                .gap(px(12.))
                                .mt(px(4.))
                                .text_size(px(12.5))
                                .font_weight(FontWeight::SEMIBOLD)
                                .when(refused, |d| {
                                    d.child(
                                        div()
                                            .text_color(t.muted())
                                            .child(cat::CHAT_LIST_REFUSED_SEND),
                                    )
                                })
                                .when(!refused, |d| {
                                    d.child(
                                        div()
                                            .id(SharedString::from(format!("retry-{retry_id}")))
                                            .role(Role::Button)
                                            .aria_label(cat::CHAT_LIST_RETRY_SEND)
                                            .test_support()
                                            .tab_index(0)
                                            .cursor_pointer()
                                            .text_color(t.accent_ink())
                                            .on_click({
                                                let id = retry_id.clone();
                                                move |_, _, cx| {
                                                    retry_weak
                                                        .update(cx, |this, cx| this.retry(&id, cx))
                                                        .ok();
                                                }
                                            })
                                            .child(cat::CHAT_LIST_RETRY_SEND),
                                    )
                                })
                                .child(
                                    div()
                                        .id(SharedString::from(format!("discard-{discard_id}")))
                                        .role(Role::Button)
                                        .aria_label(cat::CHAT_LIST_DISCARD_SEND)
                                        .test_support()
                                        .tab_index(0)
                                        .cursor_pointer()
                                        .text_color(t.muted())
                                        .on_click({
                                            let id = discard_id.clone();
                                            move |_, _, cx| {
                                                discard_weak
                                                    .update(cx, |this, cx| this.discard(&id, cx))
                                                    .ok();
                                            }
                                        })
                                        .child(cat::CHAT_LIST_DISCARD_SEND),
                                ),
                        )
                    }),
            )
            .into_any_element()
    }

    fn row(
        &self,
        frame: &Frame,
        row: &Row,
        t: Theme,
        weak: &gpui_kit::WeakEntity<Self>,
    ) -> AnyElement {
        match row {
            // Padding, not margins: the list measures an item's own box, so margins on it do not add height.
            Row::Day(label) => div()
                .w_full()
                .flex_none()
                .pt(px(8.))
                .pb(px(10.))
                .child(
                    div()
                        .flex()
                        .items_center()
                        .gap(px(12.))
                        .px(px(20.))
                        .text_size(px(12.))
                        .font_weight(FontWeight::SEMIBOLD)
                        .text_color(t.muted())
                        .child(div().flex_1().h(px(1.)).bg(t.line()))
                        .child(label.clone())
                        .child(div().flex_1().h(px(1.)).bg(t.line())),
                )
                .into_any_element(),
            Row::Message(i) => self.message_row(frame, *i, t, weak),
            Row::Pending(i) => self.pending_row(frame, *i, t, weak),
            Row::Typing => div()
                .id("typing-line")
                .role(Role::Status)
                .aria_label(frame.typing.clone())
                .test_support()
                .flex_none()
                .w_full()
                .h(px(26.))
                .pl(px(62.))
                .pr(px(20.))
                .pt(px(4.))
                .text_size(px(12.))
                .text_color(t.muted())
                .child(frame.typing.clone())
                .into_any_element(),
        }
    }

    fn frame(&self, cx: &App) -> Frame {
        let space = self.selected.unwrap_or_default();
        let page = self.page(cx).unwrap_or_default();
        let names = self.names(cx);
        let typing: Vec<String> = self
            .typers(cx)
            .into_iter()
            .map(|u| Self::name_of(&names, u))
            .filter(|n| !n.is_empty())
            .collect();
        Frame {
            messages: page.items,
            pending: self.outbox.of(space, None).into_iter().cloned().collect(),
            rows: self.shown.clone(),
            names,
            typing: typing_line(&typing),
            now: self.deps.now(),
            offset: self.deps.offset,
            me: self.me,
        }
    }

    fn sidebar(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let unread = match self.unread.read(cx).phase() {
            Phase::Ready { data, .. } => data.clone(),
            _ => Unread::default(),
        };
        let spaces = self.spaces(cx);
        let heading = |text: &'static str, top: f32| {
            div()
                .flex_none()
                .px(px(16.))
                .pt(px(top))
                .pb(px(6.))
                .text_size(px(12.))
                .font_weight(FontWeight::SEMIBOLD)
                .text_color(t.muted())
                .child(text)
        };
        let item = |space: &Space, cx: &mut Context<Self>| {
            let id = space.id;
            let selected = self.selected == Some(id);
            let count = unread.of(id);
            let unread_n = count.unread;
            let name = space.name.clone();
            let label = if unread_n > 0 {
                format!(
                    "{name}, {}",
                    copy::fill(
                        cat::CHAT_SIDEBAR_UNREAD_COUNT_OTHER,
                        &[("count", &unread_n.to_string())]
                    )
                )
            } else {
                name.clone()
            };
            div()
                .id(SharedString::from(format!("space-row-{id}")))
                .role(Role::ListItem)
                .aria_label(label)
                .aria_selected(selected)
                .test_support()
                .flex()
                .items_center()
                .gap(px(8.))
                .flex_none()
                .h(px(32.))
                .mx(px(8.))
                .px(px(8.))
                .rounded(px(7.))
                .text_size(px(13.))
                .cursor_pointer()
                .tab_index(0)
                .when(selected, |d| {
                    d.bg(t.selected())
                        .text_color(t.accent_ink())
                        .font_weight(FontWeight::SEMIBOLD)
                })
                .when(!selected && unread_n > 0, |d| {
                    d.font_weight(FontWeight::SEMIBOLD)
                })
                .when(!selected, |d| d.hover(move |s| s.bg(t.hover())))
                .focus_visible(move |s| s.bg(t.hover()).border_1().border_color(t.ring()))
                .on_click(cx.listener(move |this, _, _, cx| this.open(id, cx)))
                .child(if space.channel {
                    div()
                        .w(px(14.))
                        .flex_none()
                        .text_size(px(15.))
                        .text_color(t.muted())
                        .flex()
                        .justify_center()
                        .child("#")
                        .into_any_element()
                } else {
                    person_mark(id, &name, 24.).into_any_element()
                })
                .child(div().flex_1().min_w_0().truncate().child(name))
                .when(unread_n > 0 && !selected, |d| {
                    d.child(Badge::new(
                        SharedString::from(format!("space-badge-{id}")),
                        unread_n.to_string(),
                        copy::fill(
                            cat::CHAT_SIDEBAR_UNREAD_COUNT_OTHER,
                            &[("count", &unread_n.to_string())],
                        ),
                    ))
                })
        };
        let channels: Vec<AnyElement> = spaces
            .iter()
            .filter(|s| s.channel)
            .map(|s| item(s, cx).into_any_element())
            .collect();
        let direct: Vec<AnyElement> = spaces
            .iter()
            .filter(|s| !s.channel)
            .map(|s| item(s, cx).into_any_element())
            .collect();
        let loading = matches!(self.channels.read(cx).phase(), Phase::Loading);
        let failed = matches!(self.channels.read(cx).phase(), Phase::Failed(_));
        div()
            .id("chat-sidebar")
            .role(Role::Group)
            .aria_label(copy::CHAT_SPACES_LABEL)
            .test_support()
            .flex()
            .flex_col()
            .flex_none()
            .w(px(240.))
            .h_full()
            .border_r_1()
            .border_color(t.line())
            .bg(t.sidebar_bg())
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_between()
                    .flex_none()
                    .h(px(56.))
                    .pl(px(16.))
                    .pr(px(10.))
                    .text_size(px(17.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .child(copy::NAV_CHAT),
            )
            .child(
                div()
                    .id("chat-spaces")
                    .flex()
                    .flex_col()
                    .flex_1()
                    .min_h_0()
                    .overflow_y_scroll()
                    .child(heading(cat::CHAT_SIDEBAR_CHANNELS_HEADING, 14.))
                    .when(loading, |d| {
                        d.child(
                            div()
                                .id("chat-sidebar-loading")
                                .role(Role::Status)
                                .aria_label(cat::CHAT_SIDEBAR_LOADING)
                                .test_support()
                                .flex()
                                .flex_col()
                                .gap(px(10.))
                                .px(px(16.))
                                .children(
                                    (0..4u32)
                                        .map(|i| Skeleton::new(("chat-sk", i), 14.).width(120.)),
                                ),
                        )
                    })
                    .when(failed, |d| {
                        d.child(
                            div()
                                .id("chat-sidebar-error")
                                .role(Role::Alert)
                                .aria_label(cat::CHAT_SIDEBAR_ERROR)
                                .test_support()
                                .px(px(16.))
                                .text_size(px(12.5))
                                .text_color(t.muted())
                                .child(cat::CHAT_SIDEBAR_ERROR),
                        )
                    })
                    .children(channels)
                    .when(!direct.is_empty(), |d| {
                        d.child(heading(cat::CHAT_DM_SIDEBAR_DIRECT_LABEL, 18.))
                            .children(direct)
                    }),
            )
            .into_any_element()
    }

    fn conversation(&self, t: Theme, window: &mut Window, cx: &mut Context<Self>) -> AnyElement {
        let Some(space) = self.selected.and_then(|id| self.space(id, cx)) else {
            let text = if matches!(self.channels.read(cx).phase(), Phase::Loading) {
                cat::CHAT_SIDEBAR_LOADING
            } else {
                copy::CHAT_PICK_PROMPT
            };
            return div()
                .flex()
                .flex_1()
                .items_center()
                .justify_center()
                .text_size(px(14.))
                .text_color(t.muted())
                .child(text)
                .into_any_element();
        };
        let frame = self.frame(cx);
        let body = match self.messages.as_ref().map(|q| q.read(cx).phase()) {
            Some(Phase::Failed(_)) => div()
                .id("chat-error")
                .role(Role::Alert)
                .aria_label(cat::CHAT_LIST_ERROR)
                .test_support()
                .px(px(20.))
                .py(px(16.))
                .text_size(px(13.))
                .text_color(t.muted())
                .child(cat::CHAT_LIST_ERROR)
                .into_any_element(),
            Some(Phase::Ready { .. }) if frame.rows.is_empty() => div()
                .id("chat-empty")
                .role(Role::Status)
                .aria_label(cat::CHAT_LIST_EMPTY_BODY)
                .test_support()
                .px(px(20.))
                .py(px(16.))
                .text_size(px(13.))
                .text_color(t.muted())
                .child(cat::CHAT_LIST_EMPTY_BODY)
                .into_any_element(),
            Some(Phase::Ready { .. }) => {
                let weak = cx.entity().downgrade();
                let this = cx.entity();
                let frame = Rc::new(frame);
                let shared = frame.clone();
                list(self.list.clone(), move |index, _, cx| {
                    match shared.rows.get(index) {
                        Some(row) => this.read(cx).row(&shared, row, Theme::of(cx), &weak),
                        None => div().into_any_element(),
                    }
                })
                .size_full()
                .into_any_element()
            }
            _ => div()
                .id("chat-loading")
                .role(Role::Status)
                .aria_label(cat::CHAT_LIST_LOADING)
                .test_support()
                .flex()
                .flex_col()
                .gap(px(16.))
                .px(px(20.))
                .py(px(16.))
                .children((0..4u32).map(|i| Skeleton::new(("chat-msg-sk", i), 34.).radius(8.)))
                .into_any_element(),
        };
        let jump = self.tail.show_jump().then(|| {
            let unseen = self.tail.unseen();
            let label = if unseen > 0 {
                copy::fill(
                    cat::CHAT_LIST_JUMP_LATEST_NEW_OTHER,
                    &[("count", &unseen.to_string())],
                )
            } else {
                cat::CHAT_LIST_JUMP_LATEST.to_owned()
            };
            div()
                .absolute()
                .bottom(px(12.))
                .left_0()
                .right_0()
                .flex()
                .justify_center()
                .child(
                    div()
                        .id("chat-jump-latest")
                        .role(Role::Button)
                        .aria_label(label.clone())
                        .test_support()
                        .flex()
                        .items_center()
                        .h(px(30.))
                        .px(px(14.))
                        .rounded_full()
                        .bg(t.accent())
                        .text_color(t.on_accent())
                        .text_size(px(12.5))
                        .font_weight(FontWeight::SEMIBOLD)
                        .cursor_pointer()
                        .tab_index(0)
                        .on_click(cx.listener(|this, _, _, cx| this.jump_to_latest(cx)))
                        .child(label),
                )
        });
        let placeholder = if space.channel {
            copy::fill(copy::CHAT_CHANNEL_PLACEHOLDER, &[("channel", &space.name)])
        } else {
            copy::fill(cat::CHAT_DM_VIEW_COMPOSER, &[("name", &space.name)])
        };
        div()
            .id("chat-conversation")
            .role(Role::Group)
            .aria_label(copy::fill(
                copy::CHAT_CONVERSATION_LABEL,
                &[("name", &space.name)],
            ))
            .test_support()
            .flex()
            .flex_col()
            .flex_1()
            .min_w_0()
            .h_full()
            .bg(t.page())
            .child(
                div()
                    .flex()
                    .items_center()
                    .flex_none()
                    .h(px(56.))
                    .px(px(20.))
                    .border_b_1()
                    .border_color(t.line())
                    .child(
                        div()
                            .child(
                                div()
                                    .flex()
                                    .text_size(px(15.))
                                    .line_height(px(20.))
                                    .font_weight(FontWeight::SEMIBOLD)
                                    .when(space.channel, |d| {
                                        d.child(div().mr(px(4.)).text_color(t.muted()).child("#"))
                                    })
                                    .child(space.name.clone()),
                            )
                            .when_some(space.subtitle.clone(), |d, sub| {
                                d.child(
                                    div()
                                        .text_size(px(12.))
                                        .line_height(px(16.))
                                        .text_color(t.muted())
                                        .child(sub),
                                )
                            }),
                    ),
            )
            .child(
                div()
                    .relative()
                    .flex_1()
                    .min_h_0()
                    .pt(px(12.))
                    .child(body)
                    .children(jump),
            )
            .child(self.composer_box(
                t,
                "chat-composer",
                &self.composer,
                placeholder,
                space.can_post,
                window,
                cx,
            ))
            .into_any_element()
    }

    #[allow(clippy::too_many_arguments)]
    fn composer_box(
        &self,
        t: Theme,
        id: &'static str,
        state: &Entity<InputState>,
        placeholder: String,
        can_post: bool,
        _window: &mut Window,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let thread = id == "thread-composer";
        let label = if thread {
            cat::CHAT_THREAD_COMPOSER_LABEL
        } else {
            cat::CHAT_COMPOSER_SEND
        };
        let focused = state.read(cx).focus_handle(cx).is_focused(_window);
        state.update(cx, |input, cx| {
            input.set_placeholder(placeholder, _window, cx)
        });
        div()
            .id(id)
            .role(Role::Group)
            .aria_label(label)
            .test_support()
            .flex_none()
            .mx(px(if thread { 16. } else { 20. }))
            .mb(px(16.))
            .rounded(px(10.))
            .border_1()
            .border_color(if focused { t.accent() } else { t.line_strong() })
            .when(!can_post, |d| d.opacity(0.6))
            .child(
                div()
                    .h(px(40.))
                    .px(px(6.))
                    .pt(px(8.))
                    .text_size(px(13.5))
                    .child(
                        Input::new(state)
                            .aria_label(label)
                            .disabled(!can_post)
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
                    .pt(px(2.))
                    .pb(px(8.))
                    .child(
                        div()
                            .id(SharedString::from(format!("{id}-send")))
                            .role(Role::Button)
                            .aria_label(cat::CHAT_COMPOSER_SEND)
                            .test_support()
                            .flex()
                            .items_center()
                            .justify_center()
                            .size(px(28.))
                            .rounded(px(7.))
                            .cursor_pointer()
                            .tab_index(0)
                            .hover(move |s| s.bg(t.hover()))
                            .focus_visible(move |s| {
                                s.bg(t.hover()).border_1().border_color(t.ring())
                            })
                            .on_click(cx.listener(move |this, _, window, cx| {
                                if thread {
                                    this.reply(window, cx)
                                } else {
                                    this.send(window, cx)
                                }
                            }))
                            .child(icon("send", 16., t.accent())),
                    ),
            )
            .into_any_element()
    }

    fn thread_panel(
        &self,
        t: Theme,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Option<AnyElement> {
        let panel = self.thread.as_ref()?;
        let space = self.selected.and_then(|id| self.space(id, cx))?;
        let names = self.names(cx);
        let now = self.deps.now();
        let (root, replies, count) = match panel.query.read(cx).phase() {
            Phase::Ready { data, .. } => {
                (data.root.clone(), data.replies.clone(), data.reply_count)
            }
            _ => (None, Vec::new(), 0),
        };
        let loading = matches!(panel.query.read(cx).phase(), Phase::Loading);
        let failed = matches!(panel.query.read(cx).phase(), Phase::Failed(_));
        let pending: Vec<Pending> = self
            .outbox
            .of(space.id, Some(panel.root))
            .into_iter()
            .cloned()
            .collect();
        let also = panel.also_to_channel;
        let composer = panel.composer.clone();
        let line =
            |message: &Message| {
                let author = Self::name_of(&names, message.author);
                div()
                    .id(SharedString::from(format!("reply-{}", message.id)))
                    .role(Role::ListItem)
                    .aria_label(format!(
                        "{author}: {}",
                        message.text.as_deref().unwrap_or_default()
                    ))
                    .test_support()
                    .flex()
                    .gap(px(10.))
                    .flex_none()
                    .px(px(16.))
                    .py(px(6.))
                    .child(person_mark(message.author, &author, 30.))
                    .child(
                        div()
                            .flex_1()
                            .min_w_0()
                            .child(
                                div()
                                    .flex()
                                    .items_baseline()
                                    .gap(px(8.))
                                    .text_size(px(13.))
                                    .child(div().font_weight(FontWeight::SEMIBOLD).child(author))
                                    .child(
                                        div().text_size(px(12.)).text_color(t.muted()).child(
                                            stamp(message.created_at, now, self.deps.offset),
                                        ),
                                    ),
                            )
                            .child(
                                div()
                                    .mt(px(1.))
                                    .text_size(px(13.))
                                    .line_height(px(19.))
                                    .child(message.text.clone().unwrap_or_default()),
                            )
                            .children(message.attachments.iter().map(|file| file_card(file, t))),
                    )
            };
        let reply_state = |entry: &Pending| {
            let failed = matches!(entry.state, SendState::Failed(_));
            div()
                .flex()
                .flex_none()
                .gap(px(10.))
                .px(px(16.))
                .py(px(6.))
                .child(div().size(px(30.)).flex_none())
                .child(
                    div()
                        .child(
                            div()
                                .text_size(px(13.))
                                .line_height(px(19.))
                                .child(entry.text.clone()),
                        )
                        .child(
                            div()
                                .text_size(px(12.))
                                .text_color(if failed { t.danger() } else { t.muted() })
                                .child(if failed {
                                    cat::CHAT_THREAD_SEND_FAILED
                                } else {
                                    cat::CHAT_LIST_SENDING
                                }),
                        ),
                )
        };
        let rule = copy::fill(
            cat::CHAT_THREAD_REPLIES_OTHER,
            &[("count", &count.to_string())],
        );
        Some(
            div()
                .id("thread-panel")
                .role(Role::Group)
                .aria_label(cat::CHAT_THREAD_PANEL_LABEL)
                .test_support()
                .flex()
                .flex_col()
                .flex_none()
                .w(px(340.))
                .h_full()
                .border_l_1()
                .border_color(t.line())
                .bg(t.page())
                .child(
                    div()
                        .flex()
                        .items_center()
                        .justify_between()
                        .flex_none()
                        .h(px(56.))
                        .pl(px(16.))
                        .pr(px(8.))
                        .border_b_1()
                        .border_color(t.line())
                        .child(
                            div()
                                .child(
                                    div()
                                        .text_size(px(15.))
                                        .line_height(px(20.))
                                        .font_weight(FontWeight::SEMIBOLD)
                                        .child(cat::CHAT_THREAD_TITLE),
                                )
                                .child(
                                    div()
                                        .text_size(px(12.))
                                        .line_height(px(16.))
                                        .text_color(t.muted())
                                        .child(format!("# {}", space.name)),
                                ),
                        )
                        .child(
                            div()
                                .id("thread-close")
                                .role(Role::Button)
                                .aria_label(cat::CHAT_THREAD_CLOSE)
                                .test_support()
                                .flex()
                                .items_center()
                                .justify_center()
                                .size(px(28.))
                                .rounded(px(7.))
                                .cursor_pointer()
                                .tab_index(0)
                                .hover(move |s| s.bg(t.hover()))
                                .focus_visible(move |s| {
                                    s.bg(t.hover()).border_1().border_color(t.ring())
                                })
                                .on_click(cx.listener(|this, _, _, cx| this.close_thread(cx)))
                                .child(icon("x", 16., t.muted())),
                        ),
                )
                .child(
                    div()
                        .id("thread-replies")
                        .flex()
                        .flex_col()
                        .flex_1()
                        .min_h_0()
                        .overflow_y_scroll()
                        .pt(px(12.))
                        .when(loading, |d| {
                            d.child(
                                div()
                                    .id("thread-loading")
                                    .role(Role::Status)
                                    .aria_label(cat::CHAT_THREAD_LOADING)
                                    .test_support()
                                    .px(px(16.))
                                    .text_size(px(12.5))
                                    .text_color(t.muted())
                                    .child(cat::CHAT_THREAD_LOADING),
                            )
                        })
                        .when(failed, |d| {
                            d.child(
                                div()
                                    .id("thread-error")
                                    .role(Role::Alert)
                                    .aria_label(cat::CHAT_THREAD_ERROR)
                                    .test_support()
                                    .px(px(16.))
                                    .text_size(px(12.5))
                                    .text_color(t.muted())
                                    .child(cat::CHAT_THREAD_ERROR),
                            )
                        })
                        .children(root.as_ref().map(&line))
                        .when(root.is_some(), |d| {
                            d.child(
                                div()
                                    .flex()
                                    .items_center()
                                    .gap(px(12.))
                                    .flex_none()
                                    .mx(px(16.))
                                    .my(px(10.))
                                    .text_size(px(12.))
                                    .font_weight(FontWeight::SEMIBOLD)
                                    .text_color(t.muted())
                                    .child(div().flex_1().h(px(1.)).bg(t.line()))
                                    .child(rule)
                                    .child(div().flex_1().h(px(1.)).bg(t.line())),
                            )
                        })
                        .when(
                            root.is_some() && replies.is_empty() && pending.is_empty(),
                            |d| {
                                d.child(
                                    div()
                                        .px(px(16.))
                                        .text_size(px(12.5))
                                        .text_color(t.muted())
                                        .child(cat::CHAT_THREAD_EMPTY),
                                )
                            },
                        )
                        .children(replies.iter().map(&line))
                        .children(pending.iter().map(&reply_state)),
                )
                .child(
                    div()
                        .id("thread-also")
                        .role(Role::CheckBox)
                        .aria_label(cat::CHAT_THREAD_ALSO_SEND)
                        .aria_toggled(if also {
                            gpui_kit::Toggled::True
                        } else {
                            gpui_kit::Toggled::False
                        })
                        .test_support()
                        .flex()
                        .items_center()
                        .gap(px(8.))
                        .flex_none()
                        .px(px(16.))
                        .pb(px(8.))
                        .text_size(px(12.5))
                        .cursor_pointer()
                        .tab_index(0)
                        .on_click(cx.listener(|this, _, _, cx| this.toggle_also_to_channel(cx)))
                        .child(
                            div()
                                .flex()
                                .items_center()
                                .justify_center()
                                .size(px(15.))
                                .rounded(px(3.))
                                .border_1()
                                .border_color(if also { t.accent() } else { t.line_strong() })
                                .when(also, |d| {
                                    d.bg(t.accent()).child(icon("check", 11., t.on_accent()))
                                }),
                        )
                        .child(cat::CHAT_THREAD_ALSO_SEND),
                )
                .child(self.composer_box(
                    t,
                    "thread-composer",
                    &composer,
                    copy::CHAT_THREAD_PLACEHOLDER.to_owned(),
                    space.can_post,
                    window,
                    cx,
                ))
                .into_any_element(),
        )
    }
}

fn file_card(file: &nx_api::chat::Attachment, t: Theme) -> impl IntoElement {
    div()
        .flex()
        .items_center()
        .gap(px(10.))
        .mt(px(6.))
        .px(px(12.))
        .py(px(8.))
        .max_w(px(280.))
        .rounded(px(8.))
        .border_1()
        .border_color(t.line())
        .child(icon("file-text", 16., t.muted()))
        .child(
            div()
                .min_w_0()
                .child(
                    div()
                        .text_size(px(12.5))
                        .font_weight(FontWeight::MEDIUM)
                        .truncate()
                        .child(file.name.clone()),
                )
                .child(
                    div()
                        .text_size(px(11.5))
                        .text_color(t.muted())
                        .child(size_label(file.size_bytes)),
                ),
        )
}

fn size_label(bytes: i64) -> String {
    match bytes {
        b if b >= 1_048_576 => format!("{:.1} MB", b as f64 / 1_048_576.),
        b if b >= 1024 => format!("{} KB", b / 1024),
        b => format!("{b} B"),
    }
}

impl Render for ChatView {
    fn render(&mut self, window: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        div()
            .id("chat")
            .role(Role::Group)
            .aria_label(copy::NAV_CHAT)
            .test_support()
            .flex()
            .flex_1()
            .min_h_0()
            .bg(t.page())
            .child(self.sidebar(t, cx))
            .child(self.conversation(t, window, cx))
            .children(self.thread_panel(t, window, cx))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::{FixedOffset, TimeZone};

    #[test]
    fn a_stamp_is_the_clock_today_with_the_day_before_and_the_date_after() {
        let off = FixedOffset::east_opt(0).expect("offset");
        let at = |d, h, m| {
            Utc.with_ymd_and_hms(2026, 12, d, h, m, 0)
                .single()
                .expect("time")
        };
        let now = at(5, 12, 0);
        assert_eq!(stamp(at(5, 9, 15), now, off), "09:15");
        assert_eq!(stamp(at(4, 16, 40), now, off), "Hôm qua 16:40");
        assert_eq!(stamp(at(1, 8, 5), now, off), "01/12 08:05");
    }

    #[test]
    fn who_is_typing_reads_as_one_two_or_several() {
        let n = |s: &str| s.to_owned();
        assert_eq!(typing_line(&[]), "");
        assert_eq!(
            typing_line(&[n("Phan Ngọc Anh")]),
            "Phan Ngọc Anh đang nhập…"
        );
        assert_eq!(typing_line(&[n("A"), n("B")]), "A và B đang nhập…");
        assert_eq!(
            typing_line(&[n("A"), n("B"), n("C")]),
            cat::CHAT_TYPING_SEVERAL
        );
    }

    #[test]
    fn a_file_size_is_short() {
        assert_eq!(size_label(500), "500 B");
        assert_eq!(size_label(48 * 1024), "48 KB");
        assert_eq!(size_label(3 * 1_048_576), "3.0 MB");
    }
}
