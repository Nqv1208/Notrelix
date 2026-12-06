//! Board-Kanban: one board as lanes and cards, read through the query cache. The lanes are the board's statuses, the
//! cards are the board's items. A card moves by drag and drop, or with Alt and the arrow keys when it has the focus.
//!
//! A move is optimistic: the card is where the person dropped it at once, and the call carries the version the card was
//! read at and the neighbours it was dropped between (see [`nx_api::board::Board::plan_move`]). A refused move puts the
//! card back and says why; a stale version (someone else moved or edited the card first) also reloads the board.
//! Each lane is a virtual list, so a lane of thousands of cards draws only the cards in view.
use crate::{board_catalog as lane_copy, copy, deps::Deps, format, home_catalog as cat, queries};
use gpui_kit::{
    AnyElement, App, AppContext, BoxShadow, ClickEvent, Context, EventEmitter, FocusHandle,
    FontWeight, InteractiveElement, IntoElement, KeyDownEvent, ListAlignment, ListState,
    ParentElement, Render, Role, SharedString, StatefulInteractiveElement, Styled, Window,
    base::TestSupportExt, div, list, point, prelude::FluentBuilder, px,
};
use nx_api::{
    Api, ApiError, ErrorKind,
    board::{Board, Card, Status},
    cache::{Phase, Query, QueryCache},
    home::Bucket,
    keys,
};
use nx_ui::{Avatar, Badge, BadgeTone, Button, Skeleton, StatusTone, Theme, icon};
use std::{collections::HashMap, rc::Rc};
use uuid::Uuid;

/// What the board asks of the shell.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum BoardEvent {
    /// Opens the item popup.
    OpenItem(Uuid),
    /// "Thêm việc", or a lane's plus.
    AddItem,
    /// A view the desktop does not have (list, calendar, timeline), the filter bar and sharing: the same board on
    /// the web.
    OpenWeb,
}

/// A card being dragged.
#[derive(Clone)]
struct Dragged {
    card: Uuid,
    key: Option<String>,
    title: String,
}

/// What follows the pointer while a card is dragged.
struct DragPreview(Dragged);

impl Render for DragPreview {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        div()
            .w(px(236.))
            .px(px(12.))
            .py(px(10.))
            .rounded(px(10.))
            .border_1()
            .border_color(t.accent())
            .bg(t.surface())
            .text_color(t.text())
            .font_family(nx_ui::FONT_SANS)
            .shadow(vec![BoxShadow {
                color: t.text().opacity(0.25),
                offset: point(px(0.), px(8.)),
                blur_radius: px(24.),
                spread_radius: px(0.),
                inset: false,
            }])
            .when_some(self.0.key.clone(), |d, key| {
                d.child(
                    div()
                        .text_size(px(11.5))
                        .line_height(px(18.))
                        .text_color(t.muted())
                        .font_family(nx_ui::FONT_MONO)
                        .child(key),
                )
            })
            .child(
                div()
                    .text_size(px(13.))
                    .line_height(px(19.))
                    .font_weight(FontWeight::MEDIUM)
                    .line_clamp(2)
                    .child(self.0.title.clone()),
            )
    }
}

/// Where a drag would drop: a lane and the place among its cards (the dragged card not counted).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
struct Hover {
    lane: Option<Uuid>,
    index: usize,
}

/// A line the board shows after something went wrong.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Notice {
    pub text: String,
    /// Someone else changed the card first; the board was read again.
    pub conflict: bool,
}

/// One lane's virtual list and what it was last measured for.
struct LaneList {
    state: ListState,
    signature: Vec<(Uuid, i64, bool, bool)>,
}

/// A card as the lane draws it, owned so the virtual list can build it later.
#[derive(Clone)]
struct CardRow {
    id: Uuid,
    key: Option<String>,
    title: String,
    label: Option<String>,
    due: Option<(String, bool)>,
    checklist: Option<(i32, i32)>,
    assignee: Option<(String, Option<Uuid>)>,
    pending: bool,
    focus: FocusHandle,
}

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Step {
    Up,
    Down,
    Left,
    Right,
}

pub struct BoardScreen {
    api: Api,
    deps: Deps,
    workspace: Uuid,
    account: Option<Uuid>,
    board: Uuid,
    space_name: Option<String>,
    query: Query<Board>,
    lists: HashMap<Option<Uuid>, LaneList>,
    focus: HashMap<Uuid, FocusHandle>,
    dragging: Option<Uuid>,
    hover: Option<Hover>,
    notice: Option<Notice>,
}

impl EventEmitter<BoardEvent> for BoardScreen {}

fn tone(bucket: Bucket) -> StatusTone {
    match bucket {
        Bucket::Todo => StatusTone::Todo,
        Bucket::Doing => StatusTone::Doing,
        Bucket::Review => StatusTone::Review,
        Bucket::Done => StatusTone::Done,
    }
}

