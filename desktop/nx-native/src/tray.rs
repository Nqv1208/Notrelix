//! Menubar tray icon with a menu. On macOS the icon must be created on the main thread after the app has
//! started, which GPUI's `Application::run` callback satisfies.
use tray_icon::{
    Icon, TrayIcon, TrayIconBuilder,
    menu::{Menu, MenuEvent, MenuItem},
};

#[derive(Debug)]
pub enum Error {
    Icon(tray_icon::BadIcon),
    Menu(tray_icon::menu::Error),
    Tray(tray_icon::Error),
}

pub struct Tray {
    _icon: TrayIcon,
}

/// One menu entry: a stable id (returned by [`try_next`]) and its label.
pub struct Entry<'a> {
    pub id: &'a str,
    pub label: &'a str,
}

impl Tray {
    /// `rgba` is a square RGBA image, `side` pixels wide.
    pub fn build(
        rgba: Vec<u8>,
        side: u32,
        tooltip: &str,
        entries: &[Entry<'_>],
    ) -> Result<Self, Error> {
        let menu = Menu::new();
        for entry in entries {
            let item = MenuItem::with_id(entry.id, entry.label, true, None);
            menu.append(&item).map_err(Error::Menu)?;
        }
        let icon = Icon::from_rgba(rgba, side, side).map_err(Error::Icon)?;
        let tray = TrayIconBuilder::new()
            .with_icon(icon)
            .with_tooltip(tooltip)
            .with_menu(Box::new(menu))
            .build()
            .map_err(Error::Tray)?;
        Ok(Self { _icon: tray })
    }
}

/// Id of the next chosen menu entry since the last call, if any. Poll it from a GPUI timer.
pub fn try_next() -> Option<String> {
    MenuEvent::receiver()
        .try_recv()
        .ok()
        .map(|event| event.id.0)
}
