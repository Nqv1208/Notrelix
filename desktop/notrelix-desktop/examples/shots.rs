//! Screenshot harness: renders offscreen (no window is shown, no screen-recording permission is needed) in light and
//! dark and writes PNGs: the component gallery at 1440x900 (`gallery-<theme>.png`) and the Sign-In screen at the
//! board's 960x640 in each state it draws (`sign-in-<state>-<theme>.png`).
//!
//! `cargo xtask shots [out_dir]`, or `cargo run -p notrelix-desktop --example shots -- <out_dir>`.
//! Board PNGs are compared against these in the PR.
use gpui_kit::{
    App, AppContext, Bounds, Entity, HeadlessAppContext, Render, Window, WindowBounds,
    WindowOptions,
    platform::current_headless_renderer,
    platform::current_platform,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    catalog,
    fixtures::{Scripted, main_board},
    gallery::Gallery,
    shell::Shell,
    sign_in::{Failure, SignInForm, SignInView, SsoOrg, Step, Via},
};
use nx_api::{
    Api, Provider, Runtime,
    cache::QueryCache,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use std::{path::PathBuf, rc::Rc, sync::Arc};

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
    cx.update(QueryCache::install);
    let runtime = Runtime::start().expect("the runtime starts");
    let api = Api::new(
        "http://127.0.0.1:9",
        runtime.handle().clone(),
        Arc::new(Vault::new(Box::new(MemoryStore::default()))),
        Arc::new(AlwaysLaunched),
    )
    .expect("the HTTP client builds");

    for (name, dark) in [("light", false), ("dark", true)] {
        cx.update(|cx| nx_ui::theme::set_dark(dark, cx));
        capture(
            &mut cx,
            &out.join(format!("gallery-{name}.png")),
            (1440., 900.),
            |window, cx| cx.new(|cx| Gallery::new(window, cx)),
        );
        // Main with the board's data: no server is asked, everything the screens read is seeded and fresh.
        let api = api.clone();
        capture(
            &mut cx,
            &out.join(format!("main-{name}.png")),
            (1440., 900.),
            move |_, cx| {
                let ids = main_board::ids();
                main_board::seed(cx, &ids);
                let scope = main_board::scope(&ids);
                cx.new(|cx| Shell::new(api, scope, main_board::deps(None), cx))
            },
        );
        for (state, shot) in sign_in_states() {
            capture(
                &mut cx,
                &out.join(format!("sign-in-{state}-{name}.png")),
                (960., 640.),
                move |window, cx| {
                    let backend = Rc::new(Scripted::default());
                    let view = cx.new(|cx| SignInView::new(backend, None, window, cx));
                    view.update(cx, |view, cx| shot(view, window, cx));
                    view
                },
            );
        }
    }
}

type Setup = fn(&mut SignInView, &mut Window, &mut gpui_kit::Context<SignInView>);

fn failed(failure: Failure) -> SignInForm {
    SignInForm {
        failure: Some(failure),
        ..SignInForm::default()
    }
}

