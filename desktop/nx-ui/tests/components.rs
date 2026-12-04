//! UI tests of the shared components in a headless GPUI window: role, label, interaction, keyboard and theme.
use gpui_kit::{
    AppContext, Bounds, Context, Entity, FocusHandle, IntoElement, ParentElement, Render, Role,
    Styled, TestAppContext, Window, WindowBounds, WindowOptions,
    component::input::{InputEvent, InputState},
    div, point,
    prelude::FluentBuilder as _,
    px, size,
    test::{TestQueryExt, TestWindowExt},
};
use nx_ui::{
    Avatar, AvatarTone, Badge, BadgeTone, Button, Card, Chip, ListRow, Modal, PopoverShell,
    SidebarItem, TextField,
};
use std::{cell::Cell, rc::Rc};

#[derive(Default)]
struct Counters {
    primary: Cell<u32>,
    disabled: Cell<u32>,
    chip: Cell<u32>,
    row: Cell<u32>,
    sidebar: Cell<u32>,
    closed: Cell<u32>,
}

struct Gallery {
    counters: Rc<Counters>,
    chip_on: bool,
    modal_open: bool,
    focus: FocusHandle,
    field: Entity<InputState>,
}

impl Gallery {
    fn new(counters: Rc<Counters>, window: &mut Window, cx: &mut Context<Self>) -> Self {
        let field = cx.new(|cx| InputState::new(window, cx));
        cx.subscribe(&field, |_, _, _: &InputEvent, _| {}).detach();
        Self {
            counters,
            chip_on: false,
            modal_open: false,
            focus: cx.focus_handle(),
            field,
        }
    }
}

impl Render for Gallery {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let c = self.counters.clone();
        let view = cx.entity();
        div()
            .size_full()
            .flex()
            .flex_col()
            .gap(px(8.))
            .p(px(16.))
            .child(Button::new("primary", "Lưu thay đổi").primary().on_click({
                let c = c.clone();
                move |_, _, _| c.primary.set(c.primary.get() + 1)
            }))
            .child(
                Button::new("disabled", "Xóa")
                    .danger()
                    .disabled(true)
                    .on_click({
                        let c = c.clone();
                        move |_, _, _| c.disabled.set(c.disabled.get() + 1)
                    }),
            )
            .child(
                Chip::new("chip", "Công việc")
                    .selected(self.chip_on)
                    .on_click({
                        let view = view.clone();
                        let c = c.clone();
                        move |_, _, cx| {
                            c.chip.set(c.chip.get() + 1);
                            view.update(cx, |this, cx| {
                                this.chip_on = !this.chip_on;
                                cx.notify();
                            });
                        }
                    }),
            )
            .child(Badge::new("badge", "15", "15 chưa đọc").tone(BadgeTone::Danger))
            .child(Avatar::new("avatar", "Minh An", "MA").tone(AvatarTone::Green))
            .child(
                ListRow::new("row", "Soạn kế hoạch quý")
                    .meta("Hôm nay")
                    .selected(true)
                    .on_click({
                        let c = c.clone();
                        move |_, _, _| c.row.set(c.row.get() + 1)
                    }),
            )
            .child(
                SidebarItem::new("side", "Hộp thư", "inbox")
                    .count("3")
                    .on_click({
                        let c = c.clone();
                        move |_, _, _| c.sidebar.set(c.sidebar.get() + 1)
                    }),
            )
            .child(Card::new("card", "Quá hạn").child(div().child("2")))
            .child(
                PopoverShell::new("pop", "Menu không gian")
                    .width(200.)
                    .child(div().child("Mục")),
            )
            .child(TextField::new("field", &self.field, "Tìm kiếm"))
            .when(self.modal_open, |d| {
                let view = view.clone();
                let c = c.clone();
                d.child(
                    Modal::new("modal", "Đổi tên bảng", &self.focus)
                        .width(320.)
                        .on_close(move |_, cx| {
                            c.closed.set(c.closed.get() + 1);
                            view.update(cx, |this, cx| {
                                this.modal_open = false;
                                cx.notify();
                            });
                        })
                        .child(div().child("Nội dung")),
                )
            })
    }
}

fn open(cx: &mut TestAppContext) -> (gpui_kit::AnyWindowHandle, Entity<Gallery>, Rc<Counters>) {
    cx.update(nx_ui::init);
    let counters = Rc::new(Counters::default());
    let c = counters.clone();
    let (handle, view) = cx.update(|cx| {
        gpui_kit::open_window(
            WindowOptions {
                window_bounds: Some(WindowBounds::Windowed(Bounds {
                    origin: point(px(0.), px(0.)),
                    size: size(px(600.), px(700.)),
                })),
                ..Default::default()
            },
            cx,
            move |window, cx| cx.new(|cx| Gallery::new(c, window, cx)),
        )
        .expect("window")
    });
    (handle, view, counters)
}

fn render(cx: &mut TestAppContext, handle: gpui_kit::AnyWindowHandle) {
    cx.update_window(handle, |_, window, cx| window.render_frame(cx))
        .expect("window");
}

