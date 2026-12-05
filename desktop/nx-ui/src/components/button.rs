use super::{ClickHandler, focus_ring, inset_line};
use crate::{Theme, icon};
use gpui_kit::{
    App, ClickEvent, ElementId, FontWeight, InteractiveElement, IntoElement, ParentElement,
    RenderOnce, Role, SharedString, StatefulInteractiveElement, Styled, Window,
    base::TestSupportExt, div, img, prelude::FluentBuilder, px,
};
use std::rc::Rc;

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum ButtonVariant {
    Primary,
    Secondary,
    Ghost,
    Danger,
}

/// Board `.btn`: 32px high (28px small), 8px radius, 13px semibold. The label is also the accessible name.
#[derive(IntoElement)]
pub struct Button {
    id: ElementId,
    label: SharedString,
    variant: ButtonVariant,
    small: bool,
    /// Form button: 42px high, 14px label (Sign-In).
    large: bool,
    full_width: bool,
    disabled: bool,
    leading_icon: Option<&'static str>,
    /// A coloured brand mark (a picture, never tinted), for the sign-in providers.
    brand_icon: Option<&'static str>,
    /// Provider button of the Sign-In board: 500 weight, 18px mark, 10px between mark and label.
    social: bool,
    /// A ghost button whose text is the accent ink ("Đánh dấu tất cả đã đọc", "Mở công việc").
    accent_text: bool,
    on_click: Option<ClickHandler>,
}

impl Button {
    pub fn new(id: impl Into<ElementId>, label: impl Into<SharedString>) -> Self {
        Self {
            id: id.into(),
            label: label.into(),
            variant: ButtonVariant::Secondary,
            small: false,
            large: false,
            full_width: false,
            disabled: false,
            leading_icon: None,
            brand_icon: None,
            social: false,
            accent_text: false,
            on_click: None,
        }
    }
    pub fn variant(mut self, variant: ButtonVariant) -> Self {
        self.variant = variant;
        self
    }
    pub fn primary(self) -> Self {
        self.variant(ButtonVariant::Primary)
    }
    pub fn ghost(self) -> Self {
        self.variant(ButtonVariant::Ghost)
    }
    pub fn danger(self) -> Self {
        self.variant(ButtonVariant::Danger)
    }
    pub fn small(mut self) -> Self {
        self.small = true;
        self
    }
    pub fn large(mut self) -> Self {
        self.large = true;
        self
    }
    pub fn full_width(mut self) -> Self {
        self.full_width = true;
        self
    }
    pub fn disabled(mut self, disabled: bool) -> Self {
        self.disabled = disabled;
        self
    }
    /// Only for an icon that names the action; never decorative.
    pub fn icon(mut self, name: &'static str) -> Self {
        self.leading_icon = Some(name);
        self
    }
    /// A coloured brand mark by asset path, for a provider button.
    pub fn brand_icon(mut self, path: &'static str) -> Self {
        self.brand_icon = Some(path);
        self.social = true;
        self
    }
    /// The Sign-In board's provider button style (see [`Button::brand_icon`]).
    pub fn social(mut self) -> Self {
        self.social = true;
        self
    }
    pub fn accent_text(mut self) -> Self {
        self.accent_text = true;
        self
    }
    pub fn on_click(mut self, f: impl Fn(&ClickEvent, &mut Window, &mut App) + 'static) -> Self {
        self.on_click = Some(Rc::new(f));
        self
    }
}

impl RenderOnce for Button {
    fn render(self, _: &mut Window, cx: &mut App) -> impl IntoElement {
        let t = Theme::of(cx);
        let (bg, fg, hover_bg) = match self.variant {
            ButtonVariant::Primary => (Some(t.accent()), t.on_accent(), Some(t.accent_ink())),
            ButtonVariant::Secondary => (Some(t.surface()), t.text(), Some(t.hover())),
            ButtonVariant::Ghost if self.accent_text => (None, t.accent_ink(), Some(t.hover())),
            ButtonVariant::Ghost => (None, t.muted(), Some(t.hover())),
            ButtonVariant::Danger => (Some(t.danger()), t.surface(), None),
        };
        let handler = self.on_click.filter(|_| !self.disabled);
        div()
            .id(self.id)
            .role(Role::Button)
            .aria_label(self.label.clone())
            .flex()
            .items_center()
            .justify_center()
            .gap(px(if self.social { 10. } else { 6. }))
            .h(px(if self.large {
                42.
            } else if self.small {
                28.
            } else {
                32.
            }))
            .px(px(if self.small { 10. } else { 12. }))
            .rounded(px(8.))
            .text_size(px(if self.large {
                14.
            } else if self.small {
                12.5
            } else {
                13.
            }))
            .when(self.full_width, |d| d.w_full())
            .font_weight(if self.social {
                FontWeight::MEDIUM
            } else {
                FontWeight::SEMIBOLD
            })
            .whitespace_nowrap()
            .flex_none()
            .text_color(fg)
            .when_some(bg, |d, bg| d.bg(bg))
            .when(self.variant == ButtonVariant::Secondary, |d| {
                d.shadow(vec![inset_line(t.line_strong())])
            })
            .when(self.disabled, |d| d.opacity(0.5))
            .when(!self.disabled, |d| {
                d.cursor_pointer()
                    .tab_index(0)
                    .when_some(hover_bg, |d, h| d.hover(move |s| s.bg(h)))
                    .focus_visible(move |s| s.shadow(vec![focus_ring(t.ring())]))
            })
            .when_some(self.leading_icon, |d, name| {
                d.child(icon(name, if self.social { 18. } else { 15. }, fg))
            })
            .when_some(self.brand_icon, |d, path| {
                d.child(img(path).size(px(18.)).flex_none())
            })
            .child(self.label)
            .when_some(handler, |d, h| {
                d.on_click(move |ev, window, cx| h(ev, window, cx))
            })
            .test_support()
    }
}
