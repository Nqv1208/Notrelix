//! Quick-Add: a small window that creates an item from anywhere. The global hotkey opens it even while another app is in
//! front. It creates the item through the API, then refreshes everything the work feed shows.
//!
//! The form is the board's: a title, a description and four choices (board, status, person in charge, due day). A new
//! item starts in the board's first list; the status and person are set after it exists when they differ from what a
//! new item gets.
use crate::{copy, deps::Deps, format, home_catalog as cat, queries};
use chrono::{DateTime, Datelike, Duration, FixedOffset, TimeZone, Utc};
use gpui_kit::{
    AnyElement, AnyWindowHandle, App, AppContext, Bounds, Context, Entity, FocusHandle, FontWeight,
    Global, InteractiveElement, IntoElement, ParentElement, Render, Role, SharedString,
    StatefulInteractiveElement, Styled, Subscription, Window, WindowBackgroundAppearance,
    WindowBounds, WindowKind, WindowOptions,
    base::TestSupportExt,
    component::{
        Sizable, Size,
        input::{Escape, Input, InputEvent, InputState},
    },
    div, point,
    prelude::FluentBuilder,
    px, size,
};
use nx_api::{
    AccountScope, Api, ApiError, ErrorKind,
    cache::{Phase, Query, QueryCache},
    home::{Board, Bucket, Space},
    keys,
    search::{BoardForm, CreateFailure, NewItem},
};
use nx_ui::{Avatar, Button, Dismiss, Theme, icon, inset_line};
use std::rc::Rc;
use uuid::Uuid;

/// The window's width and its height with nothing open; an open choice list grows it.
pub const WIDTH: f32 = 680.;
pub const HEIGHT: f32 = 245.;
const LIST_ROW: f32 = 32.;
const LIST_ROWS_MAX: usize = 6;

// ─── Logic ──────────────────────────────────────────────────────────────────────────────────────────────────

/// Why an item cannot be created yet.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Invalid {
    NameMissing,
    NoBoard,
    /// The board is still being read.
    Loading,
    /// The board could not be read. Trying to create again reads it again.
    LoadFailed,
    /// The board has no list to put an item in.
    NoList,
}

impl Invalid {
    pub fn line(self) -> &'static str {
        match self {
            Self::NameMissing => copy::QA_NAME_MISSING,
            Self::NoBoard => copy::QA_NO_BOARD,
            Self::Loading => copy::QA_LOADING_BOARD,
            Self::LoadFailed => copy::QA_LOAD_FAILED,
            Self::NoList => copy::QA_NO_LIST,
        }
    }
}

/// What may be created from the form as it stands: a name, a board that has a list to put the item in.
pub fn validate(
    title: &str,
    board: Option<Uuid>,
    form: Option<&BoardForm>,
) -> Result<Uuid, Invalid> {
    if title.trim().is_empty() {
        return Err(Invalid::NameMissing);
    }
    let board = board.ok_or(Invalid::NoBoard)?;
    let form = form.ok_or(Invalid::Loading)?;
    if form.groups.is_empty() {
        return Err(Invalid::NoList);
    }
    Ok(board)
}

/// The due-day choices of the form.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default)]
pub enum Due {
    #[default]
    None,
    Today,
    Tomorrow,
    /// The Friday of this week (the next one on a weekend).
    EndOfWeek,
    NextWeek,
}

impl Due {
    pub const ALL: [Due; 5] = [
        Self::None,
        Self::Today,
        Self::Tomorrow,
        Self::EndOfWeek,
        Self::NextWeek,
    ];

    /// The start of the chosen day for the person's calendar, as a UTC instant.
    pub fn at(self, now: DateTime<Utc>, offset: FixedOffset) -> Option<DateTime<Utc>> {
        let today = now.with_timezone(&offset).date_naive();
        let days = match self {
            Self::None => return None,
            Self::Today => 0,
            Self::Tomorrow => 1,
            Self::EndOfWeek => (12 - i64::from(today.weekday().num_days_from_sunday())) % 7,
            Self::NextWeek => 7,
        };
        let day = today + Duration::days(days);
        offset
            .from_local_datetime(&day.and_hms_opt(0, 0, 0)?)
            .single()
            .map(|t| t.with_timezone(&Utc))
    }

    pub fn label(self, now: DateTime<Utc>, offset: FixedOffset) -> String {
        match self.at(now, offset) {
            None => copy::QA_DUE_NONE.to_owned(),
            Some(at) => format::day_label(at, offset),
        }
    }

