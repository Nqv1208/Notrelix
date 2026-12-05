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

    // The Main board's surfaces. Its light page is white with white cards, its dark page is the canvas with
    // raised cards, and its rail is a quiet tint of the sidebar instead of the product rail's navy.

    /// The page behind the content of a screen.
    pub fn page(&self) -> Hsla {
        hsla(if self.dark {
            self.c.background
        } else {
            self.c.surface_raised
        })
    }
    /// The workspace rail column.
    pub fn rail_bg(&self) -> Hsla {
        hsla(if self.dark {
            self.c.rail
        } else {
            self.c.state_hover_strong
        })
    }
    /// The sidebar column.
    pub fn sidebar_bg(&self) -> Hsla {
        hsla(if self.dark {
            self.c.sidebar
        } else {
            self.c.background
        })
    }
    /// The dot of a work status.
    pub fn status_dot(&self, bucket: StatusTone) -> Hsla {
        hsla(match bucket {
            StatusTone::Todo => self.c.work_status_todo,
            StatusTone::Doing => self.c.work_status_doing,
            StatusTone::Review => self.c.work_status_review,
            StatusTone::Done => self.c.work_status_done,
        })
    }
    /// Background and ink of a workspace tile (and of a person's avatar).
    pub fn mark(&self, tone: MarkTone) -> (Hsla, Hsla) {
        let c = self.c;
        let (bg, fg) = match tone {
            MarkTone::Accent => (c.primary, c.primary_foreground),
            MarkTone::Success => (c.success, c.success_foreground),
            MarkTone::Violet => (c.mark_violet, c.mark_violet_foreground),
            MarkTone::Coral => (c.mark_coral, c.mark_coral_foreground),
        };
        (hsla(bg), hsla(fg))
    }
    /// The warning banner's fill and ink.
    pub fn warning(&self) -> (Hsla, Hsla) {
        (hsla(self.c.warning_subtle), hsla(self.c.warning_text))
    }
}

/// The four tones of a work status.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StatusTone {
    Todo,
    Doing,
    Review,
    Done,
}

/// The solid colours a workspace tile takes. A tile keeps its tone for good: the app picks it from the workspace id.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum MarkTone {
    Accent,
    Success,
    Violet,
    Coral,
}

impl MarkTone {
    pub const ALL: [MarkTone; 4] = [Self::Accent, Self::Success, Self::Violet, Self::Coral];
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
