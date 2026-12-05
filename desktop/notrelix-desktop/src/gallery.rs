//! Developer gallery of the shared components. It is not a product screen: it exists so the base components can
//! be seen, tried with the keyboard and screenshot in light and dark before a real screen uses them.
use gpui_kit::{
    AnyElement, AppContext, Context, Entity, FocusHandle, FontWeight, IntoElement, ParentElement,
    Render, Styled, Subscription, Window,
    component::input::{InputEvent, InputState},
    div,
    prelude::FluentBuilder,
    px,
};
use nx_ui::{
    Avatar, AvatarTone, Badge, BadgeTone, Button, Card, Chip, ListRow, Modal, PopoverShell,
    SidebarItem, TextField, Theme,
};

pub struct Gallery {
    pub modal_open: bool,
    pub selected_row: usize,
    chips: [bool; 3],
    focus: FocusHandle,
    restore_focus: Option<FocusHandle>,
    search: Entity<InputState>,
    _subscription: Subscription,
}

impl Gallery {
    pub fn new(window: &mut Window, cx: &mut Context<Self>) -> Self {
        let search = cx.new(|cx| InputState::new(window, cx).placeholder("Search the gallery"));
        let _subscription = cx.subscribe(&search, |_, _, _: &InputEvent, _| {});
        Self {
            modal_open: false,
            selected_row: 1,
            chips: [true, false, false],
            focus: cx.focus_handle(),
            restore_focus: None,
            search,
            _subscription,
        }
    }

    fn open_modal(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        self.restore_focus = window.focused(cx);
        self.modal_open = true;
        self.focus.focus(window, cx);
        cx.notify();
    }

    fn close_modal(&mut self, window: &mut Window, cx: &mut Context<Self>) {
        self.modal_open = false;
        if let Some(previous) = self.restore_focus.take() {
            previous.focus(window, cx);
        }
        cx.notify();
    }