    fn choice(self) -> &'static str {
        match self {
            Self::None => copy::QA_DUE_NONE,
            Self::Today => copy::QA_DUE_TODAY,
            Self::Tomorrow => copy::QA_DUE_TOMORROW,
            Self::EndOfWeek => copy::QA_DUE_END_OF_WEEK,
            Self::NextWeek => copy::QA_DUE_NEXT_WEEK,
        }
    }
}

/// The line for a creation that was refused.
pub fn failure_line(error: &ApiError) -> &'static str {
    match error.kind {
        ErrorKind::Network => copy::QA_NETWORK,
        ErrorKind::Forbidden => copy::QA_FORBIDDEN,
        _ => copy::QA_FAILED,
    }
}

// ─── The window ─────────────────────────────────────────────────────────────────────────────────────────────

pub struct Args {
    pub api: Api,
    pub scope: AccountScope,
    pub deps: Deps,
    pub workspace: Uuid,
    pub workspace_name: String,
    /// The board to start on, when one is known.
    pub board: Option<Uuid>,
}

/// The open Quick-Add window, so a second press of the hotkey brings it forward instead of opening another.
#[derive(Default)]
struct OpenWindow(Option<(AnyWindowHandle, Entity<QuickAdd>)>);

impl Global for OpenWindow {}

/// The open Quick-Add window and its view (the journey example and tests drive it).
pub fn current(cx: &App) -> Option<(AnyWindowHandle, Entity<QuickAdd>)> {
    cx.try_global::<OpenWindow>().and_then(|w| w.0.clone())
}

/// Opens Quick-Add, or brings the open one forward. It does not activate the app: opened from another app's window it
/// floats over that app, and the main window stays where it is.
pub fn open(args: Args, cx: &mut App) {
    if let Some(handle) = cx
        .try_global::<OpenWindow>()
        .and_then(|w| w.0.as_ref().map(|(h, _)| *h))
        && handle
            .update(cx, |_, window, _| window.activate_window())
            .is_ok()
    {
        return;
    }
    let bounds = Bounds::centered(None, size(px(WIDTH), px(HEIGHT)), cx);
    let options = WindowOptions {
        window_bounds: Some(WindowBounds::Windowed(Bounds {
            origin: point(bounds.origin.x, bounds.origin.y - px(120.)),
            size: bounds.size,
        })),
        titlebar: None,
        kind: WindowKind::PopUp,
        is_movable: true,
        is_resizable: false,
        is_minimizable: false,
        window_background: WindowBackgroundAppearance::Transparent,
        ..Default::default()
    };
    let opened = gpui_kit::open_window(options, cx, move |window, cx| {
        nx_ui::theme::follow_system(window, cx);
        cx.new(|cx| QuickAdd::new(args, window, cx))
    });
    match opened {
        Ok((handle, view)) => cx.set_global(OpenWindow(Some((handle, view)))),
        Err(error) => eprintln!("notrelix: cannot open Quick-Add: {error}"),
    }
}

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Choice {
    Board,
    Status,
    Assignee,
    Due,
}

enum Stage {
    Editing,
    Creating,
    /// The item exists but its status or person was not set: only "Đóng" is left.
    Partial,
}

pub struct QuickAdd {
    api: Api,
    scope: AccountScope,
    deps: Deps,
    workspace: Uuid,
    workspace_name: String,
    title: Entity<InputState>,
    description: Entity<InputState>,
    boards: Query<Vec<Board>>,
    recents: Query<Vec<Uuid>>,
    spaces: Query<Vec<Space>>,
    board: Option<Uuid>,
    form: Option<Query<BoardForm>>,
    status: Option<Uuid>,
    assignee: Option<Uuid>,
    due: Due,
    open_choice: Option<Choice>,
    focus: [FocusHandle; 4],
    invalid: Option<Invalid>,
    failure: Option<&'static str>,
    stage: Stage,
    form_subscription: Option<Subscription>,
    _subscriptions: Vec<Subscription>,
}