#[gpui_kit::test]
fn every_component_has_a_role_and_a_label(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx);
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        let expect = [
            ("Lưu thay đổi", Role::Button),
            ("Xóa", Role::Button),
            ("Công việc", Role::Button),
            ("15 chưa đọc", Role::Status),
            ("Minh An", Role::Image),
            ("Soạn kế hoạch quý", Role::ListItem),
            ("Hộp thư", Role::Button),
            ("Quá hạn", Role::Group),
            ("Menu không gian", Role::Dialog),
        ];
        for (label, role) in expect {
            assert_eq!(
                window.find_by_label(label).role(),
                Some(role),
                "role of {label:?}"
            );
        }
        window.find_by_label("Tìm kiếm");
    })
    .expect("window");
}

#[gpui_kit::test]
fn button_runs_its_handler_and_a_disabled_one_does_not(cx: &mut TestAppContext) {
    let (handle, _, counters) = open(cx);
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        window.click("primary", cx);
        window.click("disabled", cx);
    })
    .expect("window");
    assert_eq!(counters.primary.get(), 1);
    assert_eq!(counters.disabled.get(), 0);
}

#[gpui_kit::test]
fn button_activates_from_the_keyboard(cx: &mut TestAppContext) {
    let (handle, _, counters) = open(cx);
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        window.click("primary", cx);
        window.press("enter", cx);
        window.press("space", cx);
    })
    .expect("window");
    assert_eq!(
        counters.primary.get(),
        3,
        "one click, then Enter and Space on the focused button"
    );
}

#[gpui_kit::test]
fn chip_announces_its_toggle_state(cx: &mut TestAppContext) {
    let (handle, _, counters) = open(cx);
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        assert_eq!(window.find("chip").checked(), Some(false));
        window.click("chip", cx);
        window.render_frame(cx);
        assert_eq!(window.find("chip").checked(), Some(true));
    })
    .expect("window");
    assert_eq!(counters.chip.get(), 1);
}

#[gpui_kit::test]
fn row_and_sidebar_item_report_selection_and_click(cx: &mut TestAppContext) {
    let (handle, _, counters) = open(cx);
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        assert_eq!(window.find("row").selected(), Some(true));
        assert_eq!(window.find("side").selected(), Some(false));
        window.click("row", cx);
        window.click("side", cx);
    })
    .expect("window");
    assert_eq!((counters.row.get(), counters.sidebar.get()), (1, 1));
}

#[gpui_kit::test]
fn component_sizes_match_the_boards(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx);
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        let h = |id: &str| window.find(id.to_owned()).bounds().size.height;
        assert_eq!(h("primary"), px(32.), "button height");
        assert_eq!(h("chip"), px(26.), "chip height");
        assert_eq!(h("badge"), px(20.), "badge height");
        assert_eq!(h("avatar"), px(28.), "avatar size");
        assert_eq!(h("row"), px(54.), "list row height");
        assert_eq!(h("side"), px(30.), "sidebar item height");
        assert_eq!(window.find("pop").bounds().size.width, px(200.));
    })
    .expect("window");
}

#[gpui_kit::test]
fn escape_closes_the_modal_and_so_does_a_scrim_click(cx: &mut TestAppContext) {
    let (handle, view, counters) = open(cx);
    for dismiss in ["escape", "scrim"] {
        view.update(cx, |this, cx| {
            this.modal_open = true;
            cx.notify();
        });
        cx.update_window(handle, |_, window, cx| {
            window.render_frame(cx);
            assert_eq!(
                window.find_by_label("Đổi tên bảng").role(),
                Some(Role::Dialog)
            );
            view.update(cx, |this, cx| this.focus.focus(window, cx));
            window.render_frame(cx);
            if dismiss == "escape" {
                window.press("escape", cx);
            } else {
                window.click_at("modal", point(px(5.), px(5.)), cx);
            }
            window.render_frame(cx);
            assert!(
                window.try_find("modal").is_none(),
                "modal closed by {dismiss}"
            );
        })
        .expect("window");
    }
    assert_eq!(counters.closed.get(), 2);
}

#[gpui_kit::test]
fn text_field_takes_vietnamese_text(cx: &mut TestAppContext) {
    let (handle, view, _) = open(cx);
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        window.click("field", cx);
        window.input("Tiếng Việt: đường", cx);
        let value = view.read(cx).field.read(cx).value();
        assert_eq!(value.as_ref(), "Tiếng Việt: đường");
    })
    .expect("window");
}

#[gpui_kit::test]
fn theme_follows_the_system_and_can_be_forced(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx);
    render(cx, handle);
    cx.update(|cx| {
        nx_ui::theme::set_dark(true, cx);
        let t = nx_ui::Theme::of(cx);
        assert!(t.dark);
        assert_eq!(t.c.primary, nx_ui::tokens::DARK.primary);
        nx_ui::theme::set_dark(false, cx);
        assert_eq!(nx_ui::Theme::of(cx).c.primary, nx_ui::tokens::LIGHT.primary);
    });
}

#[test]
fn board_icons_are_bundled() {
    use gpui_kit::AssetSource;
    let names = nx_ui::assets::board_icon_names();
    assert!(names.len() >= 43, "{names:?}");
    for name in [
        "search",
        "house",
        "kanban",
        "message-circle",
        "circle-plus",
        "layout-grid",
    ] {
        assert!(
            nx_ui::NxAssets
                .load(&format!("icons/{name}.svg"))
                .expect("load")
                .is_some(),
            "{name}"
        );
    }
    // Lucide fallback still resolves an icon the boards do not draw.
    assert!(
        nx_ui::NxAssets
            .load("icons/chevron-down.svg")
            .expect("load")
            .is_some()
    );
}
