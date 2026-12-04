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
