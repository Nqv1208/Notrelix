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
    fixtures::{Scripted, kanban_board, main_board, messaging_board},
    gallery::Gallery,
    preferences::{Pane, Prefs},
    quick_add::{self, Choice, Due, QuickAdd},
    route::Route,
    search::{Filter, Glyph, Row, Target},
    shell::Shell,
    shortcuts::Slot,
    sign_in::{Failure, SignInForm, SignInView, SsoOrg, Step, Via},
};
use nx_api::{
    Api, Provider, Runtime,
    cache::{Query, QueryCache},
    home::{Bucket, WorkStatus},
    keys,
    search::{BoardForm, BoardHit, DocHit, GroupRef, Member, SearchResults, StatusOption, WorkHit},
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use std::{path::PathBuf, rc::Rc, sync::Arc};
use uuid::Uuid;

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
        let shell_api = api.clone();
        capture(
            &mut cx,
            &out.join(format!("main-{name}.png")),
            (1440., 900.),
            move |_, cx| {
                let ids = main_board::ids();
                main_board::seed(cx, &ids);
                let scope = main_board::scope(&ids);
                cx.new(|cx| Shell::new(shell_api, scope, main_board::deps(None), cx))
            },
        );
        board_shots(&mut cx, &out, name, &api);
        board_state_shots(&mut cx, &out, name, &api);
        palette_shots(&mut cx, &out, name, &api);
        messaging_shots(&mut cx, &out, name, &api);
        quick_add_shots(&mut cx, &out, name, &api);
        prefs_shots(&mut cx, &out, name);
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

/// Board-Kanban, and Item-Popup over it, with the boards' data.
fn board_shots(cx: &mut HeadlessAppContext, out: &std::path::Path, name: &str, api: &Api) {
    for (file, popup) in [("board-kanban", false), ("item-popup", true)] {
        let api = api.clone();
        capture(
            cx,
            &out.join(format!("{file}-{name}.png")),
            (1440., 900.),
            move |_, cx| {
                let ids = main_board::ids();
                kanban_board::seed(cx, &ids);
                let scope = main_board::scope(&ids);
                let shell = cx.new(|cx| Shell::new(api, scope, kanban_board::deps(), cx));
                shell.update(cx, |shell, cx| {
                    let route = if popup {
                        Route::Item {
                            board: ids.erp,
                            item: kanban_board::ITEM,
                        }
                    } else {
                        Route::Board(ids.erp)
                    };
                    shell.go(route, cx);
                });
                shell
            },
        );
    }
}

/// The states of the board and the popup beyond the data: empty, unreadable, a move on its way, a refused move, a
/// conflict.
fn board_state_shots(cx: &mut HeadlessAppContext, out: &std::path::Path, name: &str, api: &Api) {
    use notrelix_desktop::{board::Notice as BoardNotice, item_popup::Notice as PopupNotice};
    type Prepare = fn(&mut App, &main_board::Ids);
    let states: [(&str, bool, Prepare, Option<&str>); 5] = [
        (
            "board-empty",
            false,
            |cx, ids| {
                main_board::seed(cx, ids);
                let mut board = kanban_board::board(ids);
                board.groups[0].cards.clear();
                board.total = 0;
                QueryCache::seed(cx, keys::board_full(ids.active, ids.erp), board);
            },
            None,
        ),
        (
            "board-error",
            false,
            // The cache outlives a shot: forget the board an earlier one seeded, so this one is read from the dead address.
            |cx, ids| {
                QueryCache::clear(cx);
                main_board::seed(cx, ids)
            },
            Some("board-fetch"),
        ),
        (
            "board-moving",
            false,
            |cx, ids| {
                kanban_board::seed(cx, ids);
                QueryCache::update::<nx_api::board::Board>(
                    cx,
                    &keys::board_full(ids.active, ids.erp),
                    |b| {
                        if let Some(plan) = b.plan_move(
                            Uuid::from_u128(0xb000 + 150),
                            Some(kanban_board::STATUS_DOING),
                            1,
                        ) {
                            b.apply(&plan);
                        }
                    },
                );
            },
            Some("board"),
        ),
        (
            "board-refused",
            false,
            |cx, ids| kanban_board::seed(cx, ids),
            Some("board-notice"),
        ),
        (
            "item-popup-conflict",
            true,
            |cx, ids| kanban_board::seed(cx, ids),
            Some("popup-notice"),
        ),
    ];
    for (file, popup, prepare, extra) in states {
        let api = api.clone();
        let held: std::rc::Rc<std::cell::RefCell<Option<Entity<Shell>>>> = Rc::default();
        let keep = held.clone();
        capture_with(
            cx,
            &out.join(format!("{file}-{name}.png")),
            (1440., 900.),
            move |_, cx| {
                let ids = main_board::ids();
                prepare(cx, &ids);
                let scope = main_board::scope(&ids);
                let shell = cx.new(|cx| Shell::new(api, scope, kanban_board::deps(), cx));
                shell.update(cx, |shell, cx| {
                    let route = if popup {
                        Route::Item {
                            board: ids.erp,
                            item: kanban_board::ITEM,
                        }
                    } else {
                        Route::Board(ids.erp)
                    };
                    shell.go(route, cx);
                });
                if extra == Some("board-notice") {
                    shell.update(cx, |shell, cx| {
                        if let Some(board) = shell.board().cloned() {
                            board.update(cx, |b, cx| {
                                b.show_notice(BoardNotice {
                                    text: "Không chuyển được “Cấu hình máy in hoá đơn cho chi nhánh Đà Nẵng”. Việc đã về lại Cần làm.".into(),
                                    conflict: false,
                                }, cx)
                            });
                        }
                    });
                }
                *keep.borrow_mut() = Some(shell.clone());
                shell
            },
            move |cx| {
                // The read of the board fails on the runtime: give it a moment, then draw what it said.
                if extra == Some("board-fetch") {
                    std::thread::sleep(std::time::Duration::from_millis(600));
                    cx.run_until_parked();
                }
                // The popup is made while the shell draws: draw once, then say what went wrong.
                if extra == Some("popup-notice") {
                    let shell = held.borrow().clone().expect("the shell");
                    cx.update(|cx| {
                        if let Some(popup) = shell.read(cx).popup().cloned() {
                            popup.update(cx, |p, cx| p.show_notice(PopupNotice::Conflict, cx));
                        }
                    });
                }
            },
        );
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
    size_of: (f32, f32),
    build: impl FnOnce(&mut Window, &mut App) -> Entity<V> + 'static,
) {
    capture_with(cx, path, size_of, build, |_| {});
}

/// [`capture`], with `after` run once the screen has been drawn (for what only exists after the first frame).
fn capture_with<V: Render>(
    cx: &mut HeadlessAppContext,
    path: &std::path::Path,
    (width, height): (f32, f32),
    build: impl FnOnce(&mut Window, &mut App) -> Entity<V> + 'static,
    after: impl FnOnce(&mut HeadlessAppContext),
) {
    // `NX_SHOTS_ONLY=quick-add` renders only the shots whose file name contains it.
    if let Ok(only) = std::env::var("NX_SHOTS_ONLY")
        && !path.to_string_lossy().contains(&only)
    {
        return;
    }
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
        // Answers from the runtime thread (a refused connection) land between frames.
        std::thread::sleep(std::time::Duration::from_millis(60));
        cx.run_until_parked();
    }
    after(cx);
    for _ in 0..3 {
        cx.update_window(handle, |_, window, cx| window.render_frame(cx))
            .expect("render a frame");
        cx.run_until_parked();
    }
    if let Some(name) = path
        .file_name()
        .and_then(|n| n.to_str())
        .filter(|n| !n.starts_with("sign-in-") && !n.starts_with("gallery-"))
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

// ─── Command Palette, Quick-Add and Preferences ─────────────────────────────────────────────────────────────

fn search_fixture(ids: &main_board::Ids) -> SearchResults {
    let status = |label: &str, bucket| {
        Some(WorkStatus {
            label: label.into(),
            bucket,
        })
    };
    SearchResults {
        work: vec![
            WorkHit {
                id: Uuid::from_u128(0x801),
                key: Some("ERP-142".into()),
                title: "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP".into(),
                board_id: ids.erp,
                board_name: "Triển khai ERP Q4".into(),
                status: status("Đang làm", Bucket::Doing),
                due_at: "2026-10-09T05:00:00Z".parse().ok(),
                child_note: None,
            },
            WorkHit {
                id: Uuid::from_u128(0x809),
                key: Some("ERP-149".into()),
                title: "Tối ưu truy vấn báo cáo công nợ".into(),
                board_id: ids.erp,
                board_name: "Triển khai ERP Q4".into(),
                status: status("Đang làm", Bucket::Doing),
                due_at: None,
                child_note: None,
            },
        ],
        docs: vec![DocHit {
            id: Uuid::from_u128(0x903),
            title: "Hướng dẫn cutover hệ thống ERP".into(),
            space_id: Some(ids.tech),
            location: None,
        }],
        boards: vec![BoardHit {
            id: ids.erp,
            name: "Triển khai ERP Q4".into(),
            space_id: Some(ids.tech),
        }],
    }
}

fn members_fixture() -> Vec<Member> {
    vec![
        Member {
            id: Uuid::from_u128(0xb1),
            name: "Trần Minh Quân".into(),
            job_title: Some("Trưởng nhóm".into()),
        },
        Member {
            id: Uuid::from_u128(0xb2),
            name: "Lý Thu Trang".into(),
            job_title: Some("Kế toán".into()),
        },
        Member {
            id: Uuid::from_u128(0xb3),
            name: "Nguyễn Thu Hà".into(),
            job_title: None,
        },
    ]
}

/// What the palette is shown with: the query typed, the chip, and what the search is doing.
struct PaletteShot {
    name: &'static str,
    query: &'static str,
    chip: usize,
    search: SearchState,
}

#[derive(Clone, Copy)]
enum SearchState {
    Seeded,
    Empty,
    Pending,
    Failing,
}

fn palette_shots(cx: &mut HeadlessAppContext, out: &std::path::Path, theme: &str, api: &Api) {
    let shots = [
        PaletteShot {
            name: "palette",
            query: "ERP",
            chip: 0,
            search: SearchState::Seeded,
        },
        PaletteShot {
            name: "palette-recent",
            query: "",
            chip: 0,
            search: SearchState::Seeded,
        },
        PaletteShot {
            name: "palette-work",
            query: "ERP",
            chip: 1,
            search: SearchState::Seeded,
        },
        PaletteShot {
            name: "palette-people",
            query: "",
            chip: 4,
            search: SearchState::Seeded,
        },
        PaletteShot {
            name: "palette-diacritics",
            query: "dong so",
            chip: 0,
            search: SearchState::Empty,
        },
        PaletteShot {
            name: "palette-loading",
            query: "ERP",
            chip: 0,
            search: SearchState::Pending,
        },
        PaletteShot {
            name: "palette-failed",
            query: "ERP",
            chip: 0,
            search: SearchState::Failing,
        },
        PaletteShot {
            name: "palette-none",
            query: "zzzz",
            chip: 0,
            search: SearchState::Empty,
        },
    ];
    for shot in shots {
        let api = api.clone();
        capture(
            cx,
            &out.join(format!("{}-{theme}.png", shot.name)),
            (1440., 900.),
            move |window, cx| {
                let ids = main_board::ids();
                main_board::seed(cx, &ids);
                let w = ids.active;
                QueryCache::seed(cx, keys::members(w), members_fixture());
                let term = shot.query;
                match shot.search {
                    SearchState::Seeded => {
                        QueryCache::seed(cx, keys::command_search(w, term), search_fixture(&ids))
                    }
                    SearchState::Empty => QueryCache::seed(
                        cx,
                        keys::command_search(w, term),
                        SearchResults::default(),
                    ),
                    SearchState::Pending => {
                        let _: Query<SearchResults> = QueryCache::query(
                            cx,
                            keys::command_search(w, term),
                            std::time::Duration::from_secs(15),
                            std::rc::Rc::new(|| Box::pin(std::future::pending())),
                        );
                    }
                    SearchState::Failing => {}
                }
                let scope = main_board::scope(&ids);
                let shell = cx.new(|cx| Shell::new(api, scope, main_board::deps(None), cx));
                shell.update(cx, |shell, cx| {
                    // The board's "Gần đây" also holds an item that was opened lately.
                    shell.remember_opened(Row {
                        id: "work:00000000-0000-0000-0000-000000000804".into(),
                        glyph: Glyph::Work,
                        title: "ERP-138 Thiết lập đăng nhập một lần (SSO)".into(),
                        meta: "Chờ duyệt".into(),
                        target: Target::Item {
                            board: ids.erp,
                            item: Uuid::from_u128(0x804),
                        },
                    });
                    shell.show_palette(window, cx);
                });
                if let Some(palette) = shell.read(cx).palette().cloned() {
                    palette.update(cx, |p, cx| {
                        p.type_text(term, window, cx);
                        p.set_filter(Filter::CHIPS[shot.chip], window, cx);
                    });
                }
                shell
            },
        );
    }
}

fn quick_add_form() -> BoardForm {
    let status = |n: u128, name: &str, bucket| StatusOption {
        id: Uuid::from_u128(n),
        name: name.into(),
        bucket,
    };
    BoardForm {
        groups: vec![GroupRef {
            id: Uuid::from_u128(0x11),
            title: "Cần làm".into(),
        }],
        statuses: vec![
            status(0x31, "Cần làm", Bucket::Todo),
            status(0x32, "Đang làm", Bucket::Doing),
            status(0x33, "Chờ duyệt", Bucket::Review),
            status(0x34, "Hoàn thành", Bucket::Done),
        ],
        people: members_fixture(),
    }
}

fn quick_add_shots(cx: &mut HeadlessAppContext, out: &std::path::Path, theme: &str, api: &Api) {
    type Setup = fn(&mut QuickAdd, &mut gpui_kit::Window, &mut gpui_kit::Context<QuickAdd>);
    let states: Vec<(&str, f32, Setup)> = vec![
        ("quick-add", quick_add::HEIGHT, |q, w, cx| {
            q.fill("Gửi báo cáo công nợ đầu kỳ cho Kế toán trưởng", "", w, cx);
            q.set_due(Due::EndOfWeek, cx);
        }),
        ("quick-add-empty", quick_add::HEIGHT, |_, _, _| {}),
        // A name is missing: the real check, no request.
        ("quick-add-invalid", quick_add::HEIGHT, |q, w, cx| {
            q.submit(w, cx);
        }),
        // The API this harness holds has no session, so a real creation is refused: the real failure line.
        ("quick-add-failed", quick_add::HEIGHT, |q, w, cx| {
            q.fill("Gửi báo cáo công nợ đầu kỳ cho Kế toán trưởng", "", w, cx);
            q.submit(w, cx);
        }),
        ("quick-add-creating", quick_add::HEIGHT, |q, w, cx| {
            q.fill("Gửi báo cáo công nợ đầu kỳ cho Kế toán trưởng", "", w, cx);
            q.hold_creating(cx);
        }),
        ("quick-add-list", quick_add::HEIGHT + 172., |q, w, cx| {
            q.fill("Gửi báo cáo công nợ đầu kỳ cho Kế toán trưởng", "", w, cx);
            q.toggle(Choice::Status, w, cx);
        }),
    ];
    for (name, height, setup) in states {
        let api = api.clone();
        capture(
            cx,
            &out.join(format!("{name}-{theme}.png")),
            (quick_add::WIDTH, height),
            move |window, cx| {
                let ids = main_board::ids();
                main_board::seed(cx, &ids);
                QueryCache::seed(cx, keys::board_form(ids.active, ids.erp), quick_add_form());
                let args = quick_add::Args {
                    api,
                    scope: main_board::scope(&ids),
                    deps: main_board::deps(None),
                    workspace: ids.active,
                    workspace_name: "Minh An Group".into(),
                    board: Some(ids.erp),
                };
                let view = cx.new(|cx| QuickAdd::new(args, window, cx));
                view.update(cx, |q, cx| setup(q, window, cx));
                view
            },
        );
    }
}

fn prefs_shots(cx: &mut HeadlessAppContext, out: &std::path::Path, theme: &str) {
    type Setup = fn(&mut Prefs, &mut gpui_kit::Context<Prefs>);
    let states: Vec<(&str, Setup)> = vec![
        ("prefs-shortcuts", |p, cx| p.listen(Slot::OpenApp, cx)),
        ("prefs-shortcuts-idle", |_, _| {}),
        ("prefs-shortcuts-conflict", |p, cx| {
            p.listen(Slot::OpenApp, cx);
            if let Ok(k) = gpui_kit::Keystroke::parse("cmd-k") {
                p.press(&k, cx);
            }
        }),
        ("prefs-later", |p, cx| p.show(Pane::General, cx)),
    ];
    for (name, setup) in states {
        capture(
            cx,
            &out.join(format!("{name}-{theme}.png")),
            (900., 640.),
            move |window, cx| {
                let view = cx.new(|cx| Prefs::new(Pane::Shortcuts, None, window, cx));
                view.update(cx, setup);
                view
            },
        );
    }
}

// ─── Inbox and Chat ─────────────────────────────────────────────────────────────────────────────────────────────

/// The Inbox board, the Chat board (with the typing line and the thread open), and the states they also draw: a
/// failed send, the jump-to-latest control, loading and empty.
fn messaging_shots(cx: &mut HeadlessAppContext, out: &std::path::Path, theme: &str, api: &Api) {
    use notrelix_desktop::{realtime::Realtime, route::Route};
    use nx_realtime::Incoming;
    let board = |name: &'static str,
                 build: fn(
        &mut Shell,
        &mut Window,
        &mut gpui_kit::Context<Shell>,
        &main_board::Ids,
    )| { (name, build) };
    let shots = [
        board("inbox", |shell, _, cx, _| {
            shell.go(Route::Inbox, cx);
            if let Some(view) = shell.inbox_view().cloned() {
                let first = messaging_board::inbox(&main_board::ids()).items[0].id;
                view.update(cx, |view, cx| view.show(first, cx));
            }
        }),
        board("chat", |shell, window, cx, ids| {
            let p = messaging_board::people();
            let rt = Realtime::offline(Some(p.me), Some(main_board::ACCOUNT), ids.active, cx);
            let chat = messaging_board::chat_ids();
            rt.update(cx, |r, cx| {
                r.apply(
                    Incoming::Typing {
                        channel: chat.erp_q4,
                        user: p.anh,
                        expires_in: std::time::Duration::from_secs(600),
                    },
                    cx,
                )
            });
            shell.set_realtime(rt);
            shell.go(Route::Chat, cx);
            shell.ensure_chat(window, cx);
            if let Some(view) = shell.chat_view().cloned() {
                view.update(cx, |view, cx| {
                    view.open(chat.erp_q4, cx);
                    view.open_thread(chat.root, window, cx);
                });
            }
        }),
    ];
    // `None` seeds nothing for that part, so the screen asks the server: a connection that never answers is loading,
    // one that refuses is the error.
    let states = [
        board("inbox-empty", |shell, _, cx, _| shell.go(Route::Inbox, cx)),
        board("inbox-loading", |shell, _, cx, _| {
            shell.go(Route::Inbox, cx)
        }),
        board("inbox-error", |shell, _, cx, _| shell.go(Route::Inbox, cx)),
        board("chat-failed", |shell, window, cx, ids| {
            let p = messaging_board::people();
            shell.set_realtime(Realtime::offline(
                Some(p.me),
                Some(main_board::ACCOUNT),
                ids.active,
                cx,
            ));
            shell.go(Route::Chat, cx);
            shell.ensure_chat(window, cx);
            if let Some(view) = shell.chat_view().cloned() {
                let composer = view.read(cx).composer();
                composer.update(cx, |input, cx| {
                    input.set_value("Em gửi bản đối chiếu lúc 15:00 nhé", window, cx)
                });
                view.update(cx, |view, cx| view.send(window, cx));
            }
        }),
        board("chat-jump", |shell, window, cx, ids| {
            let chat = messaging_board::chat_ids();
            shell.go(Route::Chat, cx);
            shell.ensure_chat(window, cx);
            if let Some(view) = shell.chat_view().cloned() {
                view.update(cx, |view, cx| view.reader_scrolled(false, cx));
                let mut latest = messaging_board::conversation().0.items.remove(0);
                latest.id = Uuid::from_u128(0xdd01);
                latest.sequence = 99;
                latest.text = Some("Mình vừa cập nhật lại bảng đối chiếu.".into());
                QueryCache::update::<nx_api::chat::MessagePage>(
                    cx,
                    &nx_api::keys::chat_messages(ids.active, chat.erp_q4),
                    |page| page.items.push(latest),
                );
            }
        }),
        board("chat-empty", |shell, window, cx, _| {
            shell.go(Route::Chat, cx);
            shell.ensure_chat(window, cx);
        }),
    ];
    // A signed-in session that cannot reach its server: a send fails as "offline", which can be retried. The shared
    // api is signed out, where a send is refused outright.
    let offline = Api::new(
        "http://127.0.0.1:9",
        api.handle().clone(),
        Arc::new(Vault::new(Box::new(MemoryStore::default()))),
        Arc::new(AlwaysLaunched),
    )
    .expect("the HTTP client builds");
    api.handle()
        .block_on(offline.session().start(nx_api::session::Tokens {
            access: nx_api::Secret::new("shot"),
            refresh: nx_api::Secret::new("shot"),
            user: None,
        }));
    for (name, build) in shots.into_iter().chain(states) {
        let api = if name == "chat-failed" {
            offline.clone()
        } else {
            api.clone()
        };
        let name = name.to_owned();
        capture(
            cx,
            &out.join(format!("{name}-{theme}.png")),
            (1440., 900.),
            move |window, cx| {
                // Each shot starts from an empty cache: what an earlier shot seeded must not leak into this one.
                QueryCache::clear(cx);
                let ids = main_board::ids();
                main_board::seed(cx, &ids);
                match name.as_str() {
                    "inbox-empty" => QueryCache::seed(
                        cx,
                        nx_api::keys::inbox(ids.active),
                        nx_api::inbox::Inbox::default(),
                    ),
                    // The first holder of a key owns its fetcher: one that never answers is "loading" for good.
                    "inbox-loading" => std::mem::forget(QueryCache::query::<nx_api::inbox::Inbox>(
                        cx,
                        nx_api::keys::inbox(ids.active),
                        std::time::Duration::ZERO,
                        Rc::new(|| Box::pin(std::future::pending())),
                    )),
                    "inbox-error" => {}
                    "chat-empty" => {
                        messaging_board::seed_inbox(cx, &ids);
                        messaging_board::seed_chat(cx, &ids);
                        QueryCache::seed(
                            cx,
                            nx_api::keys::chat_messages(
                                ids.active,
                                messaging_board::chat_ids().erp_q4,
                            ),
                            nx_api::chat::MessagePage::default(),
                        );
                    }
                    _ => {
                        messaging_board::seed_inbox(cx, &ids);
                        messaging_board::seed_chat(cx, &ids);
                    }
                }
                let scope = main_board::scope(&ids);
                cx.new(|cx| {
                    let mut shell = Shell::new(api, scope, main_board::deps(None), cx);
                    build(&mut shell, window, cx, &ids);
                    shell
                })
            },
        );
    }
}
