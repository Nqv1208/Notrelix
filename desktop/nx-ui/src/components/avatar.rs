use crate::Theme;
use crate::theme::hsla;
use gpui_kit::{
    App, ElementId, FontWeight, InteractiveElement, IntoElement, ParentElement, RenderOnce, Role,
    SharedString, StatefulInteractiveElement, Styled, Window, base::TestSupportExt, div, px,
};

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum AvatarTone {
    Blue,
    Green,
    Rose,
    Amber,
    Teal,
    Violet,
    Neutral,
}

impl AvatarTone {
    pub const ALL: [AvatarTone; 6] = [
        Self::Blue,
        Self::Rose,
        Self::Green,
        Self::Amber,
        Self::Violet,
        Self::Teal,
    ];
}

/// Board `.av`: a circle with initials, 40% of its size. The person's name is the accessible name.
#[derive(IntoElement)]
pub struct Avatar {
    id: ElementId,
    name: SharedString,
    initials: SharedString,
    size: f32,
    tone: AvatarTone,
}

impl Avatar {
    pub fn new(
        id: impl Into<ElementId>,
        name: impl Into<SharedString>,
        initials: impl Into<SharedString>,
    ) -> Self {
        Self {
            id: id.into(),
            name: name.into(),
            initials: initials.into(),
            size: 28.,
            tone: AvatarTone::Blue,
        }
    }
    pub fn size(mut self, size: f32) -> Self {
        self.size = size;
        self
    }
    pub fn tone(mut self, tone: AvatarTone) -> Self {
        self.tone = tone;
        self
    }
}

impl RenderOnce for Avatar {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let c = t.c;
        let (bg, fg) = match self.tone {
            AvatarTone::Blue => (c.brand_subtle, c.brand_subtle_foreground),
            AvatarTone::Green => (c.success_subtle, c.success_subtle_foreground),
            AvatarTone::Rose => (c.danger_subtle, c.danger_subtle_foreground),
            AvatarTone::Amber => (c.warning_subtle, c.warning_subtle_foreground),
            AvatarTone::Teal => (c.info_subtle, c.info_subtle_foreground),
            AvatarTone::Violet => (c.label_test, c.label_test_foreground),
            AvatarTone::Neutral => (c.state_hover, c.muted_foreground),
        };
        div()
            .id(self.id)
            .role(Role::Image)
            .aria_label(self.name)
            .flex()
            .items_center()
            .justify_center()
            .size(px(self.size))
            .rounded_full()
            .bg(hsla(bg))
            .text_color(hsla(fg))
            .text_size(px((self.size * 0.4).max(10.)))
            .line_height(px(1.))
            .font_weight(FontWeight::SEMIBOLD)
            .flex_none()
            .child(self.initials)
            .test_support()
    }
}
