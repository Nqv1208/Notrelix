//! Light and dark appearance from the generated tokens, following the system setting.
use crate::tokens::{self, Colors};
use gpui_kit::{
    App, Global, Hsla, Window, WindowAppearance,
    component::{Theme as ComponentTheme, ThemeMode},
    rgba,
};
use std::borrow::Cow;

static LIGHT: Colors = tokens::LIGHT;
static DARK: Colors = tokens::DARK;

/// The active appearance. Components read it with [`Theme::of`].
#[derive(Clone, Copy)]
pub struct Theme {
    pub dark: bool,
    pub c: &'static Colors,
}

impl Global for Theme {}

/// 0xRRGGBBAA to a GPUI colour.
pub fn hsla(value: u32) -> Hsla {
    rgba(value).into()
}

impl Theme {
    pub fn new(dark: bool) -> Self {
        Self {
            dark,
            c: if dark { &DARK } else { &LIGHT },
        }
    }

    pub fn of(cx: &App) -> Self {
        *cx.global::<Theme>()
    }

    /// Window and panel surface.
    pub fn surface(&self) -> Hsla {
        hsla(self.c.surface_raised)
    }
    /// App canvas behind panels, and the sidebar column.
    pub fn canvas(&self) -> Hsla {
        hsla(self.c.background)
    }
    pub fn sidebar(&self) -> Hsla {
        hsla(self.c.sidebar)
    }
    pub fn line(&self) -> Hsla {
        hsla(self.c.line)
    }
    pub fn line_strong(&self) -> Hsla {
        hsla(self.c.line_strong)
    }
    pub fn text(&self) -> Hsla {
        hsla(self.c.foreground)
    }
    pub fn muted(&self) -> Hsla {
        hsla(self.c.muted_foreground)
    }
    pub fn accent(&self) -> Hsla {
        hsla(self.c.primary)
    }
    pub fn accent_ink(&self) -> Hsla {
        hsla(self.c.brand_ink)
    }
    pub fn on_accent(&self) -> Hsla {
        hsla(self.c.primary_foreground)
    }
    pub fn selected(&self) -> Hsla {
        hsla(self.c.state_selected)
    }
    pub fn hover(&self) -> Hsla {
        hsla(self.c.state_hover)
    }
    pub fn field(&self) -> Hsla {
        hsla(self.c.state_hover)
    }
    pub fn danger(&self) -> Hsla {
        hsla(self.c.danger_text)
    }
    pub fn scrim(&self) -> Hsla {
        hsla(self.c.modal_scrim)
    }
    pub fn ring(&self) -> Hsla {
        hsla(self.c.focus_ring)
    }
}

/// Bundled Be Vietnam Pro (400, 500, 600, 700) and IBM Plex Mono (400).
pub fn register_fonts(cx: &mut App) {
    let fonts: [&'static [u8]; 5] = [
        include_bytes!("../assets/fonts/BeVietnamPro-Regular.ttf"),
        include_bytes!("../assets/fonts/BeVietnamPro-Medium.ttf"),
        include_bytes!("../assets/fonts/BeVietnamPro-SemiBold.ttf"),
        include_bytes!("../assets/fonts/BeVietnamPro-Bold.ttf"),
        include_bytes!("../assets/fonts/IBMPlexMono-Regular.ttf"),
    ];
    if let Err(error) = cx
        .text_system()
        .add_fonts(fonts.map(Cow::Borrowed).to_vec())
    {
        eprintln!("nx-ui: bundled fonts could not be registered: {error}");
    }
}

fn is_dark(appearance: WindowAppearance) -> bool {
    matches!(
        appearance,
        WindowAppearance::Dark | WindowAppearance::VibrantDark
    )
}

/// Sets the global theme from the system appearance. The window then follows later changes with
/// [`follow_system`].
pub fn init(cx: &mut App) {
    let dark = is_dark(cx.window_appearance());
    set_dark(dark, cx);
}

/// Forces light or dark, for screenshots and for a future manual override.
pub fn set_dark(dark: bool, cx: &mut App) {
    cx.set_global(Theme::new(dark));
    let theme = Theme::of(cx);
    ComponentTheme::change(
        if dark {
            ThemeMode::Dark
        } else {
            ThemeMode::Light
        },
        None,
        cx,
    );
    ComponentTheme::update(cx, |t| {
        let c = theme.c;
        t.colors.background = hsla(c.surface_raised);
        t.colors.foreground = hsla(c.foreground);
        t.colors.border = hsla(c.line);
        t.colors.input = hsla(c.line_strong);
        t.colors.ring = hsla(c.focus_ring);
        t.colors.primary = hsla(c.primary);
        t.colors.primary_foreground = hsla(c.primary_foreground);
        t.colors.muted = hsla(c.state_hover);
        t.colors.muted_foreground = hsla(c.muted_foreground);
        t.colors.accent = hsla(c.state_hover);
        t.colors.accent_foreground = hsla(c.foreground);
        t.colors.popover = hsla(c.popover);
        t.colors.popover_foreground = hsla(c.popover_foreground);
        t.colors.danger = hsla(c.danger_text);
        t.colors.danger_foreground = hsla(c.danger_foreground);
        t.colors.selection = hsla(c.state_selected);
    });
}

/// Applies the window's appearance now and on every later change. Call from the window builder.
pub fn follow_system(window: &mut Window, cx: &mut App) {
    set_dark(is_dark(window.appearance()), cx);
    window
        .observe_window_appearance(|window, cx| set_dark(is_dark(window.appearance()), cx))
        .detach();
}
