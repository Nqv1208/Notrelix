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

#[derive(Clone, Copy, Debug, PartialEq, Serialize, Deserialize)]
pub struct WindowState {
    pub x: f32,
    pub y: f32,
    pub width: f32,
    pub height: f32,
    pub maximized: bool,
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

pub fn load(dir: &Path) -> Option<WindowState> {
    let bytes = fs::read(dir.join(FILE)).ok()?;
    serde_json::from_slice(&bytes).ok()
}

pub fn save(dir: &Path, state: &WindowState) -> io::Result<()> {
    fs::create_dir_all(dir)?;
    let tmp = dir.join(format!("{FILE}.tmp"));
    fs::write(
        &tmp,
        serde_json::to_vec_pretty(state).map_err(io::Error::other)?,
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
    fn saved_state_is_read_back() {
        let dir = dir("roundtrip");
        save(&dir, &STATE).expect("save");
        assert_eq!(load(&dir), Some(STATE));
    }

    #[test]
    fn missing_or_corrupt_file_means_default() {
        let dir = dir("corrupt");
        assert_eq!(load(&dir), None);
        fs::create_dir_all(&dir).expect("mkdir");
        fs::write(dir.join(FILE), b"{ not json").expect("write");
        assert_eq!(load(&dir), None);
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
}