impl QuickAdd {
    pub fn new(args: Args, window: &mut Window, cx: &mut Context<Self>) -> Self {
        let Args {
            api,
            scope,
            deps,
            workspace,
            workspace_name,
            board,
        } = args;
        let title = cx.new(|cx| InputState::new(window, cx).placeholder(copy::QA_NAME_PLACEHOLDER));
        let description =
            cx.new(|cx| InputState::new(window, cx).placeholder(copy::QA_DESC_PLACEHOLDER));
        let boards = queries::boards(cx, &api, workspace);
        let recents = queries::recent_boards(cx, &api, workspace);
        let spaces = queries::space_tree(cx, &api, workspace);
        let mut subscriptions = vec![
            cx.observe(&boards.entity, |this, _, cx| this.ensure_board(cx)),
            cx.observe(&recents.entity, |this, _, cx| this.ensure_board(cx)),
            cx.observe(&spaces.entity, |_, _, cx| cx.notify()),
        ];
        for field in [&title, &description] {
            subscriptions.push(cx.subscribe_in(
                field,
                window,
                |this, _, event: &InputEvent, window, cx| match event {
                    InputEvent::PressEnter { .. } => this.submit(window, cx),
                    InputEvent::Change => {
                        // Typing clears what was said about the last attempt.
                        this.invalid = None;
                        this.failure = None;
                        cx.notify();
                    }
                    InputEvent::Focus | InputEvent::Blur => {
                        let _ = window;
                        cx.notify()
                    }
                },
            ));
        }
        title.update(cx, |input, cx| input.focus(window, cx));
        let mut this = Self {
            api,
            scope,
            deps,
            workspace,
            workspace_name,
            title,
            description,
            boards,
            recents,
            spaces,
            board: None,
            form: None,
            status: None,
            assignee: None,
            due: Due::None,
            open_choice: None,
            focus: [
                cx.focus_handle(),
                cx.focus_handle(),
                cx.focus_handle(),
                cx.focus_handle(),
            ],
            invalid: None,
            failure: None,
            stage: Stage::Editing,
            form_subscription: None,
            _subscriptions: subscriptions,
        };
        match board {
            Some(board) => this.pick_board(board, cx),
            None => this.ensure_board(cx),
        }
        this
    }

    /// Starts on the board opened last, or the first board there is, until one is chosen.
    fn ensure_board(&mut self, cx: &mut Context<Self>) {
        if self.board.is_none() {
            let boards = match self.boards.read(cx).phase() {
                Phase::Ready { data, .. } => data.clone(),
                _ => Vec::new(),
            };
            let last = match self.recents.read(cx).phase() {
                Phase::Ready { data, .. } => data
                    .iter()
                    .find(|id| boards.iter().any(|b| b.id == **id))
                    .copied(),
                _ => None,
            };
            if let Some(id) = last.or_else(|| boards.first().map(|b| b.id)) {
                self.pick_board(id, cx);
            }
        }
        cx.notify();
    }

    fn pick_board(&mut self, board: Uuid, cx: &mut Context<Self>) {
        self.board = Some(board);
        self.status = None;
        self.assignee = None;
        // What was said about the choice of board before this one is not true of this one.
        self.invalid.take_if(|i| *i != Invalid::NameMissing);
        let form = queries::board_form(cx, &self.api, self.workspace, board);
        self.form_subscription =
            Some(cx.observe(&form.entity, |this, _, cx| this.form_changed(cx)));
        self.form = Some(form);
        cx.notify();
    }

    /// The line that says the board is loading follows the board: it goes when the board is there, and says so when
    /// the board could not be read. Nothing is created until the person asks again.
    fn form_changed(&mut self, cx: &mut Context<Self>) {
        if matches!(self.invalid, Some(Invalid::Loading | Invalid::LoadFailed)) {
            self.invalid = match self.form.as_ref().map(|f| f.read(cx).phase()) {
                Some(Phase::Loading) => Some(Invalid::Loading),
                Some(Phase::Failed(_)) => Some(Invalid::LoadFailed),
                Some(Phase::Ready { .. }) | None => None,
            };
        }
        cx.notify();
    }

    pub fn board(&self) -> Option<Uuid> {
        self.board
    }

    /// The board's lists, statuses and people have arrived: a creation can run.
    pub fn is_ready(&self, cx: &App) -> bool {
        self.form_data(cx).is_some()
    }

    pub fn is_creating(&self) -> bool {
        matches!(self.stage, Stage::Creating)
    }

    /// Fills the title and the description as the person would type them (tests and screenshots).
    pub fn fill(
        &mut self,
        title: &str,
        description: &str,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) {
        self.title
            .update(cx, |input, cx| input.set_value(title, window, cx));
        self.description
            .update(cx, |input, cx| input.set_value(description, window, cx));
        self.invalid = None;
        self.failure = None;
    }

    pub fn set_due(&mut self, due: Due, cx: &mut Context<Self>) {
        self.due = due;
        cx.notify();
    }

    /// Draws the form as it is while a creation waits for the server (screenshots).
    #[doc(hidden)]
    pub fn hold_creating(&mut self, cx: &mut Context<Self>) {
        self.stage = Stage::Creating;
        cx.notify();
    }

    pub fn invalid(&self) -> Option<Invalid> {
        self.invalid
    }

