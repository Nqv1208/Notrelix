//! The window shell the signed-in person works in: the workspace rail, the sidebar with the Space tree, the header,
//! and the screen of the current route. Everything it shows reads through the query cache, scoped to the active
//! workspace; switching workspace builds the scoped reads again under the new workspace's keys.
use crate::{
    config, copy,
    deps::Deps,
    format,
    home::{self, HomeEvent, HomeView},
    home_catalog as cat, queries,
    route::Route,
    shell_state::ShellState,
    sidebar_tree::{self, RowKind},
};
use gpui_kit::{
    AnyElement, App, ClickEvent, Context, Entity, FocusHandle, FontWeight, InteractiveElement,
    IntoElement, ParentElement, Render, Role, SharedString, StatefulInteractiveElement, Styled,
    Subscription, Window, base::TestSupportExt, div, prelude::FluentBuilder, px,
};
use nx_api::{
    AccountScope, Api,
    cache::{Online, Phase, Query, QueryCache},
    home::{Board, Doc, InboxSummary, MyWork, Space, WorkspaceRow},
};
use nx_ui::{Avatar, Badge, Button, Dismiss, PopoverShell, SidebarItem, Theme, icon};
use std::{collections::HashSet, rc::Rc};
use uuid::Uuid;

/// The most an unread badge prints.
const BADGE_MAX: i32 = 99;

/// Starts a new item in the given workspace.
pub type AddItem = Rc<dyn Fn(Uuid, &mut App)>;

/// What later phases plug into. The defaults are what the app does today.
#[derive(Clone)]
pub struct Hooks {
    /// The header's search field and Cmd+K. Does nothing until the Command Palette exists.
    pub on_search: Rc<dyn Fn(&mut App)>,
    /// "Thêm việc" and the header's plus: gets the active workspace. Opens the web app's My work page, where an item
    /// is created, until the desktop has its own Quick-Add.
    pub on_add_item: AddItem,
}

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
enum Menu {
    Account,
    Workspaces,
}

/// The reads scoped to the active workspace.
struct Scoped {
    workspace: Uuid,
    my_work: Query<MyWork>,
    chat_unread: Query<i32>,
    spaces: Query<Vec<Space>>,
    boards: Query<Vec<Board>>,
    docs: Query<Vec<Doc>>,
}

pub struct Shell {
    api: Api,
    scope: AccountScope,
    deps: Deps,
    pub hooks: Hooks,
    state: ShellState,
    workspace: Option<Uuid>,
    route: Route,
    back: Vec<Route>,
    forward: Vec<Route>,
    sidebar_open: bool,
    menu: Option<Menu>,
    workspaces: Query<Vec<WorkspaceRow>>,
    inbox: Query<InboxSummary>,
    scoped: Option<Scoped>,
    home: Option<Entity<HomeView>>,
    online: Entity<Online>,
    menu_focus: FocusHandle,
    avatar_focus: FocusHandle,
    switcher_focus: FocusHandle,
    _subscriptions: Vec<Subscription>,
}

impl Shell {
    pub fn new(api: Api, scope: AccountScope, deps: Deps, cx: &mut Context<Self>) -> Self {
        let account = scope.account_id.unwrap_or(Uuid::nil());
        let state = deps
            .state_dir
            .as_deref()
            .map(ShellState::load)
            .unwrap_or_default();
        let workspaces = queries::workspaces(cx, &api, account);
        let inbox = queries::inbox_summary(cx, &api, account);
        let online = QueryCache::online(cx);
        let subscriptions = vec![
            cx.observe(&workspaces.entity, |_, _, cx| cx.notify()),
            cx.observe(&inbox.entity, |_, _, cx| cx.notify()),
            cx.observe(&online, |_, _, cx| cx.notify()),
        ];
        let open_url = deps.open_url.clone();
        let hooks = Hooks {
            on_search: Rc::new(|_| {}),
            on_add_item: Rc::new(move |workspace, cx| {
                open_url(
                    &format!("{}{}", config::web_url(), Route::MyWork.web_path(workspace)),
                    cx,
                )
            }),
        };
        let mut shell = Self {
            api,
            scope,
            deps,
            hooks,
            state,
            workspace: None,
            route: Route::Home,
            back: Vec::new(),
            forward: Vec::new(),
            sidebar_open: true,
            menu: None,
            workspaces,
            inbox,
            scoped: None,
            home: None,
            online,
            menu_focus: cx.focus_handle(),
            avatar_focus: cx.focus_handle(),
            switcher_focus: cx.focus_handle(),
            _subscriptions: subscriptions,
        };
        // The first choice is the first workspace bootstrap lists (the way the web picks one), not the first of the
        // rail's name order: the rail may still be reading its own list, and the choice must not move when it lands.
        let listed: Vec<Uuid> = shell.scope.workspaces.iter().map(|w| w.id).collect();
        let remembered = shell
            .state
            .workspace
            .get(&shell.scope.user.id)
            .copied()
            .filter(|id| listed.contains(id));
        if let Some(id) = remembered.or_else(|| listed.first().copied()) {
            shell.enter_workspace(id, cx);
        }
        shell
    }