fn lane_key(lane: Option<&Status>) -> Option<Uuid> {
    lane.map(|s| s.id)
}

/// The place among the lane's other cards that a raw insertion point (`raw`, counted over the lane as drawn, the
/// dragged card included) stands for.
fn others_index(shown: &[Uuid], dragged: Uuid, raw: usize) -> usize {
    match shown.iter().position(|id| *id == dragged) {
        Some(at) if at < raw => raw - 1,
        _ => raw,
    }
}

impl BoardScreen {
    pub fn new(
        api: Api,
        workspace: Uuid,
        account: Option<Uuid>,
        board: Uuid,
        space_name: Option<String>,
        deps: Deps,
        cx: &mut Context<Self>,
    ) -> Self {
        let query = queries::board_full(cx, &api, workspace, board);
        cx.observe(&query.entity, |_, _, cx| cx.notify()).detach();
        Self {
            api,
            deps,
            workspace,
            account,
            board,
            space_name,
            query,
            lists: HashMap::new(),
            focus: HashMap::new(),
            dragging: None,
            hover: None,
            notice: None,
        }
    }

    pub fn board_id(&self) -> Uuid {
        self.board
    }

    /// The Space the board sits in, by name.
    pub fn space_name(&self) -> Option<&str> {
        self.space_name.as_deref()
    }

    /// Shows `notice` as if a move had just failed (the screenshot harness).
    pub fn show_notice(&mut self, notice: Notice, cx: &mut Context<Self>) {
        self.notice = Some(notice);
        cx.notify();
    }

    pub fn notice(&self) -> Option<&Notice> {
        self.notice.as_ref()
    }