    pub fn failure(&self) -> Option<&'static str> {
        self.failure
    }

    fn form_data<'a>(&'a self, cx: &'a App) -> Option<&'a BoardForm> {
        match self.form.as_ref()?.read(cx).phase() {
            Phase::Ready { data, .. } => Some(data),
            _ => None,
        }
    }

    pub fn submit(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        if !matches!(self.stage, Stage::Editing) {
            return;
        }
        let title = self.title.read(cx).value().to_string();
        let checked = validate(&title, self.board, self.form_data(cx));
        let board = match checked {
            Ok(board) => board,
            Err(invalid) => {
                self.invalid = Some(invalid);
                // A board that could not be read is read again, or the form would say that it is loading for ever.
                if let Some(form) = &self.form
                    && invalid == Invalid::Loading
                    && matches!(form.read(cx).phase(), Phase::Failed(_))
                {
                    form.refetch(cx);
                }
                cx.notify();
                return;
            }
        };
        self.invalid = None;
        self.failure = None;
        self.stage = Stage::Creating;
        let description = self.description.read(cx).value().trim().to_owned();
        let me = self.scope.user.id.parse::<Uuid>().ok();
        // A new item has no status and nobody in charge: the form shows the first status and the creator, so both are
        // written.
        let (status, group) = {
            let form = self.form_data(cx);
            let status = form.and_then(|f| {
                self.status
                    .and_then(|id| f.statuses.iter().find(|s| s.id == id))
                    .or(f.statuses.first())
            });
            (status.map(|s| s.id), form.and_then(|f| f.group_for(status)))
        };
        let Some(group) = group else {
            self.stage = Stage::Editing;
            self.invalid = Some(Invalid::NoList);
            cx.notify();
            return;
        };
        let item = NewItem {
            board,
            group,
            title: title.trim().to_owned(),
            description: (!description.is_empty()).then_some(description),
            due: self.due.at(self.deps.now(), self.deps.offset),
            status,
            assignee: self.assignee.or(me),
        };
        let api = self.api.clone();
        let feeds = keys::feed_write_scope(self.scope.account_id, self.workspace);
        cx.notify();
        cx.spawn_in(window, async move |this, cx| {
            let result = api.create_item(item).await;
            this.update_in(cx, |this, window, cx| {
                match result {
                    Ok(_) => {
                        this.refresh(&feeds, cx);
                        window.remove_window();
                    }
                    Err(CreateFailure::Failed(error)) => {
                        this.stage = Stage::Editing;
                        this.failure = Some(failure_line(&error));
                    }
                    Err(CreateFailure::Partial(..)) => {
                        this.refresh(&feeds, cx);
                        this.stage = Stage::Partial;
                        this.failure = Some(copy::QA_PARTIAL);
                    }
                }
                cx.notify();
            })
            .ok();
        })
        .detach();
    }

    /// The item exists: what the work feed shows is out of date now.
    fn refresh(&mut self, feeds: &[nx_api::cache::Key], cx: &mut Context<Self>) {
        for key in feeds {
            QueryCache::invalidate(cx, key);
        }
    }

    pub fn close(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        if let Some(choice) = self.open_choice.take() {
            // Esc closes the open list first and gives the focus back to the choice that opened it.
            self.focus[choice as usize].focus(window, cx);
            self.resize(window);
            cx.notify();
            return;
        }
        window.remove_window();
    }

    /// Opens the list of `choice`, or closes it when it is the one open.
    pub fn toggle(&mut self, choice: Choice, window: &mut Window, cx: &mut Context<Self>) {
        self.open_choice = (self.open_choice != Some(choice)).then_some(choice);
        self.resize(window);
        cx.notify();
    }

    /// The window grows in place for an open list and shrinks back when it closes.
    fn resize(&self, window: &mut Window) {
        window.resize(size(px(WIDTH), px(HEIGHT + self.list_height())));
    }

    fn list_height(&self) -> f32 {
        match self.open_choice {
            Some(choice) => {
                let rows = match choice {
                    Choice::Due => Due::ALL.len(),
                    _ => 6,
                };
                rows.min(LIST_ROWS_MAX) as f32 * LIST_ROW + 12.
            }
            None => 0.,
        }
    }

    // ─── Drawing ───────────────────────────────────────────────────────────────────────────────────────────

    fn board_name(&self, cx: &App) -> String {
        let boards = match self.boards.read(cx).phase() {
            Phase::Ready { data, .. } => data.clone(),
            _ => Vec::new(),
        };
        self.board
            .and_then(|id| boards.iter().find(|b| b.id == id))
            .map(|b| b.title.clone())
            .unwrap_or_else(|| copy::QA_BOARD_LABEL.to_owned())
    }

    fn place(&self, cx: &App) -> String {
        let boards = match self.boards.read(cx).phase() {
            Phase::Ready { data, .. } => data.clone(),
            _ => Vec::new(),
        };
        let board = self.board.and_then(|id| boards.iter().find(|b| b.id == id));
        let space = board
            .and_then(|b| b.space_name.clone())
            .or_else(|| {
                let id = board?.space_id?;
                match self.spaces.read(cx).phase() {
                    Phase::Ready { data, .. } => {
                        data.iter().find(|s| s.id == id).map(|s| s.name.clone())
                    }
                    _ => None,
                }
            })
            .unwrap_or_default();
        [space, board.map(|b| b.title.clone()).unwrap_or_default()]
            .into_iter()
            .filter(|p| !p.is_empty())
            .collect::<Vec<_>>()
            .join(" · ")
    }

    fn choice_chip(
        &self,
        t: Theme,
        choice: Choice,
        label: &'static str,
        leading: AnyElement,
        text: String,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let id = match choice {
            Choice::Board => "qa-board",
            Choice::Status => "qa-status",
            Choice::Assignee => "qa-assignee",
            Choice::Due => "qa-due",
        };
        let open = self.open_choice == Some(choice);
        let focus = self.focus[choice as usize].clone();
        div()
            .id(id)
            .role(Role::Button)
            .aria_label(SharedString::from(format!("{label}: {text}")))
            .aria_expanded(open)
            .test_support()
            .track_focus(&focus)
            .tab_index(0)
            .flex()
            .items_center()
            .gap(px(6.))
            .h(px(30.))
            .px(px(10.))
            .rounded(px(8.))
            .bg(t.surface())
            .shadow(vec![inset_line(t.line_strong())])
            .text_size(px(12.5))
            .font_weight(FontWeight::MEDIUM)
            .whitespace_nowrap()
            .cursor_pointer()
            .hover(move |s| s.bg(t.hover()))
            .focus_visible(move |s| s.shadow(vec![nx_ui::focus_ring(t.ring())]))
            .on_click(cx.listener(move |this, _, window, cx| this.toggle(choice, window, cx)))
            .child(leading)
            .child(SharedString::from(text))
            .child(icon("chevron-down", 13., t.muted()))
            .into_any_element()
    }

    /// The list under the choices while one is open: (label, is the current one, what picking it does).
    fn list(&self, t: Theme, choice: Choice, cx: &mut Context<Self>) -> AnyElement {
        type Pick = Box<dyn Fn(&mut QuickAdd, &mut Context<QuickAdd>)>;
        let mut items: Vec<(String, bool, Pick)> = Vec::new();
        match choice {
            Choice::Board => {
                let boards = match self.boards.read(cx).phase() {
                    Phase::Ready { data, .. } => data.clone(),
                    _ => Vec::new(),
                };
                for b in boards {
                    let id = b.id;
                    items.push((
                        b.title.clone(),
                        self.board == Some(id),
                        Box::new(move |this, cx| this.pick_board(id, cx)),
                    ));
                }
            }
            Choice::Status => {
                for s in self
                    .form_data(cx)
                    .map(|f| f.statuses.clone())
                    .unwrap_or_default()
                {
                    let id = s.id;
                    let current = self.status == Some(id)
                        || (self.status.is_none()
                            && self
                                .form_data(cx)
                                .and_then(|f| f.statuses.first().map(|f| f.id))
                                == Some(id));
                    items.push((
                        s.name,
                        current,
                        Box::new(move |this, _| this.status = Some(id)),
                    ));
                }
            }
            Choice::Assignee => {
                for p in self
                    .form_data(cx)
                    .map(|f| f.people.clone())
                    .unwrap_or_default()
                {
                    let id = p.id;
                    let current = self.assignee == Some(id)
                        || (self.assignee.is_none() && self.scope.user.id == id.to_string());
                    items.push((
                        p.name,
                        current,
                        Box::new(move |this, _| this.assignee = Some(id)),
                    ));
                }
            }
            Choice::Due => {
                for due in Due::ALL {
                    items.push((
                        due.choice().to_owned(),
                        self.due == due,
                        Box::new(move |this, _| this.due = due),
                    ));
                }
            }
        }
        let rows = items.len().min(LIST_ROWS_MAX);
        let _ = rows;
        div()
            .id("qa-list")
            .test_support()
            .role(Role::List)
            .aria_label(match choice {
                Choice::Board => copy::QA_BOARD_LABEL,
                Choice::Status => copy::QA_STATUS_LABEL,
                Choice::Assignee => copy::QA_ASSIGNEE_LABEL,
                Choice::Due => copy::QA_DUE_LABEL,
            })
            .flex()
            .flex_col()
            .mt(px(8.))
            .p(px(6.))
            .max_h(px(LIST_ROWS_MAX as f32 * LIST_ROW + 12.))
            .overflow_y_scroll()
            .rounded(px(10.))
            .shadow(vec![inset_line(t.line())])
            .children(
                items
                    .into_iter()
                    .enumerate()
                    .map(|(i, (label, current, pick))| {
                        let pick = Rc::new(pick);
                        div()
                            .id(("qa-option", i))
                            .role(Role::ListItem)
                            .aria_label(SharedString::from(label.clone()))
                            .aria_selected(current)
                            .test_support()
                            .flex()
                            .items_center()
                            .flex_none()
                            .gap(px(8.))
                            .h(px(LIST_ROW))
                            .px(px(8.))
                            .rounded(px(6.))
                            .text_size(px(13.))
                            .cursor_pointer()
                            .tab_index(0)
                            .when(current, |d| {
                                d.bg(t.selected()).font_weight(FontWeight::SEMIBOLD)
                            })
                            .hover(move |s| s.bg(t.hover()))
                            .on_click(cx.listener(move |this, _, window, cx| {
                                pick(this, cx);
                                this.open_choice = None;
                                this.focus[choice as usize].focus(window, cx);
                                this.resize(window);
                                cx.notify();
                            }))
                            .child(
                                div()
                                    .w(px(14.))
                                    .flex_none()
                                    .when(current, |d| d.child(icon("check", 14., t.accent_ink()))),
                            )
                            .child(SharedString::from(label))
                    }),
            )
            .into_any_element()
    }
}