    // ─── State the tests and the app read ───────────────────────────────────────────────────────────────────

    pub fn workspace(&self) -> Option<Uuid> {
        self.workspace
    }

    pub fn route(&self) -> &Route {
        &self.route
    }

    pub fn home(&self) -> Option<&Entity<HomeView>> {
        self.home.as_ref()
    }

    pub fn menu_open(&self) -> bool {
        self.menu.is_some()
    }

    /// The Spaces open in the sidebar now.
    pub fn open_spaces(&self, cx: &App) -> HashSet<Uuid> {
        let Some(scoped) = &self.scoped else {
            return HashSet::new();
        };
        let tops = match scoped.spaces.read(cx).phase() {
            Phase::Ready { data, .. } => sidebar_tree::top_level(data),
            _ => Vec::new(),
        };
        self.state
            .open_in(scoped.workspace, &tops)
            .into_iter()
            .collect()
    }

    // ─── Actions ────────────────────────────────────────────────────────────────────────────────────────────

    /// The workspaces the rail lists: the account's own read once it arrived, else what bootstrap said.
    fn rail_workspaces(&self, cx: &App) -> Vec<WorkspaceRow> {
        match self.workspaces.read(cx).phase() {
            Phase::Ready { data, .. } if !data.is_empty() => data.clone(),
            _ => {
                let mut rows: Vec<WorkspaceRow> = self
                    .scope
                    .workspaces
                    .iter()
                    .map(|w| WorkspaceRow {
                        id: w.id,
                        name: w.name.clone(),
                    })
                    .collect();
                rows.sort_by(|a, b| nx_api::home::natural_cmp(&a.name, &b.name));
                rows
            }
        }
    }

    pub fn workspace_name(&self, id: Uuid, cx: &App) -> String {
        self.rail_workspaces(cx)
            .into_iter()
            .find(|w| w.id == id)
            .map(|w| w.name)
            .unwrap_or_default()
    }

    /// Builds the reads of `id` and its Home. Everything the previous workspace showed is dropped (its cache stays,
    /// so coming back is instant and revalidates).
    fn enter_workspace(&mut self, id: Uuid, cx: &mut Context<Self>) {
        let my_work = queries::my_work(cx, &self.api, id);
        let chat_unread = queries::chat_unread(cx, &self.api, id);
        let spaces = queries::space_tree(cx, &self.api, id);
        let boards = queries::boards(cx, &self.api, id);
        let docs = queries::docs(cx, &self.api, id);
        let observed = [
            cx.observe(&my_work.entity, |_, _, cx| cx.notify()),
            cx.observe(&chat_unread.entity, |_, _, cx| cx.notify()),
            cx.observe(&spaces.entity, |_, _, cx| cx.notify()),
            cx.observe(&boards.entity, |_, _, cx| cx.notify()),
            cx.observe(&docs.entity, |_, _, cx| cx.notify()),
        ];
        // Keep the account-level observers (the first three), replace the scoped ones.
        self._subscriptions.truncate(3);
        self._subscriptions.extend(observed);
        self.workspace = Some(id);
        self.scoped = Some(Scoped {
            workspace: id,
            my_work,
            chat_unread,
            spaces,
            boards,
            docs,
        });
        self.route = Route::Home;
        self.back.clear();
        self.forward.clear();
        self.menu = None;
        self.home = None;
        self.ensure_home(cx);
        self.state.workspace.insert(self.scope.user.id.clone(), id);
        self.persist(cx);
        cx.notify();
    }

    fn ensure_home(&mut self, cx: &mut Context<Self>) {
        let Some(workspace) = self.workspace else {
            return;
        };
        if self.home.is_some() {
            return;
        }
        let view = home::new_view(
            self.api.clone(),
            workspace,
            self.workspace_name(workspace, cx),
            self.scope.user.name.clone(),
            self.scope.account_id,
            self.deps.clone(),
            cx,
        );
        self._subscriptions.push(cx.subscribe(
            &view,
            |this, _, event: &HomeEvent, cx| match event {
                HomeEvent::Open(route) => this.go(route.clone(), cx),
                HomeEvent::AddItem => this.add_item(cx),
            },
        ));
        self.home = Some(view);
    }

    pub fn switch_workspace(&mut self, id: Uuid, cx: &mut Context<Self>) {
        if self.workspace == Some(id) {
            self.menu = None;
            self.go(Route::Home, cx);
            return;
        }
        self.enter_workspace(id, cx);
    }

    pub fn go(&mut self, route: Route, cx: &mut Context<Self>) {
        self.menu = None;
        if route != self.route {
            let before = std::mem::replace(&mut self.route, route);
            self.back.push(before);
            self.forward.clear();
        }
        if self.route == Route::Home {
            self.ensure_home(cx);
        }
        cx.notify();
    }

    pub fn go_back(&mut self, cx: &mut Context<Self>) {
        if let Some(previous) = self.back.pop() {
            let current = std::mem::replace(&mut self.route, previous);
            self.forward.push(current);
            cx.notify();
        }
    }