    /// The board as it is now, optimistic moves included.
    pub fn data<'a>(&self, cx: &'a App) -> Option<&'a Board> {
        match self.query.read(cx).phase() {
            Phase::Ready { data, .. } => Some(data),
            _ => None,
        }
    }

    pub fn retry(&mut self, cx: &mut Context<Self>) {
        self.query.refetch(cx);
    }

    /// The cards of the lane that holds `card`, in the order the lane shows them.
    pub fn lane_of(&self, card: Uuid, cx: &App) -> Vec<Uuid> {
        self.data(cx)
            .and_then(|b| {
                b.lanes()
                    .into_iter()
                    .find(|l| l.cards.iter().any(|c| c.id == card))
                    .map(|l| l.cards.iter().map(|c| c.id).collect())
            })
            .unwrap_or_default()
    }

    // ─── Moving ─────────────────────────────────────────────────────────────────────────────────────────────

    /// Drops `card` into `lane` as the `index`th of its cards (the card itself not counted).
    pub fn drop_card(
        &mut self,
        card: Uuid,
        lane: Option<Uuid>,
        index: usize,
        cx: &mut Context<Self>,
    ) {
        self.dragging = None;
        self.hover = None;
        let Some(board) = self.data(cx) else {
            return;
        };
        // A card whose last move has not been answered still carries the old version.
        if board.card(card).is_none_or(|c| c.pending) {
            cx.notify();
            return;
        }
        let Some(plan) = board.plan_move(card, lane, index) else {
            cx.notify();
            return;
        };
        let status_field = board.status_field;
        let title = board
            .card(card)
            .map(|c| c.title.clone())
            .unwrap_or_default();
        let from = board
            .card(card)
            .and_then(|c| c.status)
            .and_then(|s| board.status(s))
            .map(|s| s.name.clone())
            .unwrap_or_else(|| lane_copy::LANE_NO_STATUS.to_owned());
        self.notice = None;
        let key = keys::board_full(self.workspace, self.board);
        let rollbacks: Vec<_> = QueryCache::update::<Board>(cx, &key, |b| b.apply(&plan))
            .into_iter()
            .collect();
        let (api, view) = (self.api.clone(), cx.entity().downgrade());
        let invalidate = keys::item_write_scope(self.account, self.workspace, self.board, card);
        QueryCache::mutate(
            cx,
            Box::pin(async move { api.move_card(status_field, plan).await }),
            rollbacks,
            invalidate,
            move |result, cx| {
                if let (Err(error), Some(view)) = (result, view.upgrade()) {
                    view.update(cx, |this, cx| {
                        this.notice = Some(failure_notice(&error, &title, &from));
                        cx.notify();
                    });
                }
            },
        );
        cx.notify();
    }

    /// Alt and an arrow: left and right to the next lane that has a status, at the card's own place; up and down one
    /// place in its lane.
    pub fn step_card(&mut self, card: Uuid, step: Step, cx: &mut Context<Self>) {
        let Some(board) = self.data(cx) else {
            return;
        };
        let lanes = board.lanes();
        let Some((at, lane)) = lanes
            .iter()
            .enumerate()
            .find(|(_, l)| l.cards.iter().any(|c| c.id == card))
        else {
            return;
        };
        let place = lane.cards.iter().position(|c| c.id == card).unwrap_or(0);
        let (target, index) = match step {
            Step::Up => match place.checked_sub(1) {
                Some(index) => (lane_key(lane.status), index),
                None => return,
            },
            Step::Down => {
                if place + 1 >= lane.cards.len() {
                    return;
                }
                (lane_key(lane.status), place + 1)
            }
            Step::Left | Step::Right => {
                let found = if step == Step::Left {
                    lanes[..at].iter().rev().find(|l| l.status.is_some())
                } else {
                    lanes[at + 1..].iter().find(|l| l.status.is_some())
                };
                let Some(found) = found else {
                    return;
                };
                (lane_key(found.status), place.min(found.cards.len()))
            }
        };
        self.drop_card(card, target, index, cx);
    }

    fn set_hover(&mut self, hover: Hover, cx: &mut Context<Self>) {
        if self.hover != Some(hover) {
            self.hover = Some(hover);
            cx.notify();
        }
    }

    fn card_key(&mut self, card: Uuid, event: &KeyDownEvent, cx: &mut Context<Self>) {
        let key = event.keystroke.key.as_str();
        if event.keystroke.modifiers.alt {
            let step = match key {
                "up" => Step::Up,
                "down" => Step::Down,
                "left" => Step::Left,
                "right" => Step::Right,
                _ => return,
            };
            self.step_card(card, step, cx);
            cx.stop_propagation();
        } else if key == "enter" || key == "space" {
            cx.emit(BoardEvent::OpenItem(card));
        }
    }

    // ─── Drawing ────────────────────────────────────────────────────────────────────────────────────────────

    fn card_rows(
        &mut self,
        cards: &[&Card],
        board: &Board,
        cx: &mut Context<Self>,
    ) -> Vec<CardRow> {
        let now = self.deps.now();
        let offset = self.deps.offset;
        cards
            .iter()
            .map(|card| {
                let focus = self
                    .focus
                    .entry(card.id)
                    .or_insert_with(|| cx.focus_handle())
                    .clone();
                let done = card
                    .status
                    .and_then(|s| board.status(s))
                    .is_some_and(|s| s.bucket == Bucket::Done);
                CardRow {
                    id: card.id,
                    key: card.key.clone(),
                    title: card.title.clone(),
                    label: card.labels.first().cloned(),
                    due: card.due.map(|due| {
                        let same_day = due.with_timezone(&offset).date_naive()
                            == now.with_timezone(&offset).date_naive();
                        let text = if same_day {
                            cat::WORK_DUE_TODAY.to_owned()
                        } else {
                            format::day_month(due, offset)
                        };
                        (text, due < now && !same_day && !done)
                    }),
                    checklist: (card.checklist.1 > 0).then_some(card.checklist),
                    assignee: card.assignees.first().map(|p| (p.name.clone(), p.id)),
                    pending: card.pending,
                    focus,
                }
            })
            .collect()
    }

    fn lane_column(
        &mut self,
        t: Theme,
        status: Option<&Status>,
        rows: Vec<CardRow>,
        cx: &mut Context<Self>,
    ) -> AnyElement {
        let lane = lane_key(status);
        let name = status
            .map(|s| s.name.clone())
            .unwrap_or_else(|| lane_copy::LANE_NO_STATUS.to_owned());
        let id_part = lane.map(|l| l.to_string()).unwrap_or_else(|| "none".into());
        let signature: Vec<_> = rows
            .iter()
            .map(|r| (r.id, r.title.len() as i64, r.pending, r.checklist.is_some()))
            .collect();
        let lane_list = self.lists.entry(lane).or_insert_with(|| LaneList {
            state: ListState::new(0, ListAlignment::Top, px(400.)),
            signature: Vec::new(),
        });
        if lane_list.signature != signature {
            let top = lane_list.state.logical_scroll_top();
            lane_list.state.reset(rows.len());
            lane_list.state.scroll_to(top);
            lane_list.signature = signature;
        }
        let state = lane_list.state.clone();
        let shown: Vec<Uuid> = rows.iter().map(|r| r.id).collect();
        // Where the drop line goes: before the card that is the hover place among the others, else after the last.
        let line_before: Option<Option<Uuid>> = self
            .hover
            .filter(|h| h.lane == lane)
            .zip(self.dragging)
            .map(|(h, dragged)| {
                let others: Vec<Uuid> = shown.iter().copied().filter(|id| *id != dragged).collect();
                others.get(h.index).copied()
            });
        let dragging = self.dragging;
        let count = rows.len();
        let rows = Rc::new(rows);
        let view = cx.entity().downgrade();
        let lane_name = name.clone();
        let hover_lane = view.clone();
        let drop_lane = view.clone();
        let shown_for_move = shown.clone();
        let filler_shown = shown.clone();
        let body: AnyElement = if count == 0 {
            div()
                .id(SharedString::from(format!("lane-empty-{id_part}")))
                .role(Role::Status)
                .aria_label(lane_copy::LANE_EMPTY_TITLE)
                .test_support()
                .flex()
                .flex_col()
                .items_center()
                .justify_center()
                .gap(px(4.))
                .h(px(96.))
                .px(px(12.))
                .rounded(px(10.))
                .border_1()
                .border_color(t.line_strong())
                .border_dashed()
                .text_color(t.muted())
                .child(
                    div()
                        .text_size(px(13.))
                        .font_weight(FontWeight::MEDIUM)
                        .child(lane_copy::LANE_EMPTY_TITLE),
                )
                .child(
                    div()
                        .text_size(px(12.))
                        .text_center()
                        .child(lane_copy::LANE_EMPTY_HINT),
                )
                .into_any_element()
        } else {
            let rows_for_list = rows.clone();
            let view = view.clone();
            let shown = shown.clone();
            list(state, move |ix, _, _| {
                let Some(row) = rows_for_list.get(ix) else {
                    return div().into_any_element();
                };
                let line = match line_before {
                    Some(Some(before)) => before == row.id && dragging != Some(row.id),
                    _ => false,
                };
                let line_end = line_before == Some(None)
                    && ix + 1 == rows_for_list.len()
                    && !(rows_for_list.len() == 1 && dragging == Some(row.id));
                card_view(
                    t,
                    row.clone(),
                    line,
                    line_end,
                    lane,
                    ix,
                    &shown,
                    view.clone(),
                )
            })
            .flex_1()
            .min_h_0()
            .into_any_element()
        };
        div()
            .id(SharedString::from(format!("lane-{id_part}")))
            .role(Role::Group)
            .aria_label(format!(
                "{name}, {}",
                copy::fill(
                    lane_copy::LANE_COUNT_OTHER,
                    &[("count", &count.to_string())]
                )
            ))
            .test_support()
            .flex_1()
            .min_w_0()
            .flex()
            .flex_col()
            .pt(px(12.))
            .on_drag_move::<Dragged>(move |event, _, cx| {
                if event.bounds.contains(&event.event.position) {
                    let (shown, lane) = (shown_for_move.clone(), lane);
                    hover_lane
                        .update(cx, |this, cx| {
                            let end = this.dragging.map_or(shown.len(), |d| {
                                shown.iter().filter(|id| **id != d).count()
                            });
                            if this.hover.is_none_or(|h| h.lane != lane) {
                                this.set_hover(Hover { lane, index: end }, cx);
                            }
                        })
                        .ok();
                }
            })
            .on_drop::<Dragged>(move |dragged, _, cx| {
                let (card, lane) = (dragged.card, lane);
                drop_lane
                    .update(cx, |this, cx| {
                        let index = this
                            .hover
                            .filter(|h| h.lane == lane)
                            .map(|h| h.index)
                            .unwrap_or(usize::MAX);
                        this.drop_card(card, lane, index, cx);
                    })
                    .ok();
            })
            .child(
                div()
                    .flex()
                    .items_center()
                    .flex_none()
                    .gap(px(8.))
                    .h(px(24.))
                    .mb(px(10.))
                    .text_size(px(13.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .when_some(status, |d, s| {
                        d.child(
                            div()
                                .size(px(8.))
                                .rounded_full()
                                .flex_none()
                                .bg(t.status_dot(tone(s.bucket))),
                        )
                    })
                    .child(div().truncate().child(name.clone()))
                    .child(
                        div().ml(px(2.)).child(
                            Badge::new(
                                SharedString::from(format!("lane-count-{id_part}")),
                                count.to_string(),
                                copy::fill(
                                    lane_copy::LANE_COUNT_OTHER,
                                    &[("count", &count.to_string())],
                                ),
                            )
                            .tone(BadgeTone::Neutral),
                        ),
                    )
                    .when(status.is_some(), |d| {
                        d.child(div().ml_auto().child(icon_button(
                            t,
                            SharedString::from(format!("lane-add-{id_part}")),
                            copy::fill(copy::LANE_ADD_LABEL, &[("lane", &lane_name)]),
                            "plus",
                            cx.listener(|_, _, _, cx| cx.emit(BoardEvent::AddItem)),
                        )))
                    }),
            )
            .child(body)
            .child(
                // The empty ground below the cards: a drop here goes to the end of the lane.
                div()
                    .id(SharedString::from(format!("lane-end-{id_part}")))
                    .flex_none()
                    .min_h(px(if count == 0 { 0. } else { 24. }))
                    .on_drag_move::<Dragged>({
                        let view = view.clone();
                        move |event, _, cx| {
                            if event.bounds.contains(&event.event.position) {
                                let (shown, lane) = (filler_shown.clone(), lane);
                                view.update(cx, |this, cx| {
                                    let end = this.dragging.map_or(shown.len(), |d| {
                                        shown.iter().filter(|id| **id != d).count()
                                    });
                                    this.set_hover(Hover { lane, index: end }, cx);
                                })
                                .ok();
                            }
                        }
                    }),
            )
            .into_any_element()
    }

    fn header(&self, t: Theme, board: &Board, cx: &mut Context<Self>) -> AnyElement {
        let mut subtitle = Vec::new();
        subtitle.extend(self.space_name.clone());
        subtitle.push(copy::fill(
            copy::BOARD_ITEMS,
            &[(
                "count",
                &board
                    .total
                    .max(board.groups.iter().map(|g| g.cards.len() as i32).sum())
                    .to_string(),
            )],
        ));
        subtitle.extend(board.description.clone());
        let shown = board.members.iter().take(4);
        let more = board.members.len().saturating_sub(4);
        let ring = BoxShadow {
            color: t.page(),
            offset: point(px(0.), px(0.)),
            blur_radius: px(0.),
            spread_radius: px(2.),
            inset: false,
        };
        div()
            .flex()
            .items_center()
            .justify_between()
            .flex_none()
            .h(px(56.))
            .px(px(20.))
            .border_b_1()
            .border_color(t.line())
            .child(
                div()
                    .flex()
                    .flex_col()
                    .min_w_0()
                    .child(
                        div()
                            .id("board-title")
                            .role(Role::Heading)
                            .aria_label(board.title.clone())
                            .test_support()
                            .text_size(px(17.))
                            .line_height(px(22.))
                            .font_weight(FontWeight::SEMIBOLD)
                            .truncate()
                            .child(board.title.clone()),
                    )
                    .child(
                        div()
                            .text_size(px(12.))
                            .line_height(px(16.))
                            .text_color(t.muted())
                            .truncate()
                            .child(subtitle.join(" · ")),
                    ),
            )
            .child(
                div()
                    .flex()
                    .items_center()
                    .gap(px(12.))
                    .child(
                        div()
                            .id("board-members")
                            .role(Role::Group)
                            .aria_label(copy::BOARD_MEMBERS)
                            .test_support()
                            .flex()
                            .children(shown.enumerate().map(|(i, p)| {
                                div()
                                    .when(i > 0, |d| d.ml(px(-6.)))
                                    .rounded_full()
                                    .shadow(vec![ring.clone()])
                                    .child(
                                        Avatar::new(
                                            SharedString::from(format!("board-member-{i}")),
                                            p.name.clone(),
                                            format::person_initials(&p.name),
                                        )
                                        .size(26.)
                                        .tone(format::person_tone(p.id)),
                                    )
                            }))
                            .when(more > 0, |d| {
                                d.child(
                                    div()
                                        .ml(px(-6.))
                                        .size(px(26.))
                                        .flex()
                                        .items_center()
                                        .justify_center()
                                        .rounded_full()
                                        .shadow(vec![ring.clone()])
                                        .bg(t.hover())
                                        .text_color(t.muted())
                                        .text_size(px(10.))
                                        .font_weight(FontWeight::SEMIBOLD)
                                        .child(format!("+{more}")),
                                )
                            }),
                    )
                    .child(
                        Button::new("board-share", copy::BOARD_SHARE)
                            .icon("upload")
                            .on_click(cx.listener(|_, _, _, cx| cx.emit(BoardEvent::OpenWeb))),
                    ),
            )
            .into_any_element()
    }

    fn toolbar(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let tab = |id: &'static str, label: &'static str, icon_name: &'static str, on: bool| {
            div()
                .id(id)
                .role(Role::Button)
                .aria_label(label)
                .aria_selected(on)
                .test_support()
                .flex()
                .items_center()
                .gap(px(6.))
                .h(px(28.))
                .px(px(12.))
                .rounded(px(6.))
                .text_size(px(12.5))
                .font_weight(if on {
                    FontWeight::SEMIBOLD
                } else {
                    FontWeight::MEDIUM
                })
                .text_color(if on { t.text() } else { t.muted() })
                .cursor_pointer()
                .tab_index(0)
                .when(on, |d| {
                    d.bg(t.surface()).shadow(vec![
                        BoxShadow {
                            color: t.text().opacity(0.12),
                            offset: point(px(0.), px(0.)),
                            blur_radius: px(0.),
                            spread_radius: px(0.5),
                            inset: false,
                        },
                        BoxShadow {
                            color: t.text().opacity(0.1),
                            offset: point(px(0.), px(1.)),
                            blur_radius: px(2.),
                            spread_radius: px(0.),
                            inset: false,
                        },
                    ])
                })
                .when(!on, |d| {
                    d.hover(move |s| s.text_color(t.text()))
                        .on_click(cx.listener(|_, _, _, cx| cx.emit(BoardEvent::OpenWeb)))
                })
                .focus_visible(move |s| s.border_2().border_color(t.ring()))
                .child(icon(icon_name, 14., if on { t.text() } else { t.muted() }))
                .child(label)
        };
        div()
            .flex()
            .items_center()
            .justify_between()
            .flex_none()
            .h(px(48.))
            .px(px(20.))
            .child(
                div()
                    .id("board-views")
                    .role(Role::Group)
                    .aria_label(copy::BOARD_VIEWS)
                    .test_support()
                    .flex()
                    .gap(px(2.))
                    .p(px(2.))
                    .rounded(px(8.))
                    .bg(t.field())
                    .child(tab("view-list", copy::VIEW_LIST, "list", false))
                    .child(tab("view-kanban", copy::VIEW_KANBAN, "kanban", true))
                    .child(tab("view-calendar", copy::VIEW_CALENDAR, "calendar", false))
                    .child(tab("view-timeline", copy::VIEW_TIMELINE, "timeline", false)),
            )
            .child(
                div()
                    .flex()
                    .gap(px(8.))
                    .child(
                        Button::new("board-filter", copy::BOARD_FILTER)
                            .small()
                            .icon("filter")
                            .on_click(cx.listener(|_, _, _, cx| cx.emit(BoardEvent::OpenWeb))),
                    )
                    .child(
                        Button::new("board-add", copy::BOARD_ADD_ITEM)
                            .small()
                            .primary()
                            .icon("plus")
                            .on_click(cx.listener(|_, _, _, cx| cx.emit(BoardEvent::AddItem))),
                    ),
            )
            .into_any_element()
    }

    fn notice_bar(&self, t: Theme, cx: &mut Context<Self>) -> Option<AnyElement> {
        let notice = self.notice.clone()?;
        Some(
            div()
                .id("board-notice")
                .role(Role::Alert)
                .aria_label(notice.text.clone())
                .test_support()
                .absolute()
                .bottom(px(24.))
                .left_0()
                .right_0()
                .flex()
                .justify_center()
                .child(
                    div()
                        .flex()
                        .items_center()
                        .gap(px(12.))
                        .max_w(px(560.))
                        .py(px(10.))
                        .pl(px(16.))
                        .pr(px(8.))
                        .rounded(px(10.))
                        .border_1()
                        .border_color(t.line_strong())
                        .bg(t.surface())
                        .text_size(px(13.))
                        .shadow(vec![BoxShadow {
                            color: t.text().opacity(0.2),
                            offset: point(px(0.), px(8.)),
                            blur_radius: px(24.),
                            spread_radius: px(0.),
                            inset: false,
                        }])
                        .child(div().w(px(3.)).h(px(18.)).rounded(px(2.)).bg(t.danger()))
                        .child(div().flex_1().child(notice.text))
                        .child(icon_button(
                            t,
                            "board-notice-close".into(),
                            lane_copy::SHELL_CLOSE.to_owned(),
                            "x",
                            cx.listener(|this, _, _, cx| {
                                this.notice = None;
                                cx.notify();
                            }),
                        )),
                )
                .into_any_element(),
        )
    }

    fn loading(&self, t: Theme) -> AnyElement {
        div()
            .id("board-loading")
            .role(Role::Status)
            .aria_label(copy::BOARD_LOADING)
            .test_support()
            .flex_1()
            .min_h_0()
            .flex()
            .flex_col()
            .child(
                div()
                    .flex()
                    .flex_col()
                    .justify_center()
                    .gap(px(6.))
                    .h(px(56.))
                    .px(px(20.))
                    .border_b_1()
                    .border_color(t.line())
                    .child(Skeleton::new("board-sk-title", 16.).width(220.))
                    .child(Skeleton::new("board-sk-sub", 10.).width(160.)),
            )
            .child(div().h(px(48.)))
            .child(
                div()
                    .flex_1()
                    .flex()
                    .gap(px(16.))
                    .px(px(20.))
                    .pt(px(16.))
                    .bg(t.canvas())
                    .children((0..4u32).map(|lane| {
                        div()
                            .flex_1()
                            .flex()
                            .flex_col()
                            .gap(px(10.))
                            .child(Skeleton::new(("board-sk-lane", lane), 14.).width(110.))
                            .children((0..3u32).map(move |card| {
                                div()
                                    .flex()
                                    .flex_col()
                                    .gap(px(8.))
                                    .p(px(12.))
                                    .rounded(px(10.))
                                    .border_1()
                                    .border_color(t.line())
                                    .bg(t.surface())
                                    .child(
                                        Skeleton::new(("board-sk-id", lane * 3 + card), 10.)
                                            .width(56.),
                                    )
                                    .child(Skeleton::new(("board-sk-t", lane * 3 + card), 12.))
                                    .child(
                                        Skeleton::new(("board-sk-t2", lane * 3 + card), 12.)
                                            .width(120.),
                                    )
                            }))
                    })),
            )
            .into_any_element()
    }

    fn failed(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        div()
            .id("board-error")
            .role(Role::Alert)
            .aria_label(copy::BOARD_ERROR_TITLE)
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
                            .child(copy::BOARD_ERROR_TITLE),
                    )
                    .child(
                        div()
                            .text_size(px(14.))
                            .line_height(px(22.))
                            .text_color(t.muted())
                            .child(copy::BOARD_ERROR_BODY),
                    )
                    .child(
                        div().mt(px(8.)).child(
                            Button::new("board-retry", copy::RETRY)
                                .primary()
                                .on_click(cx.listener(|this, _, _, cx| this.retry(cx))),
                        ),
                    ),
            )
            .into_any_element()
    }
}

