//! Keyboard shortcuts: the chord type, the app's fixed shortcuts, the two system-wide ones a person may rebind, how a
//! rebinding is checked for conflicts, and how the choice is kept in a file under the app support directory.
use crate::copy;
use gpui_kit::Keystroke;
use serde::{Deserialize, Serialize};
use std::path::{Path, PathBuf};

/// A key with its modifiers. `key` is the key's own name, lower case: `n`, `1`, `,`, `space`, `f5`.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Chord {
    pub ctrl: bool,
    pub alt: bool,
    pub shift: bool,
    pub cmd: bool,
    pub key: String,
}

impl Chord {
    pub fn new(mods: &str, key: &str) -> Self {
        Self {
            ctrl: mods.contains('c'),
            alt: mods.contains('a'),
            shift: mods.contains('s'),
            cmd: mods.contains('m'),
            key: key.to_owned(),
        }
    }

    /// Reads `ctrl+alt+n` (the stored form), or `cmd-shift-n` (GPUI's own).
    pub fn parse(text: &str) -> Option<Self> {
        let mut chord = Self::new("", "");
        let parts: Vec<&str> = text.split(['+', '-']).filter(|p| !p.is_empty()).collect();
        // A literal "-" key ends the text ("cmd+-"): split dropped it, so it is restored here.
        let ends_with_dash = text.ends_with("--") || text.ends_with("+-");
        for part in &parts {
            match part.to_ascii_lowercase().as_str() {
                "ctrl" | "control" => chord.ctrl = true,
                "alt" | "option" => chord.alt = true,
                "shift" => chord.shift = true,
                "cmd" | "super" | "meta" | "command" => chord.cmd = true,
                key => chord.key = key.to_owned(),
            }
        }
        if ends_with_dash {
            chord.key = "-".into();
        }
        (!chord.key.is_empty()).then_some(chord)
    }

    /// The stored form, in the notation the system-wide shortcut crate reads: `ctrl+alt+n`.
    pub fn to_text(&self) -> String {
        self.joined('+', "cmd")
    }

    /// GPUI's key binding notation: `ctrl-alt-n`.
    pub fn to_gpui(&self) -> String {
        self.joined('-', "cmd")
    }

    fn joined(&self, sep: char, cmd: &str) -> String {
        let mut parts: Vec<&str> = Vec::new();
        if self.ctrl {
            parts.push("ctrl");
        }
        if self.alt {
            parts.push("alt");
        }
        if self.shift {
            parts.push("shift");
        }
        if self.cmd {
            parts.push(cmd);
        }
        parts.push(&self.key);
        parts.join(&sep.to_string())
    }

    /// How macOS writes it: `⌃⌥N`, modifiers in the order ⌃ ⌥ ⇧ ⌘.
    pub fn glyphs(&self) -> String {
        let mut out = String::new();
        for (on, glyph) in [
            (self.ctrl, '⌃'),
            (self.alt, '⌥'),
            (self.shift, '⇧'),
            (self.cmd, '⌘'),
        ] {
            if on {
                out.push(glyph);
            }
        }
        out.push_str(&match self.key.as_str() {
            "space" => "Space".to_owned(),
            "enter" => "↩".to_owned(),
            "escape" => "⎋".to_owned(),
            "tab" => "⇥".to_owned(),
            "backspace" => "⌫".to_owned(),
            key => key.to_uppercase(),
        });
        out
    }

    /// The chord a key press makes; `None` for a modifier pressed alone.
    pub fn from_keystroke(keystroke: &Keystroke) -> Option<Self> {
        if keystroke.is_modifier_key() || keystroke.key.is_empty() {
            return None;
        }
        Some(Self {
            ctrl: keystroke.modifiers.control,
            alt: keystroke.modifiers.alt,
            shift: keystroke.modifiers.shift,
            cmd: keystroke.modifiers.platform,
            key: keystroke.key.to_lowercase(),
        })
    }
}

// ─── What the app binds itself ──────────────────────────────────────────────────────────────────────────────