/// The board draws the email step with a typed address and the focus ring; the other states are the screens the
/// flow also reaches.
fn sign_in_states() -> Vec<(&'static str, Setup)> {
    vec![
        ("email", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx)
        }),
        ("email-invalid", |v, w, cx| {
            v.fill("nguyenthuha@", "", w, cx);
            v.form = failed(Failure::InvalidEmail);
        }),
        ("email-loading", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form.loading = true;
        }),
        ("email-network", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form = failed(Failure::Network);
        }),
        ("email-provider-denied", |v, w, cx| {
            v.fill("", "", w, cx);
            v.form = failed(Failure::Browser(catalog::EMAIL_PROVIDER_DENIED));
        }),
        ("email-provider-error", |v, w, cx| {
            v.fill("", "", w, cx);
            v.form = failed(Failure::Browser(catalog::EMAIL_PROVIDER_EMAIL_IN_USE));
        }),
        ("email-timed-out", |v, w, cx| {
            v.fill("", "", w, cx);
            v.form = failed(Failure::TimedOut);
        }),
        ("sso", |v, w, cx| {
            v.fill("an@minhan.vn", "", w, cx);
            v.form.step = Step::Sso;
            v.form.sso = Some(SsoOrg {
                org: "Minh An".to_owned(),
                provider: Some("Okta".to_owned()),
                enforced: true,
            });
        }),
        ("waiting-github", |v, w, cx| {
            v.fill("", "", w, cx);
            v.form.waiting(Via::Provider(Provider::GitHub));
        }),
        ("waiting-exchange", |v, w, cx| {
            v.fill("", "", w, cx);
            v.form.waiting(Via::Provider(Provider::Google));
            v.form.begin_exchange();
        }),
        ("mfa", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form.step = Step::Mfa;
            v.fill_code("482", w, cx);
        }),
        ("mfa-wrong", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form = SignInForm {
                step: Step::Mfa,
                ..failed(Failure::CodeWrong)
            };
        }),
        ("mfa-locked", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form = SignInForm {
                step: Step::Mfa,
                ..failed(Failure::CodeLocked(Some(45)))
            };
        }),
        ("mfa-expired", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form = SignInForm {
                step: Step::Mfa,
                ..failed(Failure::CodeExpired)
            };
        }),
        ("mfa-recovery", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form.step = Step::Mfa;
            v.form.recovery = true;
            v.fill_code("ABCD-EFGH", w, cx);
        }),
        ("password", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "matkhau", w, cx);
            v.form.step = Step::Password;
        }),
        ("password-wrong", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "matkhau", w, cx);
            v.form = SignInForm {
                step: Step::Password,
                ..failed(Failure::InvalidCredentials)
            };
        }),
        ("password-network", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "matkhau", w, cx);
            v.form = SignInForm {
                step: Step::Password,
                ..failed(Failure::Network)
            };
        }),
        ("password-loading", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "matkhau", w, cx);
            v.form = SignInForm {
                step: Step::Password,
                loading: true,
                ..SignInForm::default()
            };
        }),
        ("expired", |v, w, cx| {
            v.fill("nguyenthuha@minhan.vn", "", w, cx);
            v.form.notice = Some(catalog::EMAIL_SESSION_ENDED);
        }),
    ]
}

fn capture<V: Render>(
    cx: &mut HeadlessAppContext,
    path: &std::path::Path,
    (width, height): (f32, f32),
    build: impl FnOnce(&mut Window, &mut App) -> Entity<V> + 'static,
) {
    let (handle, _) = cx
        .update(|cx| {
            gpui_kit::open_window(
                WindowOptions {
                    window_bounds: Some(WindowBounds::Windowed(Bounds {
                        origin: point(px(0.), px(0.)),
                        size: size(px(width), px(height)),
                    })),
                    focus: false,
                    show: false,
                    ..Default::default()
                },
                cx,
                build,
            )
        })
        .expect("open the window");
    // Images load asynchronously: render, let the loads finish, render again.
    for _ in 0..3 {
        cx.update_window(handle, |_, window, cx| window.render_frame(cx))
            .expect("render a frame");
        cx.run_until_parked();
    }
    if let Some(name) = path
        .file_name()
        .and_then(|n| n.to_str())
        .filter(|n| n.starts_with("main-"))
    {
        // Every instrumented element with its box, for the layout comparison against the board.
        let boxes = cx
            .update_window(handle, |_, window, _| {
                window
                    .elements()
                    .iter()
                    .map(|e| {
                        let b = e.bounds();
                        let n = |v: gpui_kit::Pixels| f32::from(v);
                        serde_json::json!({
                            "path": e.path().iter().map(|p| p.to_string()).collect::<Vec<_>>().join("/"),
                            "label": e.label(),
                            "x": n(b.origin.x), "y": n(b.origin.y), "w": n(b.size.width), "h": n(b.size.height),
                        })
                    })
                    .collect::<Vec<_>>()
            })
            .expect("read the element boxes");
        let file = path.with_file_name(name.replace(".png", "-boxes.json"));
        std::fs::write(file, serde_json::to_vec_pretty(&boxes).expect("json"))
            .expect("write boxes");
    }
    let image = cx
        .capture_screenshot(handle)
        .expect("offscreen rendering is available on macOS");
    image.save(path).expect("write the PNG");
    println!("{} {}x{}", path.display(), image.width(), image.height());
    cx.update_window(handle, |_, window, _| window.remove_window())
        .ok();
}