impl Render for QuickAdd {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let now = self.deps.now();
        let offset = self.deps.offset;
        let statuses = self
            .form_data(cx)
            .map(|f| f.statuses.clone())
            .unwrap_or_default();
        let status = statuses
            .iter()
            .find(|s| Some(s.id) == self.status)
            .or(statuses.first())
            .cloned();
        let people = self
            .form_data(cx)
            .map(|f| f.people.clone())
            .unwrap_or_default();
        let me = self.scope.user.id.clone();
        let who = self
            .assignee
            .and_then(|id| people.iter().find(|p| p.id == id).map(|p| p.name.clone()))
            .unwrap_or_else(|| self.scope.user.name.clone());
        let who_id: Option<Uuid> = self.assignee.or(me.parse().ok());
        let creating = self.is_creating();
        let partial = matches!(self.stage, Stage::Partial);
        let message = self
            .invalid
            .map(Invalid::line)
            .or(self.failure)
            .map(SharedString::from);
        let place = self.place(cx);
        let board_chip = self.choice_chip(
            t,
            Choice::Board,
            copy::QA_BOARD_LABEL,
            icon("kanban", 14., t.text()).into_any_element(),
            self.board_name(cx),
            cx,
        );
        let status_chip = self.choice_chip(
            t,
            Choice::Status,
            copy::QA_STATUS_LABEL,
            div()
                .size(px(8.))
                .rounded_full()
                .bg(t.status_dot(match status.as_ref().map(|s| s.bucket) {
                    Some(Bucket::Doing) => nx_ui::StatusTone::Doing,
                    Some(Bucket::Review) => nx_ui::StatusTone::Review,
                    Some(Bucket::Done) => nx_ui::StatusTone::Done,
                    _ => nx_ui::StatusTone::Todo,
                }))
                .into_any_element(),
            status
                .as_ref()
                .map(|s| s.name.clone())
                .unwrap_or_else(|| copy::QA_STATUS_LABEL.to_owned()),
            cx,
        );
        let assignee_chip = self.choice_chip(
            t,
            Choice::Assignee,
            copy::QA_ASSIGNEE_LABEL,
            Avatar::new(
                "qa-assignee-avatar",
                who.clone(),
                format::person_initials(&who),
            )
            .size(20.)
            .tone(format::person_tone(who_id))
            .into_any_element(),
            who.clone(),
            cx,
        );
        let due_chip = self.choice_chip(
            t,
            Choice::Due,
            copy::QA_DUE_LABEL,
            icon("calendar", 14., t.text()).into_any_element(),
            self.due.label(now, offset),
            cx,
        );
        let list = self.open_choice.map(|choice| self.list(t, choice, cx));
        let ws = self.workspace_name.clone();
        div()
            .id("quick-add")
            .size_full()
            .flex()
            .flex_col()
            .rounded(px(14.))
            .overflow_hidden()
            .bg(t.surface())
            .text_color(t.text())
            .font_family(nx_ui::FONT_SANS)
            .text_size(px(13.))
            .line_height(px(18.))
            .px(px(20.))
            .pt(px(18.))
            .pb(px(16.))
            .role(Role::Dialog)
            .aria_label(copy::QA_TITLE)
            .key_context("NxOverlay")
            .test_support()
            .on_action(cx.listener(|this, _: &Dismiss, window, cx| this.close(window, cx)))
            .on_action(cx.listener(|this, _: &Escape, window, cx| this.close(window, cx)))
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_between()
                    .child(
                        div()
                            .text_size(px(12.))
                            .font_weight(FontWeight::SEMIBOLD)
                            .text_color(t.muted())
                            .child(SharedString::from(format!("{} · {}", copy::QA_TITLE, ws))),
                    )
                    .child(
                        div()
                            .id("qa-close")
                            .role(Role::Button)
                            .aria_label(copy::QA_CLOSE)
                            .test_support()
                            .flex()
                            .items_center()
                            .justify_center()
                            .size(px(28.))
                            .mr(px(-6.))
                            .rounded(px(7.))
                            .cursor_pointer()
                            .tab_index(0)
                            .hover(move |s| s.bg(t.hover()))
                            .focus_visible(move |s| s.shadow(vec![nx_ui::focus_ring(t.ring())]))
                            .on_click(cx.listener(|_, _, window, _| window.remove_window()))
                            .child(icon("x", 15., t.muted())),
                    ),
            )
            .child(
                div()
                    .id("qa-title")
                    .mt(px(12.))
                    .ml(px(-6.))
                    .mr(px(-8.))
                    .text_size(px(20.))
                    .line_height(px(28.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .child(
                        Input::new(&self.title)
                            // The input draws 87.5% of the size it is given: 20px text.
                            .with_size(Size::Size(px(20. / 0.875)))
                            .h(px(28.))
                            // The input's own 20px line box would clip the descenders of 20px text.
                            .line_height(px(28.))
                            .aria_label(copy::QA_NAME_LABEL)
                            .appearance(false)
                            .bordered(false)
                            .focus_bordered(false),
                    ),
            )
            .child(
                div()
                    .id("qa-description")
                    .mt(px(6.))
                    .mx(px(-8.))
                    .text_size(px(14.))
                    .line_height(px(22.))
                    .child(
                        Input::new(&self.description)
                            .aria_label(copy::QA_DESC_LABEL)
                            .appearance(false)
                            .bordered(false)
                            .focus_bordered(false),
                    ),
            )
            .child(
                div()
                    .flex()
                    .flex_wrap()
                    .gap(px(8.))
                    .mt(px(14.))
                    .child(board_chip)
                    .child(status_chip)
                    .child(assignee_chip)
                    .child(due_chip),
            )
            .children(list)
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_between()
                    .mt(px(18.))
                    .pt(px(14.))
                    .border_t_1()
                    .border_color(t.line())
                    .child(match message {
                        Some(line) => div()
                            .id("qa-message")
                            .role(Role::Alert)
                            .aria_label(line.clone())
                            .test_support()
                            .text_size(px(12.5))
                            .text_color(t.danger())
                            .child(line)
                            .into_any_element(),
                        None => div()
                            .id("qa-place")
                            .text_size(px(12.5))
                            .text_color(t.muted())
                            .child(SharedString::from(place))
                            .into_any_element(),
                    })
                    .child(
                        div()
                            .flex()
                            .gap(px(8.))
                            .child(
                                Button::new(
                                    "qa-cancel",
                                    if partial {
                                        copy::QA_DONE
                                    } else {
                                        cat::LIST_ADD_CANCEL
                                    },
                                )
                                .ghost()
                                .on_click(cx.listener(|_, _, window, _| window.remove_window())),
                            )
                            .when(!partial, |d| {
                                d.child(
                                    Button::new("qa-create", cat::LIST_ADD_SUBMIT)
                                        .primary()
                                        .disabled(creating)
                                        .on_click(cx.listener(|this, _, window, cx| {
                                            this.submit(window, cx)
                                        })),
                                )
                            }),
                    ),
            )
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use nx_api::search::{BoardForm, GroupRef, StatusOption};

    fn form(group: Option<Uuid>) -> BoardForm {
        BoardForm {
            groups: group
                .map(|id| GroupRef {
                    id,
                    title: "Cần làm".into(),
                })
                .into_iter()
                .collect(),
            statuses: vec![StatusOption {
                id: Uuid::from_u128(5),
                name: "Cần làm".into(),
                bucket: Bucket::Todo,
            }],
            people: Vec::new(),
        }
    }

    #[test]
    fn an_item_needs_a_name_a_board_and_a_list() {
        let (b, g) = (Uuid::from_u128(1), Uuid::from_u128(2));
        assert_eq!(
            validate("  ", Some(b), Some(&form(Some(g)))),
            Err(Invalid::NameMissing)
        );
        assert_eq!(validate("Gửi báo cáo", None, None), Err(Invalid::NoBoard));
        assert_eq!(
            validate("Gửi báo cáo", Some(b), None),
            Err(Invalid::Loading)
        );
        assert_eq!(
            validate("Gửi báo cáo", Some(b), Some(&form(None))),
            Err(Invalid::NoList)
        );
        assert_eq!(
            validate(" Gửi báo cáo ", Some(b), Some(&form(Some(g)))),
            Ok(b)
        );
        // The name is checked first: an empty form says what to type, not what to choose.
        assert_eq!(validate("", None, None), Err(Invalid::NameMissing));
    }

    #[test]
    fn a_new_item_joins_the_list_named_like_its_status() {
        let todo = StatusOption {
            id: Uuid::from_u128(5),
            name: "To Do".into(),
            bucket: Bucket::Todo,
        };
        let form = BoardForm {
            groups: ["Backlog", "to do", "Done"]
                .iter()
                .enumerate()
                .map(|(i, t)| GroupRef {
                    id: Uuid::from_u128(i as u128 + 1),
                    title: (*t).into(),
                })
                .collect(),
            statuses: vec![todo.clone()],
            people: Vec::new(),
        };
        assert_eq!(form.group_for(Some(&todo)), Some(Uuid::from_u128(2)));
        let other = StatusOption {
            name: "Blocked".into(),
            ..todo
        };
        assert_eq!(
            form.group_for(Some(&other)),
            Some(Uuid::from_u128(1)),
            "else the first list"
        );
        assert_eq!(form.group_for(None), Some(Uuid::from_u128(1)));
        assert_eq!(BoardForm::default().group_for(None), None);
    }

    #[test]
    fn due_choices_are_the_persons_calendar_days() {
        let offset = FixedOffset::east_opt(7 * 3600).unwrap_or_else(|| unreachable!());
        // 02:00 UTC on Monday 12 Oct is 09:00 in +07: the same day, so Today starts at 17:00 UTC the day before.
        let now: DateTime<Utc> = "2026-10-12T02:00:00Z".parse().unwrap_or_default();
        assert_eq!(Due::None.at(now, offset), None);
        assert_eq!(
            Due::Today.at(now, offset),
            "2026-10-11T17:00:00Z".parse::<DateTime<Utc>>().ok()
        );
        assert_eq!(
            Due::Tomorrow.at(now, offset),
            "2026-10-12T17:00:00Z".parse::<DateTime<Utc>>().ok()
        );
        assert_eq!(Due::Tomorrow.label(now, offset), "Thứ Ba, 13/10");
        assert_eq!(Due::NextWeek.label(now, offset), "Thứ Hai, 19/10");
        assert_eq!(Due::EndOfWeek.label(now, offset), "Thứ Sáu, 16/10");
        // On a Friday it is that day; on a weekend the next Friday.
        let friday: DateTime<Utc> = "2026-10-16T03:00:00Z".parse().unwrap_or_default();
        assert_eq!(Due::EndOfWeek.label(friday, offset), "Thứ Sáu, 16/10");
        let sunday: DateTime<Utc> = "2026-10-18T03:00:00Z".parse().unwrap_or_default();
        assert_eq!(Due::EndOfWeek.label(sunday, offset), "Thứ Sáu, 23/10");
        assert_eq!(Due::None.label(now, offset), copy::QA_DUE_NONE);
        // Late in the evening there it is already the next day in UTC; the choice still follows the local day.
        let late: DateTime<Utc> = "2026-10-12T18:30:00Z".parse().unwrap_or_default();
        assert_eq!(Due::Today.label(late, offset), "Thứ Ba, 13/10");
    }

    #[test]
    fn a_refused_creation_says_what_to_do() {
        let of = |kind| ApiError {
            kind,
            status: None,
            code: None,
            message: None,
            retry_after: None,
            field_errors: Default::default(),
        };
        assert_eq!(failure_line(&of(ErrorKind::Network)), copy::QA_NETWORK);
        assert_eq!(failure_line(&of(ErrorKind::Forbidden)), copy::QA_FORBIDDEN);
        assert_eq!(failure_line(&of(ErrorKind::Server)), copy::QA_FAILED);
    }
}
