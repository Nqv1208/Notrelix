//! Icons are board SVGs (stroke 1.8, 24 grid) tinted with the text colour. Decorative icons are not allowed: use
//! one only where it carries a function (an action, a state or a navigation target).
use gpui_kit::{Hsla, Styled, Svg, px, svg};

/// An icon by file name without the extension, for example `"search"`.
pub fn icon(name: &str, size: f32, color: Hsla) -> Svg {
    svg()
        .path(format!("icons/{name}.svg"))
        .size(px(size))
        .flex_none()
        .text_color(color)
}