/// A line for a move that did not go through.
fn failure_notice(error: &ApiError, title: &str, from: &str) -> Notice {
    let text = match error.kind {
        ErrorKind::Conflict => copy::fill(
            lane_copy::LANE_CONFLICT_CHANGED,
            &[("actor", lane_copy::LANE_SOMEONE), ("title", title)],
        ),
        ErrorKind::Network => lane_copy::SHELL_MOVE_FAILED_OFFLINE.to_owned(),
        ErrorKind::Forbidden => lane_copy::SHELL_MOVE_FAILED_FORBIDDEN.to_owned(),
        _ => copy::fill(
            lane_copy::LANE_MOVE_FAILED,
            &[("title", title), ("lane", from)],
        ),
    };
    Notice {
        text,
        conflict: error.kind == ErrorKind::Conflict,
    }
}

fn icon_button(
    t: Theme,
    id: SharedString,
    label: String,
    name: &'static str,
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
        .cursor_pointer()
        .tab_index(0)
        .hover(move |s| s.bg(t.hover()))
        .focus_visible(move |s| s.bg(t.hover()).border_1().border_color(t.ring()))
        .on_click(on_click)
        .child(icon(name, 15., t.muted()))
        .into_any_element()
}

/// One card of a lane.
#[allow(clippy::too_many_arguments)]
fn card_view(
    t: Theme,
    row: CardRow,
    line_before: bool,
    line_end: bool,
    lane: Option<Uuid>,
    ix: usize,
    shown: &[Uuid],
    view: gpui_kit::WeakEntity<BoardScreen>,
) -> AnyElement {
    let id = row.id;
    let label = copy::fill(
        copy::CARD_LABEL,
        &[
            ("key", row.key.as_deref().unwrap_or_default()),
            ("title", &row.title),
        ],
    );
    let dragged = Dragged {
        card: id,
        key: row.key.clone(),
        title: row.title.clone(),
    };
    let line = |top: bool| {
        div()
            .absolute()
            .left_0()
            .right_0()
            .when(top, |d| d.top(px(-6.)))
            .when(!top, |d| d.bottom(px(4.)))
            .h(px(2.))
            .rounded(px(1.))
            .bg(t.accent())
    };
    let hover_view = view.clone();
    let drag_view = view.clone();
    let key_view = view.clone();
    let click_view = view.clone();
    let shown = shown.to_vec();
    let pending = row.pending;
    div()
        .relative()
        .pb(px(10.))
        .when(line_before, |d| d.child(line(true)))
        .when(line_end, |d| d.child(line(false)))
        .child(
            div()
                .id(SharedString::from(format!("card-{id}")))
                .role(Role::ListItem)
                .aria_label(if pending {
                    format!("{label}, {}", copy::CARD_MOVING)
                } else {
                    label
                })
                .test_support()
                .track_focus(&row.focus)
                .tab_index(0)
                .key_context("BoardCard")
                .block()
                .px(px(12.))
                .pt(px(11.))
                .pb(px(10.))
                .rounded(px(10.))
                .border_1()
                .border_color(t.line())
                .bg(t.surface())
                .shadow(vec![BoxShadow {
                    color: t.text().opacity(0.04),
                    offset: point(px(0.), px(1.)),
                    blur_radius: px(1.),
                    spread_radius: px(0.),
                    inset: false,
                }])
                .when(pending, |d| d.opacity(0.6))
                .cursor_pointer()
                .hover(move |s| s.border_color(t.line_strong()))
                .focus_visible(move |s| s.border_2().border_color(t.ring()))
                .on_click(move |_, _, cx| {
                    click_view
                        .update(cx, |_, cx| cx.emit(BoardEvent::OpenItem(id)))
                        .ok();
                })
                .on_key_down(move |event, _, cx| {
                    key_view
                        .update(cx, |this, cx| this.card_key(id, event, cx))
                        .ok();
                })
                .on_drag(dragged, move |dragged, _, _, cx| {
                    // The drag has begun: the board draws the drop line and dims this card from now on.
                    drag_view
                        .update(cx, |this, cx| {
                            this.dragging = Some(dragged.card);
                            cx.notify();
                        })
                        .ok();
                    cx.new(|_| DragPreview(dragged.clone()))
                })
                .on_drag_move::<Dragged>(move |event, _, cx| {
                    if event.bounds.contains(&event.event.position) {
                        let center = event.bounds.center().y;
                        let after = event.event.position.y >= center;
                        let (shown, lane) = (shown.clone(), lane);
                        hover_view
                            .update(cx, |this, cx| {
                                if let Some(dragged) = this.dragging {
                                    let raw = ix + usize::from(after);
                                    let index = others_index(&shown, dragged, raw);
                                    this.set_hover(Hover { lane, index }, cx);
                                }
                            })
                            .ok();
                    }
                })
                .child(
                    div()
                        .text_size(px(11.5))
                        .line_height(px(18.))
                        .text_color(t.muted())
                        .font_family(nx_ui::FONT_MONO)
                        .children(row.key.clone()),
                )
                .child(
                    div()
                        .mt(px(3.))
                        .text_size(px(13.))
                        .line_height(px(19.))
                        .font_weight(FontWeight::MEDIUM)
                        .line_clamp(2)
                        .text_ellipsis()
                        .child(row.title.clone()),
                )
                .child(
                    div()
                        .flex()
                        .items_center()
                        .gap(px(10.))
                        .mt(px(10.))
                        .text_size(px(12.))
                        .text_color(t.muted())
                        .when_some(row.label.clone(), |d, label| {
                            d.child(
                                div()
                                    .flex()
                                    .items_center()
                                    .h(px(18.))
                                    .px(px(6.))
                                    .rounded(px(5.))
                                    .bg(t.hover())
                                    .text_size(px(11.))
                                    .font_weight(FontWeight::MEDIUM)
                                    .child(label),
                            )
                        })
                        .when_some(row.due.clone(), |d, (text, overdue)| {
                            d.child(
                                div()
                                    .flex()
                                    .items_center()
                                    .gap(px(4.))
                                    .when(overdue, |d| {
                                        d.text_color(t.danger()).font_weight(FontWeight::SEMIBOLD)
                                    })
                                    .child(icon(
                                        "calendar",
                                        13.,
                                        if overdue { t.danger() } else { t.muted() },
                                    ))
                                    .child(text),
                            )
                        })
                        .when_some(row.checklist, |d, (done, total)| {
                            d.child(
                                div()
                                    .flex()
                                    .items_center()
                                    .gap(px(4.))
                                    .child(icon("check", 13., t.muted()))
                                    .child(format!("{done}/{total}")),
                            )
                        })
                        .child(div().flex_1())
                        .when_some(row.assignee.clone(), |d, (name, person)| {
                            d.child(
                                Avatar::new(
                                    SharedString::from(format!("card-assignee-{id}")),
                                    name.clone(),
                                    format::person_initials(&name),
                                )
                                .size(22.)
                                .tone(format::person_tone(person)),
                            )
                        }),
                ),
        )
        .into_any_element()
}

