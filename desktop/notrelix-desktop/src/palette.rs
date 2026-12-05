//! The Command Palette: a scrim and a 680px panel with the search field, the type chips and the grouped results of
//! [`crate::search`]. Arrow keys move the selection, Enter opens it, Tab and Shift+Tab walk the chips, Esc closes.
//! It reads through the shared query cache (recent boards, boards, Spaces, people, and one search per typed word) and
//! tells its owner what to do through [`PaletteEvent`]; the owner returns the focus where it was.
use crate::{
    copy,
    deps::Deps,
    home_catalog as cat, queries,
    search::{self, Filter, Inputs, Notice, Row, Search, View},
};
use gpui_kit::{
    AnyElement, App, AppContext, BoxShadow, ClickEvent, Context, Entity, EventEmitter, FontWeight,
    HighlightStyle, InteractiveElement, IntoElement, ParentElement, Render, Role, ScrollHandle,
    SharedString, StatefulInteractiveElement, Styled, StyledText, Subscription, Window,
    base::TestSupportExt,
    component::{
        Sizable, Size,
        input::{
            Escape, IndentInline, Input, InputEvent, InputState, MoveDown, MoveUp, OutdentInline,
        },
    },
    div, point,
    prelude::FluentBuilder,
    px,
};
use nx_api::{
    Api,
    cache::{Phase, Query},
    home::{Board, Space},
    search::{Member, SearchResults},
};
use nx_ui::{Chip, Dismiss, Theme, icon, theme::hsla};
use std::{collections::HashMap, time::Duration};
use uuid::Uuid;

/// How long typing pauses before the server is asked (the web's debounce).
const DEBOUNCE: Duration = Duration::from_millis(120);

pub enum PaletteEvent {
    /// Esc, a click on the scrim, or the row was opened.
    Close,
    /// Enter or a click on a row: the owner closes the palette and goes there.
    Open(Row),
}

pub struct Palette {
    api: Api,
    workspace: Uuid,
    workspace_name: String,
    deps: Deps,
    input: Entity<InputState>,
    recents: Query<Vec<Uuid>>,
    boards: Query<Vec<Board>>,
    spaces: Query<Vec<Space>>,
    people: Query<Vec<Member>>,
    /// The search for the typed word, once it is long enough and has settled.
    search: Option<Query<SearchResults>>,
    filter: Filter,
    selected: usize,
    opened: Vec<Row>,
    scroll: ScrollHandle,
    generation: u64,
    _subscriptions: Vec<Subscription>,
}

impl EventEmitter<PaletteEvent> for Palette {}

