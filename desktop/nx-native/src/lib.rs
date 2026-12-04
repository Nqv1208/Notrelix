//! Native pieces GPUI does not provide: the menubar tray, the global hotkey and system notifications.
//! Each is a thin wrapper over a maintained crate or framework and runs beside GPUI's event loop on the main
//! thread; none needs a webview.
pub mod hotkey;
#[cfg(target_os = "macos")]
pub mod notify;
pub mod tray;
