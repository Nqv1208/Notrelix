//! Shared components. Each one reads [`crate::Theme`], sets an accessibility role and label, and registers with
//! `test_support` so UI tests can find it by label or role.
mod avatar;
mod badge;
mod button;
mod card;
mod chip;
mod input;
mod list_row;
mod modal;
mod popover;
mod sidebar_item;
mod skeleton;

pub use avatar::{Avatar, AvatarTone};
pub use badge::{Badge, BadgeTone};
pub use button::{Button, ButtonVariant};
pub use card::Card;
pub use chip::Chip;
pub use input::TextField;
pub use list_row::ListRow;
pub use modal::{Dismiss, Modal};
pub use popover::PopoverShell;
pub use sidebar_item::SidebarItem;
pub use skeleton::Skeleton;

use gpui_kit::{App, ClickEvent, KeyBinding, Window};
use std::rc::Rc;

pub(crate) type ClickHandler = Rc<dyn Fn(&ClickEvent, &mut Window, &mut App)>;

/// Key bindings of the shared overlays: Esc dismisses a [`Modal`].
pub fn bind_keys(cx: &mut App) {
    cx.bind_keys([KeyBinding::new("escape", Dismiss, Some("NxOverlay"))]);
}

/// Keyboard focus ring: a 2px accent ring outside the element, drawn only for keyboard focus and without
/// changing layout.
pub(crate) fn focus_ring(ring: gpui_kit::Hsla) -> gpui_kit::BoxShadow {
    gpui_kit::BoxShadow {
        color: ring,
        offset: gpui_kit::point(gpui_kit::px(0.), gpui_kit::px(0.)),
        blur_radius: gpui_kit::px(0.),
        spread_radius: gpui_kit::px(2.),
        inset: false,
    }
}

/// 1px outline drawn inside the element, like the boards' `box-shadow: inset 0 0 0 1px`.
pub(crate) fn inset_line(color: gpui_kit::Hsla) -> gpui_kit::BoxShadow {
    gpui_kit::BoxShadow {
        color,
        offset: gpui_kit::point(gpui_kit::px(0.), gpui_kit::px(0.)),
        blur_radius: gpui_kit::px(0.),
        spread_radius: gpui_kit::px(1.),
        inset: true,
    }
}
