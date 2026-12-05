use crate::Theme;
use gpui_kit::{
    App, ElementId, InteractiveElement, IntoElement, RenderOnce, Styled, Window, div, px,
};

/// A placeholder bar for content that is still loading: the hover tone, rounded, no motion (a shimmer would only
/// repaint the window while the app waits). It is hidden from assistive technology; the region that holds it
/// carries the "loading" status.
#[derive(IntoElement)]
pub struct Skeleton {
    id: ElementId,
    width: Option<f32>,
    height: f32,
    radius: f32,
}

impl Skeleton {
    pub fn new(id: impl Into<ElementId>, height: f32) -> Self {
        Self {
            id: id.into(),
            width: None,
            height,
            radius: 6.,
        }
    }
    /// Fixed width; without it the bar fills its row.
    pub fn width(mut self, width: f32) -> Self {
        self.width = Some(width);
        self
    }
    pub fn radius(mut self, radius: f32) -> Self {
        self.radius = radius;
        self
    }
}

impl RenderOnce for Skeleton {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let bar = div()
            .id(self.id)
            .h(px(self.height))
            .rounded(px(self.radius))
            .bg(t.hover())
            .flex_none();
        match self.width {
            Some(w) => bar.w(px(w)),
            None => bar.w_full(),
        }
    }
}
