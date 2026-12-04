//! Screenshot harness: renders the gallery offscreen (no window is shown, no screen-recording permission is
//! needed) in light and dark and writes `<out>/gallery-light.png` and `<out>/gallery-dark.png`.
//!
//! `cargo xtask shots [out_dir]`, or `cargo run -p notrelix-desktop --example shots -- <out_dir>`.
//! The image is the rendered window at its scale factor; board PNGs are compared against it in the PR.
use gpui_kit::{
    AppContext, Bounds, HeadlessAppContext, WindowBounds, WindowOptions,
    platform::current_headless_renderer, platform::current_platform, point, px, size,
    test::TestWindowExt,
};
use notrelix_desktop::gallery::Gallery;
use std::{path::PathBuf, sync::Arc};

const WIDTH: f32 = 1440.;
const HEIGHT: f32 = 900.;

fn main() {
    let out = PathBuf::from(
        std::env::args()
            .nth(1)
            .unwrap_or_else(|| "target/shots".into()),
    );
    std::fs::create_dir_all(&out).expect("create the output directory");

    let mut cx = HeadlessAppContext::with_platform(
        current_platform(true).text_system(),
        Arc::new(nx_ui::NxAssets),
        current_headless_renderer,
    );
    cx.update(nx_ui::init);

    for (name, dark) in [("light", false), ("dark", true)] {
        cx.update(|cx| nx_ui::theme::set_dark(dark, cx));
        let (handle, _) = cx
            .update(|cx| {
                gpui_kit::open_window(
                    WindowOptions {
                        window_bounds: Some(WindowBounds::Windowed(Bounds {
                            origin: point(px(0.), px(0.)),
                            size: size(px(WIDTH), px(HEIGHT)),
                        })),
                        focus: false,
                        show: false,
                        ..Default::default()
                    },
                    cx,
                    |window, cx| cx.new(|cx| Gallery::new(window, cx)),
                )
            })
            .expect("open the window");
        cx.update_window(handle, |_, window, cx| window.render_frame(cx))
            .expect("render a frame");
        let image = cx
            .capture_screenshot(handle)
            .expect("offscreen rendering is available on macOS");
        let path = out.join(format!("gallery-{name}.png"));
        image.save(&path).expect("write the PNG");
        println!("{} {}x{}", path.display(), image.width(), image.height());
    }
}