    pub fn go_forward(&mut self, cx: &mut Context<Self>) {
        if let Some(next) = self.forward.pop() {
            let current = std::mem::replace(&mut self.route, next);
            self.back.push(current);
            cx.notify();
        }
    }

    pub fn open_search(&mut self, cx: &mut App) {
        (self.hooks.on_search)(cx);
    }

    pub fn add_item(&mut self, cx: &mut Context<Self>) {
        if let Some(workspace) = self.workspace {
            (self.hooks.on_add_item)(workspace, cx);
        }
    }

    /// Opens the page of the web app that shows the current route.
    fn open_on_web(&self, cx: &mut App) {
        if let Some(workspace) = self.workspace {
            let url = format!("{}{}", config::web_url(), self.route.web_path(workspace));
            (self.deps.open_url)(&url, cx);
        }
    }

    pub fn toggle_space(&mut self, space: Uuid, cx: &mut Context<Self>) {
        let Some(workspace) = self.workspace else {
            return;
        };
        let current: Vec<Uuid> = self.open_spaces(cx).into_iter().collect();
        // Keep the order the sidebar lists them in, not the hash order.
        let ordered = match self.scoped.as_ref().map(|s| s.spaces.read(cx).phase()) {
            Some(Phase::Ready { data, .. }) => data
                .iter()
                .map(|s| s.id)
                .filter(|id| current.contains(id))
                .collect(),
            _ => current,
        };
        self.state.toggle_space(workspace, ordered, space);
        self.persist(cx);
        cx.notify();
    }

    pub fn toggle_sidebar(&mut self, cx: &mut Context<Self>) {
        self.sidebar_open = !self.sidebar_open;
        cx.notify();
    }

    fn open_menu(&mut self, menu: Menu, window: &mut Window, cx: &mut Context<Self>) {
        self.menu = Some(menu);
        self.menu_focus.focus(window, cx);
        cx.notify();
    }

    /// Closes the open menu and puts focus back on the button that opened it.
    fn close_menu(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        let Some(menu) = self.menu.take() else { return };
        match menu {
            Menu::Account => self.avatar_focus.focus(window, cx),
            Menu::Workspaces => self.switcher_focus.focus(window, cx),
        }
        cx.notify();
    }

    pub fn sign_out(&mut self, cx: &mut Context<Self>) {
        self.menu = None;
        let api = self.api.clone();
        cx.spawn(async move |_, _| api.sign_out().await).detach();
        cx.notify();
    }

    fn persist(&self, cx: &mut Context<Self>) {
        let Some(dir) = self.deps.state_dir.clone() else {
            return;
        };
        let state = self.state.clone();
        cx.background_executor()
            .spawn(async move {
                if let Err(error) = state.save(&dir) {
                    eprintln!("notrelix: cannot save the shell state: {error}");
                }
            })
            .detach();
    }

    // ─── Badges ─────────────────────────────────────────────────────────────────────────────────────────────

    fn unread_of(&self, workspace: Uuid, cx: &App) -> (i32, bool) {
        match self.inbox.read(cx).phase() {
            Phase::Ready { data, .. } => data
                .of(workspace)
                .map_or((0, false), |w| (w.unread, w.has_mention)),
            _ => (0, false),
        }
    }

    /// Unread chat messages of the active workspace. Chat counts are read per workspace and only the active one is
    /// held, so the rail adds them for that workspace alone.
    fn chat_unread(&self, cx: &App) -> i32 {
        match self.scoped.as_ref().map(|s| s.chat_unread.read(cx).phase()) {
            Some(Phase::Ready { data, .. }) => *data,
            _ => 0,
        }
    }

    fn total_unread(&self, cx: &App) -> i32 {
        let inbox = match self.inbox.read(cx).phase() {
            Phase::Ready { data, .. } => data.total,
            _ => 0,
        };
        inbox + self.chat_unread(cx)
    }

    /// The rail's number for a workspace: everything waiting for the person in it.
    fn rail_unread(&self, workspace: Uuid, cx: &App) -> (i32, bool) {
        let (unread, mention) = self.unread_of(workspace, cx);
        let chat = if Some(workspace) == self.workspace {
            self.chat_unread(cx)
        } else {
            0
        };
        (unread + chat, mention)
    }
}

fn count_text(count: i32) -> String {
    if count > BADGE_MAX {
        format!("{BADGE_MAX}+")
    } else {
        count.to_string()
    }
}

fn unread_label(count: i32) -> String {
    copy::fill(copy::UNREAD, &[("count", &count.to_string())])
}

// ─── Drawing ─────────────────────────────────────────────────────────────────────────────────────────────────

