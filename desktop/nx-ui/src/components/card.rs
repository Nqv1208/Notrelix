use crate::Theme;
use gpui_kit::{
    AnyElement, App, ElementId, InteractiveElement, IntoElement, ParentElement, RenderOnce, Role,
    SharedString, StatefulInteractiveElement, Styled, Window, base::TestSupportExt, div, px,
};

/// Board `.ac3` / `.pan`: a bordered 12px-radius surface. `label` names the group for assistive technology.
#[derive(IntoElement)]
pub struct Card {
    id: ElementId,
    label: SharedString,
    children: Vec<AnyElement>,
}

impl Card {
    pub fn new(id: impl Into<ElementId>, label: impl Into<SharedString>) -> Self {
        Self {
            id: id.into(),
            label: label.into(),
            children: Vec::new(),
        }
    }
}

impl ParentElement for Card {
    fn extend(&mut self, elements: impl IntoIterator<Item = AnyElement>) {
        self.children.extend(elements);
    }
}

impl RenderOnce for Card {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        div()
            .id(self.id)
            .role(Role::Group)
            .aria_label(self.label)
            .flex()
            .flex_col()
            .overflow_hidden()
            .rounded(px(12.))
            .border_1()
            .border_color(t.line())
            .bg(t.surface())
            .children(self.children)
            .test_support()
    }
}
