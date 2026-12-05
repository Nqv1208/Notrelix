//! Remembers the main window's position and size between launches. The file is small JSON in the app's support
//! directory; it is written atomically and a missing or corrupt file just means "use the default".
use serde::{Deserialize, Serialize};
use std::{
    fs, io,
    path::{Path, PathBuf},
};

pub const MIN_WIDTH: f32 = 960.;
pub const MIN_HEIGHT: f32 = 600.;
const FILE: &str = "window.json";
/// Space kept between the window and the edge of the display when a size is shrunk to fit.
const MARGIN: f32 = 16.;

/// The two things the one window shows. Each has its own size: Sign-In is the Sign-In board's 960x640, the shell
/// is the Main board's 1440x900.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize, Deserialize, Default)]
#[serde(rename_all = "kebab-case")]
pub enum Mode {
    #[default]
    SignIn,
    Shell,
}

impl Mode {
    /// The size a mode opens at before the person has resized it.
    pub fn default_size(self) -> (f32, f32) {
        match self {
            Self::SignIn => (960., 640.),
            Self::Shell => (1440., 900.),
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Serialize, Deserialize)]
pub struct WindowState {
    pub x: f32,
    pub y: f32,
    pub width: f32,
    pub height: f32,
    pub maximized: bool,
}

/// Everything remembered about the window: where it was last and how big each mode was.
#[derive(Clone, Copy, Debug, Default, PartialEq, Serialize, Deserialize)]
pub struct Saved {
    /// The mode showing when the app quit: the window opens in it, before the session is known.
    #[serde(default)]
    pub last: Mode,
    #[serde(default)]
    pub sign_in: Option<WindowState>,
    #[serde(default)]
    pub shell: Option<WindowState>,
}

impl Saved {
    pub fn get(&self, mode: Mode) -> Option<WindowState> {
        match mode {
            Mode::SignIn => self.sign_in,
            Mode::Shell => self.shell,
        }
    }

    pub fn set(&mut self, mode: Mode, state: WindowState) {
        self.last = mode;
        match mode {
            Mode::SignIn => self.sign_in = Some(state),
            Mode::Shell => self.shell = Some(state),
        }
    }
}

/// A screen rectangle, logical pixels.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Display {
    pub x: f32,
    pub y: f32,
    pub width: f32,
    pub height: f32,
}

impl Display {
    fn contains(&self, px: f32, py: f32) -> bool {
        px >= self.x && px < self.x + self.width && py >= self.y && py < self.y + self.height
    }
}

/// `~/Library/Application Support/me.notrelix.desktop`.
pub fn support_dir() -> Option<PathBuf> {
    let home = std::env::var_os("HOME")?;
    Some(PathBuf::from(home).join("Library/Application Support/me.notrelix.desktop"))
}

/// What the file holds. A file from before the shell existed holds one bare window state: that was the Sign-In
/// window, so it is read as that.
pub fn load(dir: &Path) -> Saved {
    let Ok(bytes) = fs::read(dir.join(FILE)) else {
        return Saved::default();
    };
    serde_json::from_slice::<Saved>(&bytes)
        .ok()
        .filter(|saved| saved.sign_in.is_some() || saved.shell.is_some())
        .or_else(|| {
            serde_json::from_slice::<WindowState>(&bytes)
                .ok()
                .map(|state| Saved {
                    sign_in: Some(state),
                    ..Saved::default()
                })
        })
        .unwrap_or_default()
}

pub fn save(dir: &Path, saved: &Saved) -> io::Result<()> {
    fs::create_dir_all(dir)?;
    let tmp = dir.join(format!("{FILE}.tmp"));
    fs::write(
        &tmp,
        serde_json::to_vec_pretty(saved).map_err(io::Error::other)?,
    )?;
    fs::rename(tmp, dir.join(FILE))
}

/// Keeps a restored window usable: at least the minimum size, and its title bar on a connected display (a
/// laptop unplugged from its monitor would otherwise restore the window off screen). Returns `None` when no
/// display contains the top-left corner, so the caller falls back to a centred default.
pub fn fit(state: WindowState, displays: &[Display]) -> Option<WindowState> {
    let sane = [state.x, state.y, state.width, state.height]
        .iter()
        .all(|v| v.is_finite());
    if !sane
        || !displays
            .iter()
            .any(|d| d.contains(state.x + 24., state.y + 12.))
    {
        return None;
    }
    Some(WindowState {
        width: state.width.max(MIN_WIDTH),
        height: state.height.max(MIN_HEIGHT),
        ..state
    })
}

