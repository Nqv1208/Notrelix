use super::ClickHandler;
use crate::Theme;
use gpui_kit::{
    AnyElement, App, BoxShadow, ClickEvent, ElementId, FocusHandle, InteractiveElement,
    IntoElement, ParentElement, RenderOnce, Role, SharedString, StatefulInteractiveElement, Styled,
    Window, actions, base::TestSupportExt, div, point, prelude::FluentBuilder, px,
};
use std::rc::Rc;

actions!(nx_ui, [Dismiss]);

/// Modal shell: a scrim over the whole window and a centred panel (dialog role, `title` as its name).
///
/// Esc (bound under the `NxOverlay` key context by [`crate::init`]) and a click on the scrim both call
/// `on_close`. The owner passes the focus handle the panel tracks: it focuses it when the modal opens and
/// refocuses the element that had focus before when `on_close` runs, so focus returns where it was.
#[derive(IntoElement)]
pub struct Modal {
    id: ElementId,
    title: SharedString,
    focus: FocusHandle,
    width: f32,
    on_close: Option<ClickHandler>,
    children: Vec<AnyElement>,
}

impl Modal {
    pub fn new(
        id: impl Into<ElementId>,
        title: impl Into<SharedString>,
        focus: &FocusHandle,
    ) -> Self {
        Self {
            id: id.into(),
            title: title.into(),
            focus: focus.clone(),
            width: 480.,
            on_close: None,
            children: Vec::new(),
        }
    }
    pub fn width(mut self, width: f32) -> Self {
        self.width = width;
        self
    }
    pub fn on_close(mut self, f: impl Fn(&mut Window, &mut App) + 'static) -> Self {
        self.on_close = Some(Rc::new(
            move |_: &ClickEvent, window: &mut Window, cx: &mut App| f(window, cx),
        ));
        self
    }
}

impl ParentElement for Modal {
    fn extend(&mut self, elements: impl IntoIterator<Item = AnyElement>) {
        self.children.extend(elements);
    }
}

impl RenderOnce for Modal {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let shadow = BoxShadow {
            color: if t.dark {
                crate::theme::hsla(t.c.rail).opacity(0.9)
            } else {
                t.text().opacity(0.25)
            },
            offset: point(px(0.), px(22.)),
            blur_radius: px(60.),
            spread_radius: px(0.),
            inset: false,
        };
        let close_on_scrim = self.on_close.clone();
        let close_on_key = self.on_close;
        let panel_id = ElementId::from((self.id.clone(), "panel"));
        div()
            .id(self.id)
            .absolute()
            .inset_0()
            .flex()
            .items_center()
            .justify_center()
            .bg(t.scrim())
            .when_some(close_on_scrim, |d, close| {
                d.on_click(move |ev, window, cx| close(ev, window, cx))
            })
            .child(
                div()
                    .id(panel_id)
                    .role(Role::Dialog)
                    .aria_label(self.title)
                    .key_context("NxOverlay")
                    .track_focus(&self.focus)
                    .on_click(|_, _, cx| cx.stop_propagation())
                    .when_some(close_on_key, |d, close| {
                        d.on_action(move |_: &Dismiss, window, cx| {
                            close(&ClickEvent::default(), window, cx)
                        })
                    })
                    .flex()
                    .flex_col()
                    .w(px(self.width))
                    .max_h_full()
                    .overflow_hidden()
                    .rounded(px(14.))
                    .bg(t.surface())
                    .text_color(t.text())
                    .shadow(vec![shadow])
                    .children(self.children)
                    .test_support(),
            )
            .test_support()
    }
}
