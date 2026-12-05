use super::{Badge, BadgeTone, ClickHandler, focus_ring, inset_line};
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
    outlined: bool,
    /// A count after the label ("Chưa đọc 8").
    count: Option<SharedString>,
    on_click: Option<ClickHandler>,
}

impl Chip {
    pub fn new(id: impl Into<ElementId>, label: impl Into<SharedString>) -> Self {
        Self {
            id: id.into(),
            label: label.into(),
            selected: false,
            outlined: false,
            count: None,
            on_click: None,
        }
    }
    pub fn selected(mut self, selected: bool) -> Self {
        self.selected = selected;
        self
    }
    /// The Command Palette's chip: 28px, a 1px outline when off, the selected tint when on.
    pub fn outlined(mut self) -> Self {
        self.outlined = true;
        self
    }
    pub fn count(mut self, count: Option<String>) -> Self {
        self.count = count.map(SharedString::from);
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
        let outlined = self.outlined;
        let (bg, fg) = match (self.selected, outlined) {
            (true, _) => (t.selected(), t.accent_ink()),
            (false, true) => (gpui_kit::transparent_black(), t.muted()),
            (false, false) => (t.hover(), hsla(t.c.muted_foreground)),
        };
        let ring = (outlined && !self.selected).then(|| inset_line(t.line_strong()));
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
            .gap(px(6.))
            .h(px(if outlined { 28. } else { 26. }))
            .px(px(if outlined { 12. } else { 10. }))
            .rounded(px(if outlined { 14. } else { 13. }))
            .bg(bg)
            .when_some(ring, |d, ring| d.shadow(vec![ring]))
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
            .child(self.label.clone())
            .when_some(self.count, |d, count| {
                d.child(
                    Badge::new(
                        SharedString::from(format!("{}-count", self.label)),
                        count.clone(),
                        count,
                    )
                    .tone(BadgeTone::Accent),
                )
            })
            .when_some(self.on_click, |d, h| {
                d.on_click(move |ev, window, cx| h(ev, window, cx))
            })
            .test_support()
    }
}