/// The shortcuts the app and its menus own (`⌘K`, `⌘N`, …). They are what a system-wide shortcut may not collide with
/// and what the Shortcuts pane lists under "Trong ứng dụng".
pub fn app_shortcuts() -> Vec<(&'static str, Chord)> {
    let mut list = vec![
        (copy::SC_OPEN_PALETTE, Chord::new("m", "k")),
        (copy::SC_NEW_ITEM, Chord::new("m", "n")),
        (copy::SC_NEW_WINDOW, Chord::new("sm", "n")),
        (copy::SC_NEW_BOARD, Chord::new("sm", "b")),
        (copy::SC_GO_INBOX, Chord::new("am", "i")),
        (copy::MENU_PREFERENCES, Chord::new("m", ",")),
        (copy::MENU_CLOSE_WINDOW, Chord::new("m", "w")),
        (copy::MENU_QUIT, Chord::new("m", "q")),
        (copy::MENU_HIDE, Chord::new("m", "h")),
        (copy::MENU_MINIMIZE, Chord::new("m", "m")),
        (copy::SC_ALL_WORKSPACES, Chord::new("m", "0")),
    ];
    for n in 1..=9 {
        list.push((copy::SC_SWITCH_WORKSPACE, Chord::new("m", &n.to_string())));
    }
    list
}

/// Combinations macOS keeps for itself.
const SYSTEM: [(&str, &str, &str); 8] = [
    ("m", "space", "Spotlight"),
    ("m", "tab", "Chuyển ứng dụng"),
    ("c", "space", "Nguồn nhập liệu"),
    ("am", "escape", "Buộc thoát"),
    ("cm", "q", "Khoá màn hình"),
    ("sm", "3", "Chụp màn hình"),
    ("sm", "4", "Chụp màn hình"),
    ("sm", "5", "Chụp màn hình"),
];

// ─── The system-wide shortcuts ──────────────────────────────────────────────────────────────────────────────

/// The shortcuts a person may rebind: they work from any app.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Slot {
    QuickAdd,
    OpenApp,
}

impl Slot {
    pub const ALL: [Slot; 2] = [Self::QuickAdd, Self::OpenApp];

    pub fn label(self) -> &'static str {
        match self {
            Self::QuickAdd => copy::SC_QUICK_ADD,
            Self::OpenApp => copy::SC_OPEN_APP,
        }
    }

    pub fn index(self) -> usize {
        self as usize
    }

    pub fn default_chord(self) -> Chord {
        match self {
            Self::QuickAdd => Chord::new("ca", "n"),
            Self::OpenApp => Chord::new("ca", "o"),
        }
    }
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Bindings {
    pub quick_add: Chord,
    pub open_app: Chord,
}

impl Default for Bindings {
    fn default() -> Self {
        Self {
            quick_add: Slot::QuickAdd.default_chord(),
            open_app: Slot::OpenApp.default_chord(),
        }
    }
}

impl Bindings {
    pub fn get(&self, slot: Slot) -> &Chord {
        match slot {
            Slot::QuickAdd => &self.quick_add,
            Slot::OpenApp => &self.open_app,
        }
    }

    pub fn set(&mut self, slot: Slot, chord: Chord) {
        match slot {
            Slot::QuickAdd => self.quick_add = chord,
            Slot::OpenApp => self.open_app = chord,
        }
    }
}

