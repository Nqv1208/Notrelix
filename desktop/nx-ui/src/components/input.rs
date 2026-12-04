use crate::Theme;
use gpui_kit::{
    App, ElementId, Entity, InteractiveElement, IntoElement, ParentElement, RenderOnce,
    SharedString, Styled, Window,
    base::TestSupportExt,
    component::input::{Input, InputState},
    div, px,
};

/// Board `.srch` / form field: a 32px text field on the field surface with a 8px radius.
///
/// Editing, selection, copy and paste and the macOS input method (Telex) come from GPUI Kit's input, which
/// also gives it the accessible text-field role; `label` is its accessible name. The owner keeps the
/// `InputState` entity and subscribes to its events.
#[derive(IntoElement)]
pub struct TextField {
    id: ElementId,
    state: Entity<InputState>,
    label: SharedString,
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
        }
    }
}

impl RenderOnce for TextField {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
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
    }
}