impl Shell {
    fn rail(&self, t: Theme, cx: &mut Context<Self>) -> impl IntoElement {
        let total = self.total_unread(cx);
        let all_label = if total > 0 {
            format!("{}, {}", copy::ALL_WORKSPACES, unread_label(total))
        } else {
            copy::ALL_WORKSPACES.to_owned()
        };
        let rows = self.rail_workspaces(cx);
        let ring = t.rail_bg();
        let tile = |id: SharedString, label: SharedString| {
            div()
                .id(id)
                .role(Role::Button)
                .aria_label(label)
                .test_support()
                .relative()
                .flex()
                .items_center()
                .justify_center()
                .flex_none()
                .size(px(40.))
                .rounded(px(12.))
                .text_size(px(13.))
                .font_weight(FontWeight::BOLD)
                .cursor_pointer()
                .tab_index(0)
                .focus_visible(move |s| s.border_2().border_color(t.ring()))
        };
        div()
            .id("rail")
            .role(Role::Navigation)
            .aria_label(copy::RAIL_LABEL)
            .test_support()
            .flex()
            .flex_col()
            .items_center()
            .flex_none()
            .w(px(68.))
            .pt(px(52.))
            .gap(px(10.))
            .bg(t.rail_bg())
            .child(
                tile("rail-all".into(), all_label.into())
                    .bg(t.surface())
                    .border_1()
                    .border_color(t.line_strong())
                    .text_color(t.text())
                    .on_click(cx.listener(|this, _, _, cx| this.go(Route::AllWorkspaces, cx)))
                    .child(icon("layout-grid", 18., t.text()))
                    .when(total > 0, |d| {
                        d.child(
                            div().absolute().top(px(-6.)).right(px(-8.)).child(
                                Badge::new(
                                    "rail-all-badge",
                                    count_text(total),
                                    unread_label(total),
                                )
                                .ring(ring),
                            ),
                        )
                    })
                    .when(self.route == Route::AllWorkspaces, |d| {
                        d.child(indicator(t))
                    }),
            )
            .child(
                div()
                    .w(px(24.))
                    .h(px(1.))
                    .flex_none()
                    .my(px(2.))
                    .bg(t.line_strong()),
            )
            .children(rows.into_iter().map(|row| {
                let active = Some(row.id) == self.workspace && self.route != Route::AllWorkspaces;
                let (unread, mention) = self.rail_unread(row.id, cx);
                let (bg, fg) = t.mark(format::workspace_tone(row.id));
                let label = match (unread, mention) {
                    (n, _) if n > 0 => format!("{}, {}", row.name, unread_label(n)),
                    (_, true) => format!("{}, {}", row.name, copy::HAS_MENTION),
                    _ => row.name.clone(),
                };
                let id = row.id;
                tile(format!("rail-{id}").into(), label.into())
                    .bg(bg)
                    .text_color(fg)
                    .aria_selected(active)
                    .on_click(cx.listener(move |this, _, _, cx| this.switch_workspace(id, cx)))
                    .child(format::workspace_initials(&row.name))
                    .when(active, |d| d.child(indicator(t)))
                    .when(unread > 0, |d| {
                        d.child(
                            div().absolute().top(px(-6.)).right(px(-8.)).child(
                                Badge::new(
                                    format!("rail-badge-{id}"),
                                    count_text(unread),
                                    unread_label(unread),
                                )
                                .ring(ring),
                            ),
                        )
                    })
                    .when(unread == 0 && mention, |d| {
                        d.child(
                            div()
                                .id(SharedString::from(format!("rail-mention-{id}")))
                                .absolute()
                                .top(px(-3.))
                                .right(px(-3.))
                                .size(px(14.))
                                .rounded_full()
                                .bg(t.danger())
                                .border_2()
                                .border_color(ring),
                        )
                    })
            }))
            .child(
                div()
                    .id("rail-add")
                    .role(Role::Button)
                    .aria_label(copy::ADD_WORKSPACE)
                    .test_support()
                    .flex()
                    .items_center()
                    .justify_center()
                    .flex_none()
                    .size(px(40.))
                    .rounded(px(12.))
                    .border_color(t.line_strong())
                    .border_2()
                    .cursor_pointer()
                    .tab_index(0)
                    .focus_visible(move |s| s.border_color(t.ring()))
                    .on_click(
                        cx.listener(|this, _, _, cx| (this.deps.open_url)(&config::web_url(), cx)),
                    )
                    .child(icon("plus", 18., t.muted())),
            )
    }

