use super::{ClickHandler, focus_ring};
use crate::Theme;
use gpui_kit::{
    AnyElement, App, ClickEvent, ElementId, FontWeight, InteractiveElement, IntoElement,
    ParentElement, RenderOnce, Role, SharedString, StatefulInteractiveElement, Styled, Window,
    base::TestSupportExt, div, prelude::FluentBuilder, px,
};
use std::rc::Rc;

/// Board `.tk`: a 54px row with a leading element, a title and a meta line, and a trailing element. The title is
/// the accessible name and `selected` is announced.
#[derive(IntoElement)]
pub struct ListRow {
    id: ElementId,
    title: SharedString,
    meta: Option<SharedString>,
    leading: Option<AnyElement>,
    trailing: Option<AnyElement>,
    selected: bool,
    on_click: Option<ClickHandler>,
}

impl ListRow {
    pub fn new(id: impl Into<ElementId>, title: impl Into<SharedString>) -> Self {
        Self {
            id: id.into(),
            title: title.into(),
            meta: None,
            leading: None,
            trailing: None,
            selected: false,
            on_click: None,
        }
    }
    pub fn meta(mut self, meta: impl Into<SharedString>) -> Self {
        self.meta = Some(meta.into());
        self
    }
    pub fn leading(mut self, element: impl IntoElement) -> Self {
        self.leading = Some(element.into_any_element());
        self
    }
    pub fn trailing(mut self, element: impl IntoElement) -> Self {
        self.trailing = Some(element.into_any_element());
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

impl RenderOnce for ListRow {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        div()
            .id(self.id)
            .role(Role::ListItem)
            .aria_label(self.title.clone())
            .aria_selected(self.selected)
            .flex()
            .items_center()
            .gap(px(12.))
            .h(px(54.))
            .px(px(16.))
            .when(self.selected, |d| d.bg(t.selected()))
            .cursor_pointer()
            .tab_index(0)
            .hover(move |s| s.bg(t.hover()))
            .focus_visible(move |s| s.shadow(vec![focus_ring(t.ring())]))
            .when_some(self.leading, |d, e| d.child(e))
            .child(
                div()
                    .flex_1()
                    .min_w_0()
                    .child(
                        div()
                            .text_size(px(13.5))
                            .line_height(px(20.))
                            .font_weight(FontWeight::MEDIUM)
                            .truncate()
                            .child(self.title),
                    )
                    .when_some(self.meta, |d, m| {
                        d.child(
                            div()
                                .text_size(px(12.))
                                .line_height(px(16.))
                                .text_color(t.muted())
                                .truncate()
                                .child(m),
                        )
                    }),
            )
            .when_some(self.trailing, |d, e| d.child(e))
            .when_some(self.on_click, |d, h| {
                d.on_click(move |ev, window, cx| h(ev, window, cx))
            })
            .test_support()
    }
}
