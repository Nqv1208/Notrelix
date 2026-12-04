use super::inset_line;
use crate::Theme;
use gpui_kit::{
    App, BoxShadow, ElementId, Entity, Focusable, InteractiveElement, IntoElement, ParentElement,
    RenderOnce, SharedString, Styled, Window,
    base::TestSupportExt,
    component::input::{Input, InputState},
    div, px,
};

/// Board `.srch`: a 32px text field on the field surface with a 8px radius. [`TextField::form`] is the board's
/// `.inp`: a 40px field on the surface colour with a 1px strong outline that becomes a 2px accent ring on focus.
///
/// Editing, selection, copy and paste and the macOS input method (Telex) come from GPUI Kit's input, which
/// also gives it the accessible text-field role; `label` is its accessible name. The owner keeps the
/// `InputState` entity and subscribes to its events (and re-renders on `Focus` and `Blur` for the form ring).
#[derive(IntoElement)]
pub struct TextField {
    id: ElementId,
    state: Entity<InputState>,
    label: SharedString,
    form: bool,
    invalid: bool,
}

impl TextField {
    pub fn new(
        id: impl Into<ElementId>,
        state: &Entity<InputState>,
        label: impl Into<SharedString>,
    ) -> Self {
        Self {
            id: id.into(),
            state: state.clone(),
            label: label.into(),
            form: false,
            invalid: false,
        }
    }

    /// The 40px form field of the Sign-In board.
    pub fn form(mut self) -> Self {
        self.form = true;
        self
    }

    /// Outlines the field in the danger colour (form fields only).
    pub fn invalid(mut self, invalid: bool) -> Self {
        self.invalid = invalid;
        self
    }
}

fn ring(color: gpui_kit::Hsla, width: f32) -> BoxShadow {
    BoxShadow {
        spread_radius: px(width),
        ..inset_line(color)
    }
}

impl RenderOnce for TextField {
    fn render(self, window: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        if self.form {
            let focused = self.state.read(cx).focus_handle(cx).is_focused(window);
            let outline = match (self.invalid, focused) {
                (true, true) => ring(t.danger(), 2.),
                (true, false) => ring(t.danger(), 1.),
                (false, true) => ring(t.accent(), 2.),
                (false, false) => ring(t.line_strong(), 1.),
            };
            return div()
                .id(self.id)
                .flex()
                .items_center()
                .h(px(40.))
                // The input keeps 8px of its own padding; with it the text sits 12px in, as the board draws.
                .px(px(4.))
                .rounded(px(8.))
                .bg(t.surface())
                .text_size(px(14.))
                .shadow(vec![outline])
                .child(
                    Input::new(&self.state)
                        .aria_label(self.label)
                        .appearance(false)
                        .bordered(false)
                        .focus_bordered(false),
                )
                .test_support()
                .into_any_element();
        }
        div()
            .id(self.id)
            .flex()
            .items_center()
            .h(px(32.))
            .rounded(px(8.))
            .bg(t.field())
            .text_size(px(13.))
            .child(
                Input::new(&self.state)
                    .aria_label(self.label)
                    .appearance(false)
                    .bordered(false)
                    .focus_bordered(true),
            )
            .test_support()
            .into_any_element()
    }
}
