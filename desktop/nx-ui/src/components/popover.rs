use crate::Theme;
use crate::theme::hsla;
use gpui_kit::{
    AnyElement, App, BoxShadow, ElementId, InteractiveElement, IntoElement, ParentElement,
    RenderOnce, Role, SharedString, StatefulInteractiveElement, Styled, Window,
    base::TestSupportExt, div, point, prelude::FluentBuilder, px,
};

/// The floating panel of a menu, a popover or the Command Palette list: 12px radius, 1px line, popover shadow.
/// Position it with `anchored`/`deferred` at the call site. `label` names the panel.
#[derive(IntoElement)]
pub struct PopoverShell {
    id: ElementId,
    label: SharedString,
    width: Option<f32>,
    children: Vec<AnyElement>,
}

impl PopoverShell {
    pub fn new(id: impl Into<ElementId>, label: impl Into<SharedString>) -> Self {
        Self {
            id: id.into(),
            label: label.into(),
            width: None,
            children: Vec::new(),
        }
    }
    pub fn width(mut self, width: f32) -> Self {
        self.width = Some(width);
        self
    }
}

impl ParentElement for PopoverShell {
    fn extend(&mut self, elements: impl IntoIterator<Item = AnyElement>) {
        self.children.extend(elements);
    }
}

impl RenderOnce for PopoverShell {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let shadow = BoxShadow {
            color: if t.dark {
                crate::theme::hsla(t.c.rail).opacity(0.9)
            } else {
                t.text().opacity(0.18)
            },
            offset: point(px(0.), px(8.)),
            blur_radius: px(24.),
            spread_radius: px(0.),
            inset: false,
        };
        div()
            .id(self.id)
            .role(Role::Dialog)
            .aria_label(self.label)
            .flex()
            .flex_col()
            .overflow_hidden()
            .rounded(px(12.))
            .border_1()
            .border_color(t.line_strong())
            .bg(hsla(t.c.popover))
            .text_color(hsla(t.c.popover_foreground))
            .shadow(vec![shadow])
            .when_some(self.width, |d, w| d.w(px(w)))
            .children(self.children)
            .test_support()
    }
}
