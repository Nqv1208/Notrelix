//! System-wide shortcut (Quick-Add). On macOS it uses Carbon's hotkey API, which needs no permission and is
//! delivered through the app's main run loop, so it must be created on the main thread.
use global_hotkey::{
    GlobalHotKeyEvent, GlobalHotKeyManager,
    hotkey::{Code, HotKey, Modifiers},
};

pub use global_hotkey::GlobalHotKeyEvent as HotkeyEvent;

pub struct Hotkey {
    manager: GlobalHotKeyManager,
    key: HotKey,
}

impl Hotkey {
    /// Registers `modifiers + code`. Fails if the OS refuses it, for example when another app owns it.
    pub fn register(modifiers: Modifiers, code: Code) -> Result<Self, global_hotkey::Error> {
        let manager = GlobalHotKeyManager::new()?;
        let key = HotKey::new(Some(modifiers), code);
        manager.register(key)?;
        Ok(Self { manager, key })
    }

    pub fn id(&self) -> u32 {
        self.key.id()
    }

    /// Next press since the last call, if any. Poll it from a GPUI timer.
    pub fn try_next() -> Option<GlobalHotKeyEvent> {
        GlobalHotKeyEvent::receiver().try_recv().ok()
    }
}

impl Drop for Hotkey {
    fn drop(&mut self) {
        let _ = self.manager.unregister(self.key);
    }
}

/// The app's system-wide shortcuts: a few numbered slots, each holding at most one chord. Setting a slot registers the
/// new chord and drops the old one at once. Create it on the main thread.
pub struct HotkeySet {
    manager: GlobalHotKeyManager,
    slots: Vec<Option<HotKey>>,
    paused: bool,
}

/// A chord as text, `ctrl+alt+n`, in the notation of the `global-hotkey` crate. `None` when it is not a chord this
/// crate can register.
pub fn parse_chord(text: &str) -> Option<HotKey> {
    text.parse().ok()
}

impl HotkeySet {
    pub fn new(slots: usize) -> Result<Self, global_hotkey::Error> {
        Ok(Self {
            manager: GlobalHotKeyManager::new()?,
            slots: vec![None; slots],
            paused: false,
        })
    }

    /// Puts `chord` in `slot` (or empties it). The chord registered before stays registered when the new one is
    /// refused, for example when another app owns it.
    pub fn set(&mut self, slot: usize, chord: Option<&str>) -> Result<(), String> {
        let new = match chord {
            Some(text) => Some(parse_chord(text).ok_or_else(|| format!("not a shortcut: {text}"))?),
            None => None,
        };
        if self.slots.get(slot).is_none() {
            return Err(format!("no slot {slot}"));
        }
        if !self.paused {
            if let Some(new) = new {
                // The same chord again is not a change (the OS would refuse a second registration of it).
                if self.slots[slot] != Some(new) {
                    self.manager.register(new).map_err(|e| e.to_string())?;
                    if let Some(old) = self.slots[slot] {
                        let _ = self.manager.unregister(old);
                    }
                }
            } else if let Some(old) = self.slots[slot] {
                let _ = self.manager.unregister(old);
            }
        }
        self.slots[slot] = new;
        Ok(())
    }

    /// Releases every chord while the app listens for a new one (a pressed chord would otherwise be taken by the OS
    /// before the window sees it).
    pub fn pause(&mut self) {
        if !self.paused {
            for key in self.slots.iter().flatten() {
                let _ = self.manager.unregister(*key);
            }
            self.paused = true;
        }
    }

    /// Registers every chord again. Returns the slots the OS refused.
    pub fn resume(&mut self) -> Vec<usize> {
        let mut refused = Vec::new();
        if self.paused {
            self.paused = false;
            for (slot, key) in self.slots.iter().enumerate() {
                if let Some(key) = key
                    && self.manager.register(*key).is_err()
                {
                    refused.push(slot);
                }
            }
        }
        refused
    }

    /// The slot whose chord has this id (a [`HotkeyEvent`]'s).
    pub fn slot_of(&self, id: u32) -> Option<usize> {
        self.slots
            .iter()
            .position(|k| k.is_some_and(|k| k.id() == id))
    }
}

/// Calls `handler` with the id of each chord press, on the thread the OS delivers it on. Replaces the polling of
/// [`Hotkey::try_next`]: nothing runs while no key is pressed.
pub fn on_press(handler: impl Fn(u32) + Send + Sync + 'static) {
    GlobalHotKeyEvent::set_event_handler(Some(move |event: GlobalHotKeyEvent| {
        if event.state == global_hotkey::HotKeyState::Pressed {
            handler(event.id);
        }
    }));
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn chords_parse_from_the_text_the_app_stores() {
        let key = parse_chord("ctrl+alt+n").expect("chord");
        assert_eq!(
            key,
            HotKey::new(Some(Modifiers::CONTROL | Modifiers::ALT), Code::KeyN)
        );
        assert_eq!(
            parse_chord("cmd+shift+1").map(|k| k.id()),
            parse_chord("super+shift+1").map(|k| k.id())
        );
        assert!(parse_chord("ctrl+alt+").is_none());
        assert!(parse_chord("hello").is_none());
        assert_ne!(
            parse_chord("ctrl+alt+n").map(|k| k.id()),
            parse_chord("ctrl+alt+m").map(|k| k.id())
        );
    }
}