impl Render for BoardScreen {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        // A drag that ended outside every lane (or was cancelled) leaves nothing to draw.
        if !cx.has_active_drag() && (self.dragging.is_some() || self.hover.is_some()) {
            self.dragging = None;
            self.hover = None;
        }
        let content: AnyElement = match self.query.read(cx).phase() {
            Phase::Loading => self.loading(t),
            Phase::Failed(_) => self.failed(t, cx),
            Phase::Ready { data, .. } => {
                let board = data.clone();
                let header = self.header(t, &board, cx);
                let toolbar = self.toolbar(t, cx);
                let lanes: Vec<AnyElement> = board
                    .lanes()
                    .into_iter()
                    .map(|lane| {
                        let rows = self.card_rows(&lane.cards, &board, cx);
                        self.lane_column(t, lane.status, rows, cx)
                    })
                    .collect();
                let notice = self.notice_bar(t, cx);
                div()
                    .flex_1()
                    .min_h_0()
                    .relative()
                    .flex()
                    .flex_col()
                    .child(header)
                    .child(toolbar)
                    .child(
                        div()
                            .id("board-lanes")
                            .role(Role::Group)
                            .aria_label(board.title.clone())
                            .test_support()
                            .flex_1()
                            .min_h_0()
                            .flex()
                            .gap(px(16.))
                            .px(px(20.))
                            .pt(px(4.))
                            .overflow_hidden()
                            .bg(t.canvas())
                            .children(lanes),
                    )
                    .children(notice)
                    .into_any_element()
            }
        };
        div()
            .id("board")
            .role(Role::Group)
            .aria_label(copy::VIEW_KANBAN)
            .test_support()
            .flex_1()
            .min_w_0()
            .min_h_0()
            .flex()
            .flex_col()
            .child(content)
    }
}