impl Palette {
    pub fn new(
        api: Api,
        workspace: Uuid,
        workspace_name: String,
        deps: Deps,
        opened: Vec<Row>,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Self {
        let input = cx.new(|cx| InputState::new(window, cx).placeholder(copy::PALETTE_PLACEHOLDER));
        let recents = queries::recent_boards(cx, &api, workspace);
        let boards = queries::boards(cx, &api, workspace);
        let spaces = queries::space_tree(cx, &api, workspace);
        let people = queries::members(cx, &api, workspace);
        let mut subscriptions =
            vec![
                cx.subscribe_in(&input, window, |this, _, event: &InputEvent, window, cx| {
                    match event {
                        InputEvent::PressEnter { .. } => this.open_selected(cx),
                        InputEvent::Change => this.typed(window, cx),
                        InputEvent::Focus | InputEvent::Blur => cx.notify(),
                    }
                }),
                cx.observe(&recents.entity, |_, _, cx| cx.notify()),
                cx.observe(&boards.entity, |_, _, cx| cx.notify()),
                cx.observe(&spaces.entity, |_, _, cx| cx.notify()),
                cx.observe(&people.entity, |_, _, cx| cx.notify()),
            ];
        subscriptions.shrink_to_fit();
        input.update(cx, |input, cx| input.focus(window, cx));
        Self {
            api,
            workspace,
            workspace_name,
            deps,
            input,
            recents,
            boards,
            spaces,
            people,
            search: None,
            filter: Filter::All,
            selected: 0,
            opened,
            scroll: ScrollHandle::new(),
            generation: 0,
            _subscriptions: subscriptions,
        }
    }

    pub fn filter(&self) -> Filter {
        self.filter
    }

    /// The typed text, as it is in the field.
    pub fn query(&self, cx: &App) -> String {
        self.input.read(cx).value().to_string()
    }

    pub fn selected(&self) -> usize {
        self.selected
    }

    /// Types `text` as the person would (tests and the screenshot harness).
    pub fn type_text(&mut self, text: &str, window: &mut Window, cx: &mut Context<Self>) {
        self.input
            .update(cx, |input, cx| input.set_value(text, window, cx));
        self.selected = 0;
        self.settle(cx);
    }

    /// The typed text changed: the selection starts over, and the search follows once typing pauses.
    fn typed(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        self.selected = 0;
        self.generation += 1;
        let generation = self.generation;
        cx.spawn_in(window, async move |this, cx| {
            cx.background_executor().timer(DEBOUNCE).await;
            this.update_in(cx, |this, _, cx| {
                if this.generation == generation {
                    this.settle(cx);
                }
            })
            .ok();
        })
        .detach();
        cx.notify();
    }

    /// Asks the server for the typed word when it is long enough; the answer lands in the shared cache.
    fn settle(&mut self, cx: &mut Context<Self>) {
        let raw = self.input.read(cx).value().to_string();
        self.search = search::is_searchable(&raw).then(|| {
            let (_, term) = search::parse_query(&raw);
            queries::command_search(cx, &self.api, self.workspace, term)
        });
        if let Some(query) = &self.search {
            self._subscriptions
                .push(cx.observe(&query.entity, |_, _, cx| cx.notify()));
        }
        cx.notify();
    }

    /// Picks a chip. The field keeps the focus: the person goes on typing.
    pub fn set_filter(&mut self, filter: Filter, window: &mut Window, cx: &mut Context<Self>) {
        self.filter = filter;
        self.selected = 0;
        self.input.update(cx, |input, cx| input.focus(window, cx));
        cx.notify();
    }

    /// What the palette lists now: the pure model over what the cache holds.
    pub fn view(&self, cx: &App) -> View {
        let raw = self.input.read(cx).value();
        let empty_boards = Vec::new();
        let boards = match self.boards.read(cx).phase() {
            Phase::Ready { data, .. } => data,
            _ => &empty_boards,
        };
        let recents: Vec<Board> = match self.recents.read(cx).phase() {
            Phase::Ready { data, .. } => data
                .iter()
                .filter_map(|id| boards.iter().find(|b| b.id == *id).cloned())
                .collect(),
            _ => Vec::new(),
        };
        let spaces: HashMap<Uuid, String> = match self.spaces.read(cx).phase() {
            Phase::Ready { data, .. } => data.iter().map(|s| (s.id, s.name.clone())).collect(),
            _ => HashMap::new(),
        };
        let empty_people = Vec::new();
        let people = match self.people.read(cx).phase() {
            Phase::Ready { data, .. } => data,
            _ => &empty_people,
        };
        let search = match self.search.as_ref().map(|q| q.read(cx).phase()) {
            None => {
                // Typed, long enough, not settled yet: the list says it is waiting.
                if search::is_searchable(&raw) {
                    Search::Loading
                } else {
                    Search::Idle
                }
            }
            Some(Phase::Loading) => Search::Loading,
            Some(Phase::Failed(_)) => Search::Failed,
            Some(Phase::Ready { data, .. }) => Search::Ready(data),
        };
        search::build(&Inputs {
            query: &raw,
            filter: self.filter,
            recents: &recents,
            opened: &self.opened,
            boards,
            people,
            search,
            spaces: &spaces,
            now: self.deps.now(),
            offset: self.deps.offset,
        })
    }

    fn move_selection(&mut self, forward: bool, cx: &mut Context<Self>) {
        let count = self.view(cx).rows().len();
        if let Some(next) = search::step(
            Some(self.selected.min(count.saturating_sub(1))),
            count,
            forward,
        ) {
            self.selected = next;
            self.scroll.scroll_to_item(self.child_index(next, cx));
            cx.notify();
        }
    }

    /// The position of row `row` among the list's children, which hold a label before each group's rows.
    fn child_index(&self, row: usize, cx: &App) -> usize {
        let view = self.view(cx);
        let (mut seen, mut child) = (0, 0);
        for group in &view.groups {
            child += 1;
            if row < seen + group.rows.len() {
                return child + (row - seen);
            }
            seen += group.rows.len();
            child += group.rows.len();
        }
        0
    }

    fn open_selected(&mut self, cx: &mut Context<Self>) {
        let view = self.view(cx);
        let rows = view.rows();
        if let Some(row) = rows.get(self.selected.min(rows.len().saturating_sub(1))) {
            cx.emit(PaletteEvent::Open((*row).clone()));
        }
    }

    fn close(&mut self, cx: &mut Context<Self>) {
        cx.emit(PaletteEvent::Close);
    }

    fn retry(&mut self, cx: &mut Context<Self>) {
        if let Some(query) = &self.search {
            query.refetch(cx);
        }
    }

    fn chips(&self, cx: &mut Context<Self>) -> AnyElement {
        div()
            .id("palette-chips")
            .role(Role::Group)
            .aria_label(cat::FILTERS_LABEL)
            .flex()
            .gap(px(6.))
            .px(px(16.))
            .pt(px(10.))
            .children(Filter::CHIPS.into_iter().map(|filter| {
                Chip::new(("palette-chip", filter as usize), filter.label())
                    .outlined()
                    .selected(self.filter == filter)
                    .on_click(
                        cx.listener(move |this, _, window, cx| this.set_filter(filter, window, cx)),
                    )
            }))
            .into_any_element()
    }

    fn row(
        &self,
        t: Theme,
        index: usize,
        row: &Row,
        term: &str,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let selected = index == self.selected;
        let title = highlighted(&row.title, term, t);
        let target = row.clone();
        div()
            .id(("palette-row", index))
            .role(Role::ListItem)
            .aria_label(SharedString::from(format!("{} {}", row.title, row.meta)))
            .aria_selected(selected)
            .test_support()
            .flex()
            .items_center()
            .flex_none()
            .gap(px(12.))
            .h(px(38.))
            .px(px(10.))
            .rounded(px(8.))
            .text_size(px(13.5))
            .cursor_pointer()
            .when(selected, |d| d.bg(t.selected()))
            .when(!selected, |d| d.hover(move |s| s.bg(t.hover())))
            .on_click(cx.listener(move |_, _: &ClickEvent, _, cx| {
                cx.emit(PaletteEvent::Open(target.clone()))
            }))
            .child(
                div()
                    .flex_none()
                    .child(icon(row.glyph.asset(), 16., t.muted())),
            )
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .overflow_hidden()
                    .whitespace_nowrap()
                    .text_ellipsis()
                    .child(title),
            )
            .child(
                div()
                    .flex_none()
                    .text_size(px(12.))
                    .text_color(t.muted())
                    .child(SharedString::from(row.meta.clone())),
            )
            .into_any_element()
    }

