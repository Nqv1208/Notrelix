//! The system-wide shortcuts as the running app holds them: the chords in use and the OS registration of each. A
//! press arrives on the OS's own thread and is queued for the UI thread (see `run`), so nothing polls.
use crate::shortcuts::{Bindings, Slot};
use gpui_kit::{App, Global};
use nx_native::hotkey::HotkeySet;

/// The bindings in force. Changing them goes through [`set`], which also re-registers the chord.
impl Global for Bindings {}

pub struct Hotkeys {
    set: Option<HotkeySet>,
}

impl Global for Hotkeys {}

/// Registers both chords. A chord the OS refuses (another app owns it) is returned; the app runs without it.
pub fn start(bindings: &Bindings, cx: &mut App) -> Vec<Slot> {
    cx.set_global(bindings.clone());
    let mut set = match HotkeySet::new(Slot::ALL.len()) {
        Ok(set) => set,
        Err(error) => {
            eprintln!("notrelix: system-wide shortcuts are off: {error}");
            cx.set_global(Hotkeys { set: None });
            return Slot::ALL.to_vec();
        }
    };
    let mut refused = Vec::new();
    for slot in Slot::ALL {
        if let Err(error) = set.set(slot.index(), Some(&bindings.get(slot).to_text())) {
            eprintln!("notrelix: cannot register {}: {error}", slot.label());
            refused.push(slot);
        }
    }
    cx.set_global(Hotkeys { set: Some(set) });
    refused
}

/// Moves `slot` to `chord` at once. On an error the previous chord stays registered and in force.
pub fn set(cx: &mut App, slot: Slot, chord: crate::shortcuts::Chord) -> Result<(), String> {
    // Before `start` (a headless window) there is nothing to register, only the chord to remember.
    if cx.has_global::<Hotkeys>() {
        let set = cx
            .global_mut::<Hotkeys>()
            .set
            .as_mut()
            .ok_or_else(|| "system-wide shortcuts are off".to_owned())?;
        set.set(slot.index(), Some(&chord.to_text()))?;
    }
    if !cx.has_global::<Bindings>() {
        cx.set_global(Bindings::default());
    }
    cx.global_mut::<Bindings>().set(slot, chord);
    Ok(())
}

/// The OS stops watching the chords while the Shortcuts pane listens for a new one.
pub fn pause(cx: &mut App) {
    if cx.has_global::<Hotkeys>()
        && let Some(set) = cx.global_mut::<Hotkeys>().set.as_mut()
    {
        set.pause();
    }
}

pub fn resume(cx: &mut App) {
    if cx.has_global::<Hotkeys>()
        && let Some(set) = cx.global_mut::<Hotkeys>().set.as_mut()
    {
        set.resume();
    }
}

/// The slot a press belongs to.
pub fn slot_of(cx: &App, id: u32) -> Option<Slot> {
    let index = cx.try_global::<Hotkeys>()?.set.as_ref()?.slot_of(id)?;
    Slot::ALL.get(index).copied()
}

/// The chords in force (the defaults before [`start`]).
pub fn bindings(cx: &App) -> Bindings {
    cx.try_global::<Bindings>().cloned().unwrap_or_default()
}