    fn sidebar(&self, t: Theme, cx: &mut Context<Self>) -> impl IntoElement {
        let workspace = self.workspace;
        let name = workspace
            .map(|id| self.workspace_name(id, cx))
            .unwrap_or_default();
        let (my_count, chat, unread) = match &self.scoped {
            Some(s) => (
                match s.my_work.read(cx).phase() {
                    Phase::Ready { data, .. } => data.open.len() as i32,
                    _ => 0,
                },
                match s.chat_unread.read(cx).phase() {
                    Phase::Ready { data, .. } => *data,
                    _ => 0,
                },
                self.unread_of(s.workspace, cx).0,
            ),
            None => (0, 0, 0),
        };
        let nav = |id: &'static str,
                   label: &str,
                   icon: &'static str,
                   route: Route,
                   cx: &mut Context<Self>| {
            let target = route.clone();
            SidebarItem::new(id, label.to_owned(), icon)
                .selected(self.route == route)
                .on_click(
                    cx.listener(move |this, _: &ClickEvent, _, cx| this.go(target.clone(), cx)),
                )
        };
        div()
            .id("sidebar")
            .role(Role::Group)
            .aria_label(copy::SIDEBAR_LABEL)
            .test_support()
            .flex()
            .flex_col()
            .flex_none()
            .w(px(248.))
            .h_full()
            .pb(px(10.))
            .bg(t.sidebar_bg())
            .border_r_1()
            .border_color(t.line())
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_between()
                    .flex_none()
                    .h(px(52.))
                    .pl(px(14.))
                    .pr(px(8.))
                    .child(
                        div()
                            .id("workspace-switcher")
                            .role(Role::Button)
                            .aria_label(copy::SWITCH_WORKSPACE)
                            .aria_expanded(self.menu == Some(Menu::Workspaces))
                            .test_support()
                            .track_focus(&self.switcher_focus)
                            .tab_index(0)
                            .flex()
                            .items_center()
                            .gap(px(4.))
                            .h(px(32.))
                            .px(px(6.))
                            .ml(px(-6.))
                            .rounded(px(8.))
                            .text_size(px(14.))
                            .line_height(px(20.))
                            .font_weight(FontWeight::SEMIBOLD)
                            .cursor_pointer()
                            .hover(move |s| s.bg(t.hover()))
                            .focus_visible(move |s| {
                                s.bg(t.hover()).border_1().border_color(t.ring())
                            })
                            .on_click(cx.listener(|this, _, window, cx| {
                                this.open_menu(Menu::Workspaces, window, cx)
                            }))
                            .child(div().max_w(px(160.)).truncate().child(name))
                            .child(icon("chevrons-up-down", 14., t.muted())),
                    )
                    .child(icon_button(
                        t,
                        "sidebar-collapse",
                        cat::SIDEBAR_COLLAPSE,
                        "panel-left",
                        cx.listener(|this, _, _, cx| this.toggle_sidebar(cx)),
                    )),
            )
            .child(
                div()
                    .id("main-nav")
                    .role(Role::Navigation)
                    .aria_label(copy::NAV_LABEL)
                    .test_support()
                    .flex()
                    .flex_col()
                    .gap(px(1.))
                    .px(px(8.))
                    .child(nav("nav-home", cat::NAV_HOME, "house", Route::Home, cx))
                    .child({
                        let item = nav(
                            "nav-my-work",
                            cat::NAV_MY_WORK,
                            "circle-check",
                            Route::MyWork,
                            cx,
                        );
                        if my_count > 0 {
                            item.count(my_count.to_string())
                        } else {
                            item
                        }
                    })
                    .child({
                        let item = nav("nav-inbox", cat::NAV_INBOX, "inbox", Route::Inbox, cx);
                        if unread > 0 {
                            item.badge(count_text(unread), unread_label(unread))
                        } else {
                            item
                        }
                    })
                    .child({
                        let item = nav(
                            "nav-chat",
                            copy::NAV_CHAT,
                            "message-circle",
                            Route::Chat,
                            cx,
                        );
                        if chat > 0 {
                            item.badge(count_text(chat), unread_label(chat))
                        } else {
                            item
                        }
                    }),
            )
            .child(
                div()
                    .flex()
                    .items_center()
                    .justify_between()
                    .flex_none()
                    .pt(px(18.))
                    .pb(px(6.))
                    .px(px(16.))
                    .text_size(px(12.))
                    .line_height(px(16.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .text_color(t.muted())
                    .child(copy::SPACE)
                    .child(div().mr(px(-4.)).child(icon_button_sized(
                        t,
                        "space-add",
                        copy::ADD_SPACE,
                        "plus",
                        24.,
                        14.,
                        // Creating a Space is a web job for now: open the workspace there.
                        cx.listener(|this, _, _, cx| {
                            if let Some(workspace) = this.workspace {
                                let url = format!(
                                    "{}{}",
                                    config::web_url(),
                                    Route::Home.web_path(workspace)
                                );
                                (this.deps.open_url)(&url, cx);
                            }
                        }),
                    ))),
            )
            .child(self.tree(t, cx))
    }

    fn tree(&self, t: Theme, cx: &mut Context<Self>) -> impl IntoElement {
        let Some(scoped) = &self.scoped else {
            return div().into_any_element();
        };
        let phases = (
            scoped.spaces.read(cx).phase(),
            scoped.boards.read(cx).phase(),
            scoped.docs.read(cx).phase(),
        );
        let container = div()
            .id("space-tree")
            .role(Role::Tree)
            .aria_label(copy::SPACE)
            .test_support()
            .flex()
            .flex_col()
            .gap(px(1.))
            .px(px(8.))
            .overflow_y_scroll()
            .min_h_0();
        match phases {
            (Phase::Ready { data: spaces, .. }, boards, docs) => {
                let empty_boards = Vec::new();
                let empty_docs = Vec::new();
                let boards = match boards {
                    Phase::Ready { data, .. } => data,
                    _ => &empty_boards,
                };
                let docs = match docs {
                    Phase::Ready { data, .. } => data,
                    _ => &empty_docs,
                };
                let open = self.open_spaces(cx);
                let rows = sidebar_tree::rows(spaces, boards, docs, &open);
                container
                    .children(rows.into_iter().map(|row| {
                        let id = row.id;
                        let indent = if row.depth == 0 {
                            8.
                        } else {
                            26. + 18. * (row.depth as f32 - 1.)
                        };
                        match row.kind {
                            RowKind::Space { open } => SidebarItem::new(
                                SharedString::from(format!("space-{id}")),
                                row.title.clone(),
                                if open {
                                    "chevron-down"
                                } else {
                                    "chevron-right"
                                },
                            )
                            .heading(true)
                            .icon_size(14.)
                            .indent(indent)
                            .expanded(open)
                            .on_click(cx.listener(move |this, _, _, cx| this.toggle_space(id, cx)))
                            .into_any_element(),
                            RowKind::Board => SidebarItem::new(
                                SharedString::from(format!("board-{id}")),
                                row.title,
                                "kanban",
                            )
                            .icon_size(15.)
                            .indent(indent)
                            .selected(self.route == Route::Board(id))
                            .on_click(
                                cx.listener(move |this, _, _, cx| this.go(Route::Board(id), cx)),
                            )
                            .into_any_element(),
                            RowKind::Doc => SidebarItem::new(
                                SharedString::from(format!("doc-{id}")),
                                row.title,
                                "file-text",
                            )
                            .icon_size(15.)
                            .indent(indent)
                            .selected(self.route == Route::Doc(id))
                            .on_click(
                                cx.listener(move |this, _, _, cx| this.go(Route::Doc(id), cx)),
                            )
                            .into_any_element(),
                        }
                    }))
                    .into_any_element()
            }
            (Phase::Failed(_), _, _) => container
                .child(
                    div()
                        .id("tree-error")
                        .role(Role::Alert)
                        .aria_label(cat::HOME_SECTION_ERROR)
                        .test_support()
                        .px(px(8.))
                        .py(px(6.))
                        .text_size(px(12.))
                        .text_color(t.muted())
                        .child(cat::HOME_SECTION_ERROR),
                )
                .into_any_element(),
            _ => container
                .id("space-tree-loading")
                .role(Role::Status)
                .aria_label(cat::HOME_LOADING_SECTION)
                .children((0..5u32).map(|i| {
                    div().h(px(30.)).px(px(8.)).flex().items_center().child(
                        nx_ui::Skeleton::new(("tree-sk", i), 12.).width(if i % 2 == 0 {
                            140.
                        } else {
                            110.
                        }),
                    )
                }))
                .into_any_element(),
        }
    }

    fn header(&self, t: Theme, cx: &mut Context<Self>) -> impl IntoElement {
        let name = self.scope.user.name.clone();
        div()
            .flex()
            .items_center()
            .flex_none()
            .gap(px(10.))
            .h(px(52.))
            .px(px(16.))
            .border_b_1()
            .border_color(t.line())
            .bg(t.page())
            .child(
                div()
                    .flex()
                    .items_center()
                    .gap(px(6.))
                    .when(!self.sidebar_open, |d| {
                        d.child(icon_button(
                            t,
                            "sidebar-expand",
                            cat::SIDEBAR_EXPAND,
                            "panel-left",
                            cx.listener(|this, _, _, cx| this.toggle_sidebar(cx)),
                        ))
                    })
                    .child(
                        div()
                            .opacity(if self.back.is_empty() { 0.55 } else { 1. })
                            .child(icon_button(
                                t,
                                "nav-back",
                                copy::BACK,
                                "chevron-left",
                                cx.listener(|this, _, _, cx| this.go_back(cx)),
                            )),
                    )
                    .child(
                        div()
                            .opacity(if self.forward.is_empty() { 0.55 } else { 1. })
                            .child(icon_button(
                                t,
                                "nav-forward",
                                copy::FORWARD,
                                "chevron-right",
                                cx.listener(|this, _, _, cx| this.go_forward(cx)),
                            )),
                    ),
            )
            .child(
                div().flex_1().flex().justify_center().child(
                    div()
                        .id("search")
                        .role(Role::SearchInput)
                        .aria_label(copy::SEARCH_LABEL)
                        .test_support()
                        .flex()
                        .items_center()
                        .gap(px(8.))
                        .flex_1()
                        .max_w(px(460.))
                        .h(px(30.))
                        .px(px(10.))
                        .rounded(px(8.))
                        .bg(t.field())
                        .text_size(px(13.))
                        .text_color(t.muted())
                        .cursor_pointer()
                        .tab_index(0)
                        .focus_visible(move |s| s.border_2().border_color(t.ring()))
                        .on_click(cx.listener(|this, _, _, cx| this.open_search(cx)))
                        .child(icon("search", 15., t.muted()))
                        .child(copy::SEARCH_PLACEHOLDER),
                ),
            )
            .child(
                div()
                    .flex()
                    .items_center()
                    .gap(px(6.))
                    .child(icon_button_sized(
                        t,
                        "header-add",
                        copy::QUICK_ADD,
                        "plus",
                        28.,
                        17.,
                        cx.listener(|this, _, _, cx| this.add_item(cx)),
                    ))
                    .child(
                        div()
                            .id("account-button")
                            .role(Role::Button)
                            .aria_label(copy::fill(cat::USER_MENU, &[("name", &name)]))
                            .aria_expanded(self.menu == Some(Menu::Account))
                            .test_support()
                            .track_focus(&self.avatar_focus)
                            .tab_index(0)
                            .rounded_full()
                            .cursor_pointer()
                            .focus_visible(move |s| s.border_2().border_color(t.ring()))
                            .on_click(cx.listener(|this, _, window, cx| {
                                this.open_menu(Menu::Account, window, cx)
                            }))
                            .child(
                                Avatar::new(
                                    "account-avatar",
                                    name.clone(),
                                    format::person_initials(&name),
                                )
                                .size(30.)
                                .tone(format::person_tone(self.scope.user.id.parse().ok())),
                            ),
                    ),
            )
    }

    fn offline_banner(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let (bg, ink) = t.warning();
        div()
            .id("offline-banner")
            .role(Role::Status)
            .aria_label(format!("{} {}", copy::OFFLINE_TITLE, copy::OFFLINE_BODY))
            .test_support()
            .flex()
            .items_center()
            .flex_none()
            .gap(px(10.))
            .h(px(40.))
            .px(px(20.))
            .bg(bg)
            .text_color(ink)
            .text_size(px(13.))
            .border_b_1()
            .border_color(ink.opacity(0.25))
            .child(icon("wifi-off", 16., ink))
            .child(
                div()
                    .font_weight(FontWeight::SEMIBOLD)
                    .child(copy::OFFLINE_TITLE),
            )
            .child(div().child(copy::OFFLINE_BODY))
            .child(
                div()
                    .ml_auto()
                    .child(Button::new("offline-retry", copy::RETRY).small().on_click(
                        cx.listener(|_, _, _, cx| {
                            // Refetch everything, the way a write the server accepted would.
                            QueryCache::invalidate(cx, &nx_api::cache::Key::new::<&str>([]));
                        }),
                    )),
            )
            .into_any_element()
    }

    /// A screen that is not in the desktop app yet: what it is and a way to the same page on the web.
    fn soon(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let title = self.route.title();
        div()
            .id("soon")
            .role(Role::Group)
            .aria_label(title)
            .test_support()
            .flex_1()
            .min_h_0()
            .px(px(32.))
            .pt(px(28.))
            .child(
                div()
                    .max_w(px(520.))
                    .flex()
                    .flex_col()
                    .items_start()
                    .gap(px(8.))
                    .child(
                        div()
                            .text_size(px(24.))
                            .line_height(px(32.))
                            .font_weight(FontWeight::BOLD)
                            .child(title),
                    )
                    .child(
                        div()
                            .text_size(px(14.))
                            .line_height(px(22.))
                            .text_color(t.muted())
                            .child(copy::SOON_BODY),
                    )
                    .child(
                        div().mt(px(8.)).child(
                            Button::new("soon-open-web", copy::OPEN_ON_WEB)
                                .primary()
                                .icon("external-link")
                                .on_click(cx.listener(|this, _, _, cx| this.open_on_web(cx))),
                        ),
                    ),
            )
            .into_any_element()
    }

    /// A person with no workspace has nothing to scope the shell to.
    fn landing(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let url = config::web_url();
        div()
            .id("landing")
            .role(Role::Group)
            .aria_label(cat::LANDING_EMPTY_TITLE)
            .test_support()
            .flex_1()
            .px(px(32.))
            .pt(px(28.))
            .child(
                div()
                    .max_w(px(520.))
                    .flex()
                    .flex_col()
                    .items_start()
                    .gap(px(8.))
                    .child(
                        div()
                            .text_size(px(24.))
                            .line_height(px(32.))
                            .font_weight(FontWeight::BOLD)
                            .child(cat::LANDING_EMPTY_TITLE),
                    )
                    .child(
                        div()
                            .text_size(px(14.))
                            .line_height(px(22.))
                            .text_color(t.muted())
                            .child(cat::LANDING_EMPTY_DESCRIPTION),
                    )
                    .child(
                        div().mt(px(8.)).child(
                            Button::new("landing-open-web", copy::OPEN_ON_WEB)
                                .primary()
                                .on_click(cx.listener(move |this, _, _, cx| {
                                    (this.deps.open_url)(&url, cx)
                                })),
                        ),
                    ),
            )
            .into_any_element()
    }

    fn menu_panel(&self, t: Theme, cx: &mut Context<Self>) -> Option<AnyElement> {
        let menu = self.menu?;
        let item = |id: SharedString, label: String, selected: bool| {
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
                .child(div().truncate().child(label))
                .when(selected, |d| d.child(icon("check", 14., t.accent())))
        };
        let (panel, position) = match menu {
            Menu::Account => {
                let name = self.scope.user.name.clone();
                let email = self.scope.user.email.clone();
                (
                    PopoverShell::new(
                        "account-menu",
                        copy::fill(cat::USER_MENU, &[("name", &name)]),
                    )
                    .width(240.)
                    .child(
                        div()
                            .px(px(12.))
                            .py(px(10.))
                            .border_b_1()
                            .border_color(t.line())
                            .child(
                                div()
                                    .font_weight(FontWeight::SEMIBOLD)
                                    .text_size(px(13.))
                                    .truncate()
                                    .child(name),
                            )
                            .child(
                                div()
                                    .text_size(px(12.))
                                    .text_color(t.muted())
                                    .truncate()
                                    .child(email),
                            ),
                    )
                    .child(
                        div().py(px(4.)).child(
                            item("sign-out".into(), cat::USER_SIGN_OUT.to_owned(), false)
                                .on_click(cx.listener(|this, _, _, cx| this.sign_out(cx))),
                        ),
                    ),
                    div().absolute().top(px(46.)).right(px(16.)),
                )
            }
            Menu::Workspaces => {
                let rows = self.rail_workspaces(cx);
                (
                    PopoverShell::new("workspace-menu", copy::SWITCH_WORKSPACE)
                        .width(264.)
                        .child(div().py(px(4.)).children(rows.into_iter().map(|w| {
                            let id = w.id;
                            item(
                                format!("menu-workspace-{id}").into(),
                                w.name,
                                Some(id) == self.workspace,
                            )
                            .on_click(
                                cx.listener(move |this, _, _, cx| this.switch_workspace(id, cx)),
                            )
                        })))
                        .child(
                            div().py(px(4.)).border_t_1().border_color(t.line()).child(
                                item(
                                    "menu-all-workspaces".into(),
                                    copy::ALL_WORKSPACES.to_owned(),
                                    false,
                                )
                                .on_click(
                                    cx.listener(|this, _, _, cx| this.go(Route::AllWorkspaces, cx)),
                                ),
                            ),
                        ),
                    div().absolute().top(px(46.)).left(px(76.)),
                )
            }
        };
        Some(
            div()
                .id("menu-backdrop")
                .absolute()
                .inset_0()
                .on_click(cx.listener(|this, _, window, cx| this.close_menu(window, cx)))
                .child(
                    position.child(
                        div()
                            .id("menu-panel")
                            .key_context("NxOverlay")
                            .track_focus(&self.menu_focus)
                            .on_action(cx.listener(|this, _: &Dismiss, window, cx| {
                                this.close_menu(window, cx)
                            }))
                            .on_click(|_, _, cx| cx.stop_propagation())
                            .child(panel)
                            .test_support(),
                    ),
                )
                .into_any_element(),
        )
    }
}

/// The bar at the rail's left edge that marks the active tile.
fn indicator(t: Theme) -> impl IntoElement {
    div()
        .absolute()
        .left(px(-14.))
        .top(px(9.))
        .w(px(4.))
        .h(px(22.))
        .rounded_r(px(3.))
        .bg(t.text())
}

fn icon_button(
    t: Theme,
    id: &'static str,
    label: &'static str,
    name: &'static str,
    on_click: impl Fn(&ClickEvent, &mut Window, &mut App) + 'static,
) -> AnyElement {
    icon_button_sized(t, id, label, name, 28., 16., on_click)
}

fn icon_button_sized(
    t: Theme,
    id: &'static str,
    label: &'static str,
    name: &'static str,
    size: f32,
    icon_size: f32,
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
        .size(px(size))
        .rounded(px(7.))
        .cursor_pointer()
        .tab_index(0)
        .hover(move |s| s.bg(t.hover()))
        .focus_visible(move |s| s.bg(t.hover()).border_1().border_color(t.ring()))
        .on_click(on_click)
        .child(icon(name, icon_size, t.muted()))
        .into_any_element()
}

impl Render for Shell {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let offline = self.online.read(cx).offline;
        let content: AnyElement = match (&self.route, &self.home) {
            (_, None) => self.landing(t, cx),
            (Route::Home, Some(home)) => home.clone().into_any_element(),
            _ => self.soon(t, cx),
        };
        div()
            .id("shell")
            .role(Role::Group)
            .aria_label(cat::NAV_HOME)
            .test_support()
            .relative()
            .size_full()
            .flex()
            .bg(t.page())
            .text_color(t.text())
            .font_family(nx_ui::FONT_SANS)
            .text_size(px(13.))
            .line_height(px(18.))
            .child(self.rail(t, cx))
            .when(self.sidebar_open, |d| d.child(self.sidebar(t, cx)))
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .flex()
                    .flex_col()
                    .child(self.header(t, cx))
                    .when(offline, |d| d.child(self.offline_banner(t, cx)))
                    .child(content),
            )
            .children(self.menu_panel(t, cx))
    }
}
