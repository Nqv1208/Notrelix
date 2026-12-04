use super::{ClickHandler, focus_ring};
use crate::{Theme, icon};
use gpui_kit::{
    App, ClickEvent, ElementId, FontWeight, InteractiveElement, IntoElement, ParentElement,
    RenderOnce, Role, SharedString, StatefulInteractiveElement, Styled, Window,
    base::TestSupportExt, div, prelude::FluentBuilder, px,
};
use std::rc::Rc;

/// Board `.sr1`: a 30px sidebar row with a functional icon, a label and an optional count.
#[derive(IntoElement)]
pub struct SidebarItem {
    id: ElementId,
    label: SharedString,
    icon: &'static str,
    count: Option<SharedString>,
    selected: bool,
    on_click: Option<ClickHandler>,
}

impl SidebarItem {
    pub fn new(
        id: impl Into<ElementId>,
        label: impl Into<SharedString>,
        icon: &'static str,
    ) -> Self {
        Self {
            id: id.into(),
            label: label.into(),
            icon,
            count: None,
            selected: false,
            on_click: None,
        }
    }
    pub fn count(mut self, count: impl Into<SharedString>) -> Self {
        self.count = Some(count.into());
        self
    }
    pub fn selected(mut self, selected: bool) -> Self {
        self.selected = selected;
        self
    }
    pub fn on_click(mut self, f: impl Fn(&ClickEvent, &mut Window, &mut App) + 'static) -> Self {
        self.on_click = Some(Rc::new(f));
        self
    }
}

impl RenderOnce for SidebarItem {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let (fg, icon_color) = if self.selected {
            (t.accent_ink(), t.accent_ink())
        } else {
            (t.text(), t.muted())
        };
        div()
            .id(self.id)
            .role(Role::Button)
            .aria_label(self.label.clone())
            .aria_selected(self.selected)
            .flex()
            .items_center()
            .gap(px(9.))
            .h(px(30.))
            .px(px(8.))
            .rounded(px(7.))
            .text_size(px(13.))
            .whitespace_nowrap()
            .text_color(fg)
            .when(self.selected, |d| {
                d.bg(t.selected()).font_weight(FontWeight::SEMIBOLD)
            })
            .cursor_pointer()
            .tab_index(0)
            .when(!self.selected, |d| d.hover(move |s| s.bg(t.hover())))
            .focus_visible(move |s| s.shadow(vec![focus_ring(t.ring())]))
            .child(icon(self.icon, 16., icon_color))
            .child(div().flex_1().min_w_0().truncate().child(self.label))
            .when_some(self.count, |d, c| {
                d.child(div().text_size(px(12.)).text_color(t.muted()).child(c))
            })
            .when_some(self.on_click, |d, h| {
                d.on_click(move |ev, window, cx| h(ev, window, cx))
            })
            .test_support()
    }
}