/// Why a chord cannot be the shortcut of a slot.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Conflict {
    /// A system-wide shortcut needs ⌃, ⌥ or ⌘ (⇧ alone would catch ordinary typing).
    NeedsModifier,
    /// The other system-wide shortcut, or one of the app's own: its name.
    Taken(&'static str),
    /// macOS keeps it: what it is for.
    System(&'static str),
    /// The system-wide shortcut crate has no such key.
    Unsupported,
}

impl Conflict {
    pub fn line(&self) -> String {
        match self {
            Self::NeedsModifier => copy::SC_NEEDS_MODIFIER.to_owned(),
            Self::Taken(name) => copy::fill(copy::SC_TAKEN, &[("name", name)]),
            Self::System(name) => copy::fill(copy::SC_SYSTEM, &[("name", name)]),
            Self::Unsupported => copy::SC_UNSUPPORTED.to_owned(),
        }
    }
}

/// Checks `chord` as the shortcut of `slot`, against the other slot, the app's own shortcuts and macOS's.
pub fn check(chord: &Chord, slot: Slot, bindings: &Bindings) -> Result<(), Conflict> {
    if !(chord.ctrl || chord.alt || chord.cmd) {
        return Err(Conflict::NeedsModifier);
    }
    if nx_native::hotkey::parse_chord(&chord.to_text()).is_none() {
        return Err(Conflict::Unsupported);
    }
    for other in Slot::ALL {
        if other != slot && bindings.get(other) == chord {
            return Err(Conflict::Taken(other.label()));
        }
    }
    if let Some((name, _)) = app_shortcuts().into_iter().find(|(_, c)| c == chord) {
        return Err(Conflict::Taken(name));
    }
    for (mods, key, name) in SYSTEM {
        if Chord::new(mods, key) == *chord {
            return Err(Conflict::System(name));
        }
    }
    Ok(())
}

// ─── Keeping the choice ─────────────────────────────────────────────────────────────────────────────────────

#[derive(Serialize, Deserialize, Default)]
struct File {
    #[serde(default)]
    quick_add: Option<String>,
    #[serde(default)]
    open_app: Option<String>,
}

const FILE_NAME: &str = "shortcuts.json";

pub fn path(dir: &Path) -> PathBuf {
    dir.join(FILE_NAME)
}

/// The saved bindings. A missing file, or text that is not a valid chord, is the default: nothing here can stop the
/// app from starting.
pub fn load(dir: &Path) -> Bindings {
    let file: File = std::fs::read_to_string(path(dir))
        .ok()
        .and_then(|text| serde_json::from_str(&text).ok())
        .unwrap_or_default();
    let mut bindings = Bindings::default();
    for (slot, text) in [
        (Slot::QuickAdd, file.quick_add),
        (Slot::OpenApp, file.open_app),
    ] {
        if let Some(chord) = text.as_deref().and_then(Chord::parse) {
            // A saved chord that would now conflict (the app grew a shortcut) is dropped, not trusted.
            if check(&chord, slot, &bindings).is_ok() {
                bindings.set(slot, chord);
            }
        }
    }
    bindings
}

/// Writes the bindings. Blocking: callers run it off the UI thread.
pub fn save(dir: &Path, bindings: &Bindings) -> std::io::Result<()> {
    std::fs::create_dir_all(dir)?;
    let file = File {
        quick_add: Some(bindings.quick_add.to_text()),
        open_app: Some(bindings.open_app.to_text()),
    };
    let text = serde_json::to_string_pretty(&file).map_err(std::io::Error::other)?;
    // Write beside, then rename: a crash leaves the old file, never half of a new one.
    let temp = dir.join(format!("{FILE_NAME}.tmp"));
    std::fs::write(&temp, text)?;
    std::fs::rename(temp, path(dir))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn temp(name: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("nx-shortcuts-{name}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        dir
    }

    #[test]
    fn chords_read_and_write_in_both_notations() {
        let chord = Chord::parse("ctrl+alt+n").expect("chord");
        assert_eq!(chord, Chord::new("ca", "n"));
        assert_eq!(chord.to_text(), "ctrl+alt+n");
        assert_eq!(chord.to_gpui(), "ctrl-alt-n");
        assert_eq!(chord.glyphs(), "⌃⌥N");
        assert_eq!(Chord::parse("cmd-shift-n"), Some(Chord::new("sm", "n")));
        assert_eq!(Chord::new("sm", "n").glyphs(), "⇧⌘N");
        assert_eq!(Chord::new("am", "i").glyphs(), "⌥⌘I");
        assert_eq!(Chord::new("m", ",").glyphs(), "⌘,");
        assert_eq!(Chord::new("c", "space").glyphs(), "⌃Space");
        assert_eq!(Chord::parse("cmd+-"), Some(Chord::new("m", "-")));
        assert!(
            Chord::parse("ctrl+alt").is_none(),
            "modifiers alone are not a chord"
        );
        assert!(Chord::parse("").is_none());
    }

    #[test]
    fn a_pressed_key_makes_a_chord_and_a_modifier_alone_does_not() {
        fn press(text: &'static str) -> Option<Keystroke> {
            Some(Keystroke::parse(text).expect("a keystroke"))
        }
        assert_eq!(
            press("ctrl-alt-n").and_then(|k| Chord::from_keystroke(&k)),
            Some(Chord::new("ca", "n"))
        );
        assert_eq!(
            press("cmd-shift-4").and_then(|k| Chord::from_keystroke(&k)),
            Some(Chord::new("sm", "4"))
        );
        assert_eq!(press("shift").and_then(|k| Chord::from_keystroke(&k)), None);
    }

    #[test]
    fn a_chord_that_collides_is_refused_with_the_reason() {
        let bindings = Bindings::default();
        // The board's defaults are free for their own slots.
        assert_eq!(
            check(&Chord::new("ca", "n"), Slot::QuickAdd, &bindings),
            Ok(())
        );
        assert_eq!(
            check(&Chord::new("cs", "j"), Slot::QuickAdd, &bindings),
            Ok(())
        );
        // A letter alone or with ⇧ only would catch ordinary typing.
        assert_eq!(
            check(&Chord::new("", "n"), Slot::QuickAdd, &bindings),
            Err(Conflict::NeedsModifier)
        );
        assert_eq!(
            check(&Chord::new("s", "n"), Slot::QuickAdd, &bindings),
            Err(Conflict::NeedsModifier)
        );
        // The other system-wide shortcut.
        assert_eq!(
            check(&Chord::new("ca", "o"), Slot::QuickAdd, &bindings),
            Err(Conflict::Taken(copy::SC_OPEN_APP))
        );
        // The app's own shortcuts.
        assert_eq!(
            check(&Chord::new("m", "k"), Slot::OpenApp, &bindings),
            Err(Conflict::Taken(copy::SC_OPEN_PALETTE))
        );
        assert_eq!(
            check(&Chord::new("sm", "n"), Slot::OpenApp, &bindings),
            Err(Conflict::Taken(copy::SC_NEW_WINDOW))
        );
        assert_eq!(
            check(&Chord::new("m", "5"), Slot::OpenApp, &bindings),
            Err(Conflict::Taken(copy::SC_SWITCH_WORKSPACE))
        );
        // macOS's.
        assert_eq!(
            check(&Chord::new("m", "space"), Slot::OpenApp, &bindings),
            Err(Conflict::System("Spotlight"))
        );
        // A key the system-wide crate does not know.
        assert_eq!(
            check(&Chord::new("ca", "~~"), Slot::OpenApp, &bindings),
            Err(Conflict::Unsupported)
        );
        // The chord a slot already has is not a conflict with itself.
        assert_eq!(
            check(&Chord::new("ca", "n"), Slot::QuickAdd, &bindings),
            Ok(())
        );
        assert!(
            Conflict::Taken("Mở bảng lệnh")
                .line()
                .contains("Mở bảng lệnh")
        );
    }

    #[test]
    fn bindings_survive_a_save_and_a_load() {
        let dir = temp("roundtrip");
        assert_eq!(load(&dir), Bindings::default(), "no file is the default");
        let mut bindings = Bindings::default();
        bindings.set(Slot::QuickAdd, Chord::new("cs", "j"));
        bindings.set(Slot::OpenApp, Chord::new("am", "j"));
        save(&dir, &bindings).expect("save");
        assert_eq!(load(&dir), bindings);
        // The file is plain text a person could read.
        let text = std::fs::read_to_string(path(&dir)).expect("file");
        assert!(text.contains("ctrl+shift+j"), "{text}");
        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn a_damaged_or_conflicting_file_falls_back_to_the_defaults() {
        let dir = temp("damaged");
        std::fs::create_dir_all(&dir).expect("dir");
        std::fs::write(path(&dir), "not json at all").expect("write");
        assert_eq!(load(&dir), Bindings::default());
        // ⌘K is the palette's now, whatever an older file said.
        std::fs::write(
            path(&dir),
            r#"{"quick_add":"cmd+k","open_app":"ctrl+alt+j"}"#,
        )
        .expect("write");
        let bindings = load(&dir);
        assert_eq!(bindings.quick_add, Slot::QuickAdd.default_chord());
        assert_eq!(bindings.open_app, Chord::new("ca", "j"));
        let _ = std::fs::remove_dir_all(&dir);
    }
}
