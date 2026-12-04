//! Proof that the tray, the global hotkey and a system notification each run beside GPUI's event loop.
//!
//! `cargo run -p nx-native --example probe`: opens a GPUI app, sets the three pieces up from `Application::run`
//! (the main thread), keeps a 100 ms ticker alive for 8 s while polling their event channels, prints one
//! `PROBE ...` line per result and quits. Nothing is clicked or typed for you: press the hotkey or choose the
//! tray menu entry by hand during the run to see the event lines.
use global_hotkey::hotkey::{Code, Modifiers};
use gpui_kit::{AppContext as _, AsyncApp, WindowOptions};
use nx_native::{
    hotkey::Hotkey,
    tray::{self, Entry, Tray},
};
use std::{sync::mpsc, time::Duration};

fn dot_icon() -> Vec<u8> {
    let side = 32i32;
    let mut rgba = Vec::new();
    for y in 0..side {
        for x in 0..side {
            let (dx, dy) = (x - side / 2, y - side / 2);
            let inside = dx * dx + dy * dy <= 12 * 12;
            rgba.extend_from_slice(&if inside { [0, 0, 0, 255] } else { [0, 0, 0, 0] });
        }
    }
    rgba
}

fn main() {
    gpui_kit::application().run(|cx| {
        gpui_kit::init(cx);
        // A hidden window keeps the app a normal GUI process; no UI is drawn.
        let _ = gpui_kit::open_window(WindowOptions { show: false, focus: false, ..Default::default() }, cx, |_, cx| cx.new(|_| Empty));

        let tray = Tray::build(dot_icon(), 32, "Notrelix probe", &[Entry { id: "open", label: "Open Notrelix" }, Entry { id: "quit", label: "Quit" }]);
        println!("PROBE tray build={}", tray.as_ref().map_or_else(|e| format!("ERR {e:?}"), |_| "ok".into()));

        let hotkey = Hotkey::register(Modifiers::CONTROL | Modifiers::ALT | Modifiers::META, Code::F18);
        println!("PROBE hotkey register={}", hotkey.as_ref().map_or_else(|e| format!("ERR {e}"), |h| format!("ok id={}", h.id())));

        let (log_tx, log_rx) = mpsc::channel();
        let notified = nx_native::notify::request_and_post("Notrelix", "Native notification probe", log_tx);
        println!("PROBE notify bundle_id={:?} call={notified:?}", nx_native::notify::bundle_identifier());

        cx.spawn(async move |cx: &mut AsyncApp| {
            let _keep = (tray, hotkey);
            let mut ticks = 0u32;
            for _ in 0..80 {
                cx.background_executor().timer(Duration::from_millis(100)).await;
                ticks += 1;
                if Hotkey::try_next().is_some() {
                    println!("PROBE hotkey event received");
                }
                if let Some(id) = tray::try_next() {
                    println!("PROBE tray menu event id={id}");
                }
                while let Ok(line) = log_rx.try_recv() {
                    println!("PROBE notify {line}");
                }
            }
            println!("PROBE loop ticks={ticks} (expected 80: the GPUI loop kept running beside all three)");
            cx.update(|cx| cx.quit());
        })
        .detach();
    });
}

struct Empty;
impl gpui_kit::Render for Empty {
    fn render(
        &mut self,
        _: &mut gpui_kit::Window,
        _: &mut gpui_kit::Context<Self>,
    ) -> impl gpui_kit::IntoElement {
        gpui_kit::div()
    }
}