    fn section(t: Theme, title: &'static str, body: impl IntoElement) -> impl IntoElement {
        div()
            .flex()
            .flex_col()
            .gap(px(8.))
            .child(
                div()
                    .h(px(22.))
                    .flex()
                    .items_center()
                    .text_size(px(13.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .text_color(t.muted())
                    .child(title),
            )
            .child(body)
    }
}

impl Render for Gallery {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let view = cx.entity();

        let sidebar = div()
            .flex()
            .flex_col()
            .flex_none()
            .w(px(248.))
            .h_full()
            .pt(px(52.))
            .px(px(8.))
            .gap(px(1.))
            .bg(t.canvas())
            .border_r_1()
            .border_color(t.line())
            .child(SidebarItem::new("nav-home", "Components", "layout-grid").selected(true))
            .child(SidebarItem::new("nav-inbox", "Inbox", "inbox").count("3"))
            .child(SidebarItem::new("nav-chat", "Chat", "message-circle").count("12"))
            .child(SidebarItem::new("nav-board", "Board", "kanban"));

        let top_bar = div()
            .flex()
            .items_center()
            .gap(px(10.))
            .h(px(52.))
            .px(px(16.))
            .flex_none()
            .border_b_1()
            .border_color(t.line())
            .child(div().flex_1().max_w(px(460.)).child(TextField::new(
                "search",
                &self.search,
                "Search the gallery",
            )))
            .child(div().flex_1())
            .child(
                Button::new("open-modal", "Open modal")
                    .primary()
                    .small()
                    .on_click({
                        let view = view.clone();
                        move |_, window, cx| view.update(cx, |this, cx| this.open_modal(window, cx))
                    }),
            );

        let buttons = div()
            .flex()
            .items_center()
            .gap(px(8.))
            .child(Button::new("b-primary", "Primary").primary())
            .child(Button::new("b-secondary", "Secondary"))
            .child(Button::new("b-ghost", "Ghost").ghost())
            .child(Button::new("b-danger", "Danger").danger())
            .child(Button::new("b-small", "Small").small())
            .child(Button::new("b-icon", "Add item").icon("plus"))
            .child(Button::new("b-off", "Disabled").primary().disabled(true));

        let chips = div().flex().items_center().gap(px(6.)).children(
            ["All", "Items", "People"]
                .iter()
                .enumerate()
                .map(|(i, label)| {
                    let view = view.clone();
                    Chip::new(("chip", i), *label)
                        .selected(self.chips[i])
                        .on_click(move |_, _, cx| {
                            view.update(cx, |this, cx| {
                                this.chips[i] = !this.chips[i];
                                cx.notify();
                            })
                        })
                }),
        );

        let marks = div()
            .flex()
            .items_center()
            .gap(px(10.))
            .child(Badge::new("bd-danger", "15", "15 unread"))
            .child(Badge::new("bd-single", "3", "3 unread"))
            .child(Badge::new("bd-neutral", "42", "42 items").tone(BadgeTone::Neutral))
            .child(Badge::new("bd-accent", "New", "New").tone(BadgeTone::Accent))
            .child(Avatar::new("av-blue", "Minh An", "MA").size(32.))
            .child(
                Avatar::new("av-green", "Bao Tran", "BT")
                    .size(32.)
                    .tone(AvatarTone::Green),
            )
            .child(
                Avatar::new("av-rose", "Hoang Lan", "HL")
                    .size(32.)
                    .tone(AvatarTone::Rose),
            )
            .child(
                Avatar::new("av-amber", "Quang Huy", "QH")
                    .size(32.)
                    .tone(AvatarTone::Amber),
            )
            .child(
                Avatar::new("av-neutral", "Thu Ha", "TH")
                    .size(32.)
                    .tone(AvatarTone::Neutral),
            );

        let rows: Vec<AnyElement> = [
            "Draft the quarterly plan",
            "Review the launch checklist",
            "Reply to the vendor",
        ]
        .iter()
        .enumerate()
        .map(|(i, title)| {
            let view = view.clone();
            ListRow::new(("row", i), *title)
                .meta("Due today")
                .selected(self.selected_row == i)
                .leading(Avatar::new(("row-av", i), "Minh An", "MA").size(24.))
                .trailing(Badge::new(("row-bd", i), "2", "2 comments").tone(BadgeTone::Neutral))
                .on_click(move |_, _, cx| {
                    view.update(cx, |this, cx| {
                        this.selected_row = i;
                        cx.notify();
                    })
                })
                .into_any_element()
        })
        .collect();

        let content = div()
            .flex()
            .flex_col()
            .gap(px(24.))
            .p(px(28.))
            .child(Self::section(t, "Buttons", buttons))
            .child(Self::section(t, "Chips", chips))
            .child(Self::section(t, "Badges and avatars", marks))
            .child(Self::section(
                t,
                "List rows",
                Card::new("rows", "Rows").children(rows),
            ))
            .child(Self::section(
                t,
                "Popover shell",
                PopoverShell::new("popover", "Workspace menu")
                    .width(240.)
                    .child(
                        div()
                            .p(px(10.))
                            .text_size(px(13.))
                            .child("Anchored menus and palettes use this panel."),
                    ),
            ));

        div()
            .size_full()
            .flex()
            .relative()
            .bg(t.surface())
            .text_color(t.text())
            .font_family("Be Vietnam Pro")
            .text_size(px(13.))
            .line_height(px(18.))
            .child(sidebar)
            .child(
                div()
                    .flex()
                    .flex_col()
                    .flex_1()
                    .min_w_0()
                    .child(top_bar)
                    .child(content),
            )
            .when(self.modal_open, |d| {
                d.child(
                    Modal::new("modal", "Rename board", &self.focus)
                        .width(420.)
                        .on_close({
                            let view = view.clone();
                            move |window, cx| {
                                view.update(cx, |this, cx| this.close_modal(window, cx))
                            }
                        })
                        .child(
                            div()
                                .flex()
                                .flex_col()
                                .gap(px(14.))
                                .p(px(20.))
                                .child(
                                    div()
                                        .text_size(px(17.))
                                        .font_weight(FontWeight::SEMIBOLD)
                                        .child("Rename board"),
                                )
                                .child(
                                    div().text_color(t.muted()).child(
                                        "Esc or a click outside closes this and returns focus.",
                                    ),
                                )
                                .child(div().flex().justify_end().gap(px(8.)).child(
                                    Button::new("modal-cancel", "Cancel").on_click({
                                        let view = view.clone();
                                        move |_, window, cx| {
                                            view.update(cx, |this, cx| this.close_modal(window, cx))
                                        }
                                    }),
                                )),
                        ),
                )
            })
    }
}
