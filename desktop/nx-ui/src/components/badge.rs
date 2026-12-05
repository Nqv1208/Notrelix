use crate::Theme;
use gpui_kit::{
    App, ElementId, FontWeight, InteractiveElement, IntoElement, ParentElement, RenderOnce, Role,
    SharedString, StatefulInteractiveElement, Styled, Window, base::TestSupportExt, div,
    prelude::FluentBuilder, px,
};

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum BadgeTone {
    /// Unread or overdue count, red.
    Danger,
    Neutral,
    Accent,
}

/// Board `.bd`: a 20px count pill. `label` is what a screen reader says, for example "15 chưa đọc".
#[derive(IntoElement)]
pub struct Badge {
    id: ElementId,
    text: SharedString,
    label: SharedString,
    tone: BadgeTone,
    /// A 2px ring in the colour of what the badge sits on: it cuts the badge out of a tile it overlaps.
    ring: Option<gpui_kit::Hsla>,
}

impl Badge {
    pub fn new(
        id: impl Into<ElementId>,
        text: impl Into<SharedString>,
        label: impl Into<SharedString>,
    ) -> Self {
        Self {
            id: id.into(),
            text: text.into(),
            label: label.into(),
            tone: BadgeTone::Danger,
            ring: None,
        }
    }
    pub fn tone(mut self, tone: BadgeTone) -> Self {
        self.tone = tone;
        self
    }
    pub fn ring(mut self, color: gpui_kit::Hsla) -> Self {
        self.ring = Some(color);
        self
    }
}

impl RenderOnce for Badge {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let (bg, fg) = match self.tone {
            BadgeTone::Danger => (t.danger(), t.surface()),
            BadgeTone::Neutral => (t.hover(), t.muted()),
            BadgeTone::Accent => (t.accent(), t.on_accent()),
        };
        let single = self.text.chars().count() <= 1;
        div()
            .id(self.id)
            .role(Role::Status)
            .aria_label(self.label)
            .flex()
            .items_center()
            .justify_center()
            .min_w(px(20.))
            .h(px(20.))
            .rounded(px(10.))
            .when(!single, |d| d.px(px(6.)))
            .when_some(self.ring, |d, ring| d.border_2().border_color(ring))
            .bg(bg)
            .text_color(fg)
            .text_size(px(11.))
            .line_height(px(16.))
            .font_weight(FontWeight::BOLD)
            .flex_none()
            .child(self.text)
            .test_support()
    }
}