/// The size `mode` takes when the window changes into it. The window cannot be moved, only resized from its
/// top-left corner, so the size is the remembered one (else the mode's default) shrunk until the window ends on
/// its display, but never below the minimum.
pub fn size_for(
    mode: Mode,
    remembered: Option<WindowState>,
    origin: (f32, f32),
    displays: &[Display],
) -> (f32, f32) {
    let (mut width, mut height) = remembered.map_or(mode.default_size(), |s| (s.width, s.height));
    if let Some(d) = displays.iter().find(|d| d.contains(origin.0, origin.1)) {
        width = width.min(d.x + d.width - origin.0 - MARGIN);
        height = height.min(d.y + d.height - origin.1 - MARGIN);
    }
    (width.max(MIN_WIDTH), height.max(MIN_HEIGHT))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn dir(name: &str) -> PathBuf {
        let dir =
            std::env::temp_dir().join(format!("nx-window-state-{name}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        dir
    }

    const SCREEN: Display = Display {
        x: 0.,
        y: 0.,
        width: 1728.,
        height: 1117.,
    };
    const STATE: WindowState = WindowState {
        x: 120.,
        y: 80.,
        width: 1440.,
        height: 900.,
        maximized: false,
    };

    #[test]
    fn saved_state_is_read_back_per_mode() {
        let dir = dir("roundtrip");
        let mut saved = Saved::default();
        saved.set(
            Mode::SignIn,
            WindowState {
                width: 960.,
                height: 640.,
                ..STATE
            },
        );
        saved.set(Mode::Shell, STATE);
        save(&dir, &saved).expect("save");
        let loaded = load(&dir);
        assert_eq!(loaded, saved);
        assert_eq!(loaded.last, Mode::Shell);
        assert_eq!(loaded.get(Mode::Shell), Some(STATE));
        assert_eq!(loaded.get(Mode::SignIn).map(|s| s.width), Some(960.));
    }

    #[test]
    fn a_file_from_before_the_shell_is_the_sign_in_window() {
        let dir = dir("legacy");
        fs::create_dir_all(&dir).expect("mkdir");
        fs::write(dir.join(FILE), serde_json::to_vec(&STATE).expect("json")).expect("write");
        let loaded = load(&dir);
        assert_eq!(loaded.get(Mode::SignIn), Some(STATE));
        assert_eq!(loaded.get(Mode::Shell), None);
        assert_eq!(loaded.last, Mode::SignIn);
    }

    #[test]
    fn missing_or_corrupt_file_means_default() {
        let dir = dir("corrupt");
        assert_eq!(load(&dir), Saved::default());
        fs::create_dir_all(&dir).expect("mkdir");
        fs::write(dir.join(FILE), b"{ not json").expect("write");
        assert_eq!(load(&dir), Saved::default());
    }

    #[test]
    fn a_window_on_a_disconnected_display_is_not_restored() {
        let off = WindowState { x: 3000., ..STATE };
        assert_eq!(fit(off, &[SCREEN]), None);
        assert_eq!(fit(STATE, &[SCREEN]), Some(STATE));
    }

    #[test]
    fn a_tiny_or_broken_window_is_made_usable() {
        let tiny = WindowState {
            width: 200.,
            height: 100.,
            ..STATE
        };
        let fitted = fit(tiny, &[SCREEN]).expect("on screen");
        assert_eq!((fitted.width, fitted.height), (MIN_WIDTH, MIN_HEIGHT));
        assert_eq!(
            fit(
                WindowState {
                    x: f32::NAN,
                    ..STATE
                },
                &[SCREEN]
            ),
            None
        );
    }

    #[test]
    fn each_mode_opens_at_its_boards_size() {
        assert_eq!(Mode::SignIn.default_size(), (960., 640.));
        assert_eq!(Mode::Shell.default_size(), (1440., 900.));
        assert_eq!(
            size_for(Mode::Shell, None, (0., 0.), &[SCREEN]),
            (1440., 900.)
        );
    }

    #[test]
    fn the_remembered_size_wins_over_the_default() {
        let mine = WindowState {
            width: 1200.,
            height: 800.,
            ..STATE
        };
        assert_eq!(
            size_for(Mode::Shell, Some(mine), (0., 0.), &[SCREEN]),
            (1200., 800.)
        );
    }

    #[test]
    fn a_size_that_would_leave_the_display_is_shrunk_to_fit_but_not_below_the_minimum() {
        // A laptop display, the Sign-In window centred on it, then the shell asks for 1440x900.
        let laptop = Display {
            x: 0.,
            y: 0.,
            width: 1512.,
            height: 982.,
        };
        assert_eq!(
            size_for(Mode::Shell, None, (276., 171.), &[laptop]),
            (1220., 795.)
        );
        assert_eq!(
            size_for(Mode::Shell, None, (1400., 900.), &[laptop]),
            (MIN_WIDTH, MIN_HEIGHT)
        );
    }
}