    fn notice(
        &self,
        t: Theme,
        view: &View,
        term: &str,
        cx: &mut Context<Self>,
    ) -> Option<AnyElement> {
        let line = |id: &'static str, title: SharedString, text: Option<SharedString>| {
            div()
                .id(id)
                .role(Role::Status)
                .aria_label(title.clone())
                .test_support()
                .flex()
                .flex_col()
                .gap(px(2.))
                .px(px(10.))
                .py(px(10.))
                .child(
                    div()
                        .text_size(px(13.5))
                        .font_weight(FontWeight::MEDIUM)
                        .child(title),
                )
                .when_some(text, |d, text| {
                    d.child(div().text_size(px(12.5)).text_color(t.muted()).child(text))
                })
        };
        match view.notice {
            Notice::None => None,
            Notice::Loading => {
                Some(line("palette-loading", cat::LOADING.into(), None).into_any_element())
            }
            Notice::NoResults => Some(
                line(
                    "palette-empty",
                    copy::fill(
                        cat::EMPTY_TITLE,
                        &[("query", term), ("workspace", &self.workspace_name)],
                    )
                    .into(),
                    Some(cat::EMPTY_TEXT.into()),
                )
                .into_any_element(),
            ),
            Notice::Failed => Some(
                line(
                    "palette-failed",
                    cat::SEARCH_ERROR_TITLE.into(),
                    Some(cat::SEARCH_ERROR_TEXT.into()),
                )
                .child(
                    div().pt(px(6.)).child(
                        nx_ui::Button::new("palette-retry", cat::SEARCH_ERROR_RETRY)
                            .small()
                            .on_click(cx.listener(|this, _, _, cx| this.retry(cx))),
                    ),
                )
                .into_any_element(),
            ),
        }
    }
}

/// The row's text with each place the typed word matches in the accent ink and bold.
fn highlighted(text: &str, term: &str, t: Theme) -> StyledText {
    let (_, term) = search::parse_query(term);
    let mut shown = String::new();
    let mut runs = Vec::new();
    for segment in search::highlight(text, term) {
        if segment.hit {
            runs.push((
                shown.len()..shown.len() + segment.text.len(),
                HighlightStyle {
                    color: Some(t.accent_ink()),
                    font_weight: Some(FontWeight::BOLD),
                    ..Default::default()
                },
            ));
        }
        shown.push_str(&segment.text);
    }
    StyledText::new(shown).with_highlights(runs)
}

