use super::{ClickHandler, focus_ring};
use crate::{Theme, theme::hsla};
use gpui_kit::{
    App, ClickEvent, ElementId, FontWeight, InteractiveElement, IntoElement, ParentElement,
    RenderOnce, Role, SharedString, StatefulInteractiveElement, Styled, Toggled, Window,
    base::TestSupportExt, div, prelude::FluentBuilder, px,
};
use std::rc::Rc;

/// A filter chip (Command Palette, Inbox): a toggle button, 26px high, pill shaped.
#[derive(IntoElement)]
pub struct Chip {
    id: ElementId,
    label: SharedString,
    selected: bool,
    on_click: Option<ClickHandler>,
}

impl Chip {
    pub fn new(id: impl Into<ElementId>, label: impl Into<SharedString>) -> Self {
        Self {
            id: id.into(),
            label: label.into(),
            selected: false,
            on_click: None,
        }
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

impl RenderOnce for Chip {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let (bg, fg) = if self.selected {
            (t.selected(), t.accent_ink())
        } else {
            (t.hover(), hsla(t.c.muted_foreground))
        };
        div()
            .id(self.id)
            .role(Role::Button)
            .aria_label(self.label.clone())
            .aria_toggled(if self.selected {
                Toggled::True
            } else {
                Toggled::False
            })
            .flex()
            .items_center()
            .h(px(26.))
            .px(px(10.))
            .rounded(px(13.))
            .bg(bg)
            .text_color(fg)
            .text_size(px(12.5))
            .font_weight(if self.selected {
                FontWeight::SEMIBOLD
            } else {
                FontWeight::MEDIUM
            })
            .whitespace_nowrap()
            .flex_none()
            .cursor_pointer()
            .tab_index(0)
            .focus_visible(move |s| s.shadow(vec![focus_ring(t.ring())]))
            .child(self.label)
            .when_some(self.on_click, |d, h| {
                d.on_click(move |ev, window, cx| h(ev, window, cx))
            })
            .test_support()
    }
}