impl Render for Palette {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let view = self.view(cx);
        let raw = self.input.read(cx).value().to_string();
        let (_, term) = search::parse_query(&raw);
        let term = term.to_owned();
        let shadows = vec![
            BoxShadow {
                color: t.text().opacity(0.2),
                offset: point(px(0.), px(0.)),
                blur_radius: px(0.),
                spread_radius: px(0.5),
                inset: false,
            },
            BoxShadow {
                color: if t.dark {
                    hsla(t.c.rail).opacity(0.9)
                } else {
                    t.text().opacity(0.32)
                },
                offset: point(px(0.), px(28.)),
                blur_radius: px(80.),
                spread_radius: px(0.),
                inset: false,
            },
        ];
        let mut list: Vec<AnyElement> = Vec::new();
        let mut index = 0;
        for (n, group) in view.groups.iter().enumerate() {
            list.push(
                div()
                    .id(("palette-group", n))
                    .flex_none()
                    .px(px(10.))
                    .pt(px(if n == 0 { 6. } else { 12. }))
                    .pb(px(4.))
                    .text_size(px(12.))
                    .line_height(px(18.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .text_color(t.muted())
                    .child(group.label)
                    .into_any_element(),
            );
            for row in &group.rows {
                list.push(self.row(t, index, row, &raw, cx));
                index += 1;
            }
        }
        let notice = self.notice(t, &view, &term, cx);
        div()
            .id("palette")
            .test_support()
            .absolute()
            .inset_0()
            .flex()
            .flex_col()
            .items_center()
            .pt(px(96.))
            .bg(t.scrim())
            .on_click(cx.listener(|this, _, _, cx| this.close(cx)))
            .child(
                div()
                    .id("palette-panel")
                    .role(Role::Dialog)
                    .aria_label(copy::PALETTE_LABEL)
                    .key_context("NxOverlay")
                    .test_support()
                    .on_click(|_, _, cx| cx.stop_propagation())
                    .on_action(cx.listener(|this, _: &Dismiss, _, cx| this.close(cx)))
                    .on_action(cx.listener(|this, _: &Escape, _, cx| this.close(cx)))
                    .on_action(
                        cx.listener(|this, _: &MoveUp, _, cx| this.move_selection(false, cx)),
                    )
                    .on_action(
                        cx.listener(|this, _: &MoveDown, _, cx| this.move_selection(true, cx)),
                    )
                    .on_action(cx.listener(|this, _: &IndentInline, window, cx| {
                        let next = this.filter.next(1);
                        this.set_filter(next, window, cx)
                    }))
                    .on_action(cx.listener(|this, _: &OutdentInline, window, cx| {
                        let next = this.filter.next(-1);
                        this.set_filter(next, window, cx)
                    }))
                    .flex()
                    .flex_col()
                    .w(px(680.))
                    .max_h(px(640.))
                    .overflow_hidden()
                    .rounded(px(14.))
                    .bg(t.surface())
                    .text_color(t.text())
                    .shadow(shadows)
                    .child(
                        div()
                            .id("palette-field")
                            .flex()
                            .items_center()
                            .flex_none()
                            .gap(px(12.))
                            .h(px(56.))
                            .px(px(20.))
                            .border_b_1()
                            .border_color(t.line())
                            .child(icon("search", 18., t.muted()))
                            .child(
                                div().flex_1().ml(px(-6.)).text_size(px(16.)).child(
                                    Input::new(&self.input)
                                        .with_size(Size::Size(px(16. / 0.875)))
                                        .aria_label(copy::PALETTE_PLACEHOLDER)
                                        .appearance(false)
                                        .bordered(false)
                                        .focus_bordered(false),
                                ),
                            ),
                    )
                    .child(self.chips(cx))
                    .child(
                        div()
                            .id("palette-list")
                            .role(Role::List)
                            .aria_label(cat::FILTERS_LABEL)
                            .flex()
                            .flex_col()
                            .px(px(12.))
                            .pt(px(12.))
                            .pb(px(4.))
                            .overflow_y_scroll()
                            .track_scroll(&self.scroll)
                            .children(list)
                            .children(notice),
                    ),
            )
    }
}
