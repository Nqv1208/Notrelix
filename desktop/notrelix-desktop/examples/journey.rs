//! Drives the real app code against a real backend, offscreen, one step per process so a "quit" is a real exit:
//! `journey <step> [out.png]` with the step `signin`, `mfa`, `reopen`, `expire`, `drop`, `signout`, `main` (load Main), `switch` (then switch workspace)
//! `approve` (approve the first waiting request and confirm it on the API), `palette` (Cmd+K, type, arrows, Enter: the
//! target opens through `Deps::open_url`) or `quick-add` (Cmd+N, create an item through the real API and watch it
//! arrive in Home). `mfa` signs in
//! with a password and, on the second step, types `NX_CODE` (when set) the way the code field takes it.
//!
//! The steps run `AppRoot` with the real `Api`, the real Keychain vault (`NOTRELIX_VAULT=file` swaps in a temp file
//! for machines where the Keychain would prompt) and the API at `NOTRELIX_API_URL`. Sign-in goes through the
//! Sign-In view's own submit path; there are no synthetic key events. Each step prints what it saw and writes a
//! screenshot of the window.
use gpui_kit::{
    App, AppContext, Bounds, Entity, HeadlessAppContext, WindowBounds, WindowOptions,
    platform::current_headless_renderer, platform::current_platform, point, px, size,
    test::TestWindowExt,
};
use notrelix_desktop::{
    RootHandle,
    app::{Account, AppRoot},
    config,
    deps::Deps,
    quick_add::{Due, QuickAdd},
    search::Target,
    sign_in::Step,
};
use nx_api::{
    Api, Runtime,
    cache::QueryCache,
    home::Decision,
    vault::{FileMarker, MemoryStore, SecretStore, Vault, VaultError},
};
use std::{cell::RefCell, path::PathBuf, rc::Rc, sync::Arc, time::Duration};
use uuid::Uuid;

/// A file-backed slot, so a "quit and reopen" survives between processes without the Keychain.
struct FileStore(PathBuf);

impl SecretStore for FileStore {
    fn get(&self) -> Result<Option<String>, VaultError> {
        Ok(std::fs::read_to_string(&self.0).ok())
    }
    fn set(&self, secret: &str) -> Result<(), VaultError> {
        std::fs::write(&self.0, secret).map_err(|e| VaultError::Unavailable(e.to_string()))
    }
    fn delete(&self) -> Result<(), VaultError> {
        let _ = std::fs::remove_file(&self.0);
        Ok(())
    }
}

fn pump(cx: &mut HeadlessAppContext, mut done: impl FnMut(&mut HeadlessAppContext) -> bool) {
    for _ in 0..4000 {
        cx.run_until_parked();
        if done(cx) {
            return;
        }
        std::thread::sleep(Duration::from_millis(5));
    }
    eprintln!("journey: timed out waiting");
    std::process::exit(2);
}

/// `native-cancel`: the real `Api` starts a GitHub sign-in on the dev backend, the confirmation page is fetched and
/// "Huỷ" is pressed over HTTP (a browser would do the same), and the redirect it answers is fed to the pending flow.
/// No provider is contacted: the real GitHub consent needs a person.
fn native_cancel(api: &Api, runtime: &Runtime) {
    use nx_api::{
        Provider,
        native_flow::{Handoff, Pkce},
    };
    let pkce = Pkce::generate().expect("pkce");
    let started = runtime
        .handle()
        .block_on(api.start_provider(Provider::GitHub, pkce.challenge()))
        .expect("start");
    println!(
        "start: authorizeUrl={} flowId={}",
        started.url, started.flow_id
    );
    let mut handoff = Handoff::default();
    handoff.begin_with(pkce, started.flow_id.clone());
    let location = runtime.handle().block_on(async {
        let http = reqwest::Client::builder()
            .redirect(reqwest::redirect::Policy::none())
            .build()
            .expect("http");
        let page = http.get(&started.url).send().await.expect("page");
        let cookie = page
            .headers()
            .get("set-cookie")
            .and_then(|v| v.to_str().ok())
            .and_then(|v| v.split(';').next())
            .expect("cookie")
            .to_owned();
        let html = page.text().await.expect("html");
        println!(
            "confirmation page shows the Notrelix question: {}",
            html.contains("Đăng nhập vào ứng dụng Notrelix trên máy tính này?")
        );
        let confirm = html
            .split("name=\"confirm\" value=\"")
            .nth(1)
            .and_then(|r| r.split('"').next())
            .expect("confirm")
            .to_owned();
        let cancel = format!("{}/cancel", started.url);
        let answer = http
            .post(cancel)
            .header("cookie", cookie)
            .header("content-type", "application/x-www-form-urlencoded")
            .body(format!("confirm={confirm}"))
            .send()
            .await
            .expect("cancel");
        answer
            .headers()
            .get("location")
            .and_then(|v| v.to_str().ok())
            .expect("redirect")
            .to_owned()
    });
    println!("Huỷ redirects to {location}");
    println!(
        "accepted by the pending flow: {:?}",
        handoff.accept(&location)
    );
    println!("a second time: {:?}", handoff.accept(&location));
}

/// Moves a card and edits an item on the desktop, reads both back through a second client (the web's API), changes the
/// same item from that second client, and watches the desktop pick it up. One process, the real backend.
fn board_journey(
    cx: &mut HeadlessAppContext,
    handle: gpui_kit::AnyWindowHandle,
    root: &Entity<AppRoot>,
    runtime: &Arc<Runtime>,
    api: &Api,
    shot: Option<&str>,
) {
    use notrelix_desktop::{board::Step as Dir, item_popup::Op, route::Route};
    use nx_api::{board::Edit, keys};
    pump(cx, |cx| {
        root.read_with(cx, |r, _| matches!(r.account, Some(Account::Ready(_))))
    });
    let shell = root.read_with(cx, |r, _| r.shell.clone()).expect("shell");
    pump(cx, |cx| {
        shell
            .read_with(cx, |s, cx| s.home().and_then(|h| h.read(cx).digest(cx)))
            .is_some()
    });
    let workspace = shell
        .read_with(cx, |s, _| s.workspace())
        .expect("workspace");
    let h = runtime.handle().clone();
    let (email, password) = (
        std::env::var("NX_EMAIL").unwrap_or_else(|_| "demo@notrelix.com".into()),
        std::env::var("NX_PASSWORD").unwrap_or_else(|_| "Notrelix@123".into()),
    );
    // The second client: its own session, the same API the web app calls.
    let other = Api::new(
        &config::api_url(),
        h.clone(),
        Arc::new(Vault::new(Box::new(MemoryStore::default()))),
        Arc::new(nx_api::vault::AlwaysLaunched),
    )
    .expect("api");
    h.block_on(other.login(&email, &password))
        .expect("second client signs in");

    // A board with a card in a lane that has a lane after it.
    let boards = h.block_on(api.boards(workspace)).expect("boards");
    let mut chosen = None;
    for b in &boards {
        let full = h.block_on(api.board(b.id)).expect("board");
        let lanes = full.lanes();
        for (i, lane) in lanes.iter().enumerate() {
            if let (Some(card), true) = (
                lane.cards.first(),
                lanes[i + 1..].iter().any(|l| l.status.is_some()),
            ) {
                chosen = Some((b.id, b.title.clone(), card.id, card.title.clone()));
                break;
            }
        }
        if chosen.is_some() {
            break;
        }
    }
    let (board, board_title, card, card_title) = chosen.expect("a board with a movable card");
    println!("board {board_title} ({board}), card {card_title} ({card})");
    let status_of = |id: Uuid| h.block_on(other.item(id)).expect("item").status;
    let before = status_of(card);

    shell.update(cx, |s, cx| s.go(Route::Board(board), cx));
    let lane_of = |cx: &mut HeadlessAppContext| {
        shell.read_with(cx, |s, cx| {
            s.board().and_then(|b| {
                b.read(cx)
                    .data(cx)
                    .and_then(|d| d.card(card).map(|c| (c.status, c.pending, c.title.clone())))
            })
        })
    };
    pump(cx, |cx| lane_of(cx).is_some());
    cx.update_window(handle, |_, window, cx| window.render_frame(cx))
        .expect("frame");
    if let Some(path) = shot {
        cx.capture_screenshot(handle)
            .expect("shot")
            .save(path.replace(".png", "-board.png"))
            .expect("write");
    }

    // 1. Move the card to the next lane on the desktop.
    let from = lane_of(cx).and_then(|c| c.0);
    shell.update(cx, |s, cx| {
        if let Some(b) = s.board().cloned() {
            b.update(cx, |b, cx| b.step_card(card, Dir::Right, cx));
        }
    });
    println!(
        "desktop: moved {card_title} one lane right (optimistic: status now {:?})",
        lane_of(cx).and_then(|c| c.0)
    );
    pump(cx, |cx| lane_of(cx).is_some_and(|c| !c.1 && c.0 != from));
    let after = status_of(card);
    println!(
        "web API reads the card status: before={before:?} after={after:?} moved={}",
        before != after
    );

    // 2. Edit the item in the popup: title, due date, a comment.
    shell.update(cx, |s, cx| s.go(Route::Item { board, item: card }, cx));
    cx.update_window(handle, |_, window, cx| window.render_frame(cx))
        .expect("frame");
    pump(cx, |cx| {
        shell.read_with(cx, |s, cx| {
            s.popup().is_some_and(|p| !p.read(cx).saving(cx))
        })
    });
    let popup = shell
        .read_with(cx, |s, _| s.popup().cloned())
        .expect("popup");
    let new_title = format!("{card_title} (desktop)");
    let due = chrono::Utc::now() + chrono::Duration::days(3);
    pump(cx, |cx| popup.read_with(cx, |p, cx| !p.saving(cx)));
    popup.update(cx, |p, cx| p.write(Op::Title(new_title.clone()), cx));
    pump(cx, |cx| popup.read_with(cx, |p, cx| !p.saving(cx)));
    popup.update(cx, |p, cx| p.write(Op::Due(Some(due)), cx));
    pump(cx, |cx| popup.read_with(cx, |p, cx| !p.saving(cx)));
    cx.update_window(handle, |_, window, cx| {
        popup.update(cx, |p, cx| {
            p.fill_comment("Cập nhật từ ứng dụng desktop", window, cx);
            p.send_comment(window, cx);
        })
    })
    .expect("window");
    pump(cx, |cx| popup.read_with(cx, |p, cx| !p.saving(cx)));
    // The comment's answer carries no version, so the popup is idle before it lands: wait for it to show on the API.
    let mut comments = Vec::new();
    for _ in 0..100 {
        cx.run_until_parked();
        comments = h.block_on(other.comments(card)).expect("comments");
        if comments
            .iter()
            .any(|c| c.text == "Cập nhật từ ứng dụng desktop")
        {
            break;
        }
        std::thread::sleep(Duration::from_millis(50));
    }
    let item = h.block_on(other.item(card)).expect("item");
    println!(
        "web API reads the item: title={:?} due={:?} comments={:?}",
        item.title,
        item.due,
        comments.iter().map(|c| c.text.as_str()).collect::<Vec<_>>()
    );
    println!(
        "desktop edit persisted: title={} due={} comment={}",
        item.title == new_title,
        item.due.is_some(),
        comments
            .iter()
            .any(|c| c.text == "Cập nhật từ ứng dụng desktop")
    );
    cx.update_window(handle, |_, window, cx| window.render_frame(cx))
        .expect("frame");
    if let Some(path) = shot {
        cx.capture_screenshot(handle)
            .expect("shot")
            .save(path.replace(".png", "-popup.png"))
            .expect("write");
    }

    // 3. Change the item from the other client; the desktop picks it up when its caches are refreshed (what a refocus
    //    or a realtime event does).
    let web_title = format!("{card_title} (web)");
    let version = item.version;
    let new_version = h
        .block_on(other.edit_item(
            card,
            version,
            Edit {
                title: Some(web_title.clone()),
                description: None,
            },
        ))
        .expect("web edit");
    let back = before.unwrap_or_default();
    if before.is_some() {
        h.block_on(other.set_status(card, new_version, back))
            .expect("web status");
    }
    println!("web API: renamed to {web_title:?} and put the status back to {before:?}");
    cx.update(|cx| {
        QueryCache::invalidate(cx, &keys::board_full(workspace, board));
        QueryCache::invalidate(cx, &keys::item(workspace, card));
    });
    pump(cx, |cx| {
        lane_of(cx).is_some_and(|c| c.2 == web_title && c.0 == before)
    });
    let seen = popup.read_with(cx, |p, cx| p.item_title(cx));
    println!(
        "desktop after refetch: card title={:?} status={:?}; popup title={:?}",
        lane_of(cx).map(|c| c.2),
        lane_of(cx).and_then(|c| c.0),
        seen
    );
}

fn main() {
    let step = std::env::args().nth(1).unwrap_or_default();
    let shot = std::env::args().nth(2);
    let runtime = Arc::new(Runtime::start().expect("runtime"));
    let dir = std::env::temp_dir().join("nx-journey");
    std::fs::create_dir_all(&dir).expect("dir");
    let vault = match std::env::var("NOTRELIX_VAULT").as_deref() {
        Ok("file") => Vault::new(Box::new(FileStore(dir.join("refresh-token")))),
        Ok("memory") => Vault::new(Box::new(MemoryStore::default())),
        _ => Vault::keychain(),
    };
    let api = Api::new(
        &config::api_url(),
        runtime.handle().clone(),
        Arc::new(vault),
        Arc::new(FileMarker(dir.join("launched"))),
    )
    .expect("api");

    if step == "native-cancel" {
        native_cancel(&api, &runtime);
        return;
    }
    let mut cx = HeadlessAppContext::with_platform(
        current_platform(true).text_system(),
        Arc::new(nx_ui::NxAssets),
        current_headless_renderer,
    );
    cx.update(nx_ui::init);
    cx.update(QueryCache::install);
    cx.update(|cx| nx_ui::theme::set_dark(std::env::var("NX_DARK").is_ok(), cx));
    // The shell steps open the shell-sized window, nothing is read from or written to the app's own state file.
    let shell_step = matches!(
        step.as_str(),
        "main" | "switch" | "approve" | "palette" | "quick-add" | "board"
    );
    // Every address the app hands to the browser: the journey records it instead of opening one.
    let opened: Rc<RefCell<Vec<String>>> = Rc::default();
    let recorder = opened.clone();
    let (width, height) = if shell_step {
        (1440., 900.)
    } else {
        (960., 640.)
    };
    if step == "board" {
        // This step is about the board, not about signing in: sign in directly, then open the app on that session.
        let (email, password) = (
            std::env::var("NX_EMAIL").unwrap_or_else(|_| "demo@notrelix.com".into()),
            std::env::var("NX_PASSWORD").unwrap_or_else(|_| "Notrelix@123".into()),
        );
        runtime
            .handle()
            .block_on(api.login(&email, &password))
            .expect("sign in");
    }
    let session_api = api.clone();
    let api_for_check = api.clone();
    let (handle, root) = cx
        .update(|cx: &mut App| {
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
                move |window, cx| {
                    let deps = Deps {
                        state_dir: None,
                        open_url: Rc::new(move |url, _| recorder.borrow_mut().push(url.to_owned())),
                        ..Deps::system()
                    };
                    cx.new(|cx| AppRoot::with_deps(api, deps, window, cx))
                },
            )
        })
        .expect("window");
    let root: Entity<AppRoot> = root;

    let on_sign_in =
        |cx: &mut HeadlessAppContext| root.read_with(cx, |r, _| r.sign_in_view().is_some());
    let account_ready = |cx: &mut HeadlessAppContext| {
        root.read_with(cx, |r, _| matches!(r.account, Some(Account::Ready(_))))
    };

    match step.as_str() {
        "signin" => {
            pump(&mut cx, on_sign_in);
            let view = root
                .read_with(&cx, |r, _| r.sign_in_view())
                .expect("sign-in view");
            let (email, password) = (
                std::env::var("NX_EMAIL").unwrap_or_else(|_| "demo@notrelix.com".into()),
                std::env::var("NX_PASSWORD").unwrap_or_else(|_| "Notrelix@123".into()),
            );
            cx.update_window(handle, |_, window, cx| {
                view.update(cx, |v, cx| {
                    v.fill(&email, &password, window, cx);
                    v.submit(window, cx);
                });
            })
            .expect("window");
            pump(&mut cx, |cx| {
                view.read_with(cx, |v, _| {
                    v.form.step == Step::Password || v.form.failure.is_some()
                })
            });
            cx.update_window(handle, |_, window, cx| {
                view.update(cx, |v, cx| v.submit(window, cx))
            })
            .expect("window");
            pump(&mut cx, account_ready);
        }
        "mfa" => {
            pump(&mut cx, on_sign_in);
            let view = root
                .read_with(&cx, |r, _| r.sign_in_view())
                .expect("sign-in view");
            let (email, password) = (
                std::env::var("NX_EMAIL").expect("NX_EMAIL"),
                std::env::var("NX_PASSWORD").expect("NX_PASSWORD"),
            );
            cx.update_window(handle, |_, window, cx| {
                view.update(cx, |v, cx| {
                    v.fill(&email, &password, window, cx);
                    v.submit(window, cx);
                });
            })
            .expect("window");
            pump(&mut cx, |cx| {
                view.read_with(cx, |v, _| {
                    v.form.step == Step::Password || v.form.failure.is_some()
                })
            });
            cx.update_window(handle, |_, window, cx| {
                view.update(cx, |v, cx| v.submit(window, cx))
            })
            .expect("window");
            pump(&mut cx, |cx| {
                view.read_with(cx, |v, _| {
                    v.form.step == Step::Mfa || v.form.failure.is_some()
                })
            });
            if let Ok(code) = std::env::var("NX_CODE") {
                cx.update_window(handle, |_, window, cx| {
                    view.update(cx, |v, cx| {
                        v.fill_code(&code, window, cx);
                        v.submit(window, cx);
                    })
                })
                .expect("window");
                pump(&mut cx, |cx| {
                    account_ready(cx)
                        || view.read_with(cx, |v, _| v.form.failure.is_some() && !v.form.loading)
                });
            }
        }
        "main" | "switch" | "approve" => {
            pump(&mut cx, account_ready);
            let shell = root.read_with(&cx, |r, _| r.shell.clone()).expect("shell");
            let loaded = |cx: &mut HeadlessAppContext| {
                shell.read_with(cx, |s, cx| s.home().and_then(|h| h.read(cx).digest(cx)))
            };
            pump(&mut cx, |cx| loaded(cx).is_some());
            let report = |label: &str, cx: &mut HeadlessAppContext| {
                let (workspace, name) = shell.read_with(cx, |s, cx| {
                    let id = s.workspace().expect("workspace");
                    (id, s.workspace_name(id, cx))
                });
                let (overdue, today, approvals) = loaded(cx).expect("digest");
                println!(
                    "{label}: workspace={name} ({workspace}) overdue={overdue} today={today} approvals={}",
                    approvals.len()
                );
                (workspace, approvals)
            };
            let (first, mut approvals) = report("main", &mut cx);
            match step.as_str() {
                "switch" => {
                    let other = root
                        .read_with(&cx, |r, _| match &r.account {
                            Some(Account::Ready(scope)) => scope
                                .workspaces
                                .iter()
                                .map(|w| w.id)
                                .find(|id| *id != first),
                            _ => None,
                        })
                        .expect("a second workspace");
                    shell.update(&mut cx, |s, cx| s.switch_workspace(other, cx));
                    pump(&mut cx, |cx| {
                        shell.read_with(cx, |s, _| s.workspace()) == Some(other)
                            && loaded(cx).is_some()
                    });
                    report("after switch", &mut cx);
                }
                "approve" => {
                    // The first workspace with something waiting for an answer.
                    let all: Vec<Uuid> = root.read_with(&cx, |r, _| match &r.account {
                        Some(Account::Ready(scope)) => {
                            scope.workspaces.iter().map(|w| w.id).collect()
                        }
                        _ => Vec::new(),
                    });
                    let mut current = first;
                    for id in all {
                        if !approvals.is_empty() {
                            break;
                        }
                        shell.update(&mut cx, |s, cx| s.switch_workspace(id, cx));
                        pump(&mut cx, |cx| {
                            shell.read_with(cx, |s, _| s.workspace()) == Some(id)
                                && loaded(cx).is_some()
                        });
                        (current, approvals) = report("looking", &mut cx);
                    }
                    let request = *approvals
                        .first()
                        .expect("an approval waiting for an answer");
                    let before = runtime
                        .handle()
                        .block_on(api_for_check.home_feed(current))
                        .expect("feed before");
                    println!(
                        "API before: approvals_pending={} request {request} listed={}",
                        before.approvals_pending,
                        before.replies.iter().any(|r| r.id == request)
                    );
                    let home = shell
                        .read_with(&cx, |s, _| s.home().cloned())
                        .expect("home view");
                    home.update(&mut cx, |h, cx| h.decide(request, Decision::Approve, cx));
                    // Optimistic: the card leaves the list before the server answers.
                    let gone = loaded(&mut cx).is_some_and(|(_, _, a)| !a.contains(&request));
                    println!("optimistic update removed the card at once: {gone}");
                    // The mutation settles and refetches; wait for the API to agree.
                    let mut after = None;
                    for _ in 0..200 {
                        cx.run_until_parked();
                        let feed = runtime
                            .handle()
                            .block_on(api_for_check.home_feed(current))
                            .expect("feed after");
                        if !feed.replies.iter().any(|r| r.id == request) {
                            after = Some(feed);
                            break;
                        }
                        std::thread::sleep(Duration::from_millis(100));
                    }
                    let after = after.expect("the API still lists the request after the decision");
                    pump(&mut cx, |cx| {
                        loaded(cx).is_some_and(|(_, _, a)| !a.contains(&request))
                    });
                    println!(
                        "API after: approvals_pending={} request {request} listed=false; the card stays gone after the refetch",
                        after.approvals_pending
                    );
                }
                _ => {}
            }
        }
        "board" => board_journey(
            &mut cx,
            handle,
            &root,
            &runtime,
            &session_api,
            shot.as_deref(),
        ),
        "palette" | "quick-add" => {
            pump(&mut cx, account_ready);
            let shell = root.read_with(&cx, |r, _| r.shell.clone()).expect("shell");
            let home_loaded = |cx: &mut HeadlessAppContext| {
                shell.read_with(cx, |s, cx| s.home().and_then(|h| h.read(cx).digest(cx)))
            };
            pump(&mut cx, |cx| home_loaded(cx).is_some());
            // The shortcuts run through the real keymap and the real action handlers.
            cx.update(|cx| {
                notrelix_desktop::bind_keys(cx);
                notrelix_desktop::register_actions(cx);
                cx.set_global(notrelix_desktop::ApiHandle(session_api.clone()));
                cx.set_global(RootHandle(root.clone()));
            });
            let press = |cx: &mut HeadlessAppContext, key: &'static str| {
                cx.update_window(handle, |_, window, cx| window.press(key, cx))
                    .expect("window");
                cx.run_until_parked();
            };
            if step == "palette" {
                press(&mut cx, "cmd-k");
                pump(&mut cx, |cx| {
                    shell.read_with(cx, |s, _| s.palette().is_some())
                });
                let palette = shell
                    .read_with(&cx, |s, _| s.palette().cloned())
                    .expect("palette");
                let idle = palette.read_with(&cx, |p, cx| p.view(cx));
                println!(
                    "cmd-k opened the palette; before typing it lists: {:?}",
                    idle.groups
                        .iter()
                        .map(|g| format!("{} ({})", g.label, g.rows.len()))
                        .collect::<Vec<_>>()
                );
                let word = std::env::var("NX_TERM").unwrap_or_else(|_| "erp".into());
                cx.update_window(handle, |_, window, cx| {
                    palette.update(cx, |p, cx| p.type_text(&word, window, cx))
                })
                .expect("window");
                let found = |cx: &mut HeadlessAppContext| {
                    palette
                        .read_with(cx, |p, cx| p.view(cx))
                        .rows()
                        .iter()
                        .any(|r| matches!(r.target, Target::Item { .. }))
                };
                pump(&mut cx, |cx| found(cx));
                let view = palette.read_with(&cx, |p, cx| p.view(cx));
                for group in &view.groups {
                    println!(
                        "group {}: {:?}",
                        group.label,
                        group
                            .rows
                            .iter()
                            .map(|r| r.title.as_str())
                            .collect::<Vec<_>>()
                    );
                }
                let rows: Vec<_> = view.rows().into_iter().cloned().collect();
                let want = rows
                    .iter()
                    .position(|r| matches!(r.target, Target::Item { .. }))
                    .expect("an item row");
                for _ in 0..want {
                    press(&mut cx, "down");
                }
                println!(
                    "selected row {} of {} after {want} Down: {:?}",
                    palette.read_with(&cx, |p, _| p.selected()),
                    rows.len(),
                    rows[want].title
                );
                if let Some(path) = &shot {
                    for _ in 0..3 {
                        cx.update_window(handle, |_, window, cx| window.render_frame(cx))
                            .expect("frame");
                        cx.run_until_parked();
                    }
                    let open_path = path.replace(".png", "-open.png");
                    cx.capture_screenshot(handle)
                        .expect("screenshot")
                        .save(&open_path)
                        .expect("write");
                    println!("screenshot (palette open)={open_path}");
                }
                press(&mut cx, "enter");
                pump(&mut cx, |_| !opened.borrow().is_empty());
                println!("Enter opened (no desktop screen): {}", opened.borrow()[0]);
                println!(
                    "palette closed after Enter: {}",
                    shell.read_with(&cx, |s, _| s.palette().is_none())
                );
                // Esc closes without opening anything.
                press(&mut cx, "cmd-k");
                pump(&mut cx, |cx| {
                    shell.read_with(cx, |s, _| s.palette().is_some())
                });
                press(&mut cx, "escape");
                println!(
                    "Esc closed the palette: {}, nothing else opened: {}",
                    shell.read_with(&cx, |s, _| s.palette().is_none()),
                    opened.borrow().len() == 1
                );
            } else {
                let before = home_loaded(&mut cx).expect("digest");
                println!("Home before: overdue={} today={}", before.0, before.1);
                press(&mut cx, "cmd-n");
                pump(&mut cx, |cx| {
                    cx.update(|cx| !cx.windows().is_empty()) && {
                        cx.update(|cx| cx.windows().len()) == 2
                    }
                });
                let (quick_window, quick): (_, Entity<QuickAdd>) = cx
                    .update(|cx| notrelix_desktop::quick_add::current(cx))
                    .expect("the Quick-Add window");
                println!(
                    "cmd-n opened Quick-Add on board {:?}",
                    quick.read_with(&cx, |q, _| q.board())
                );
                let title = format!(
                    "Journey quick add {}",
                    std::time::SystemTime::now()
                        .duration_since(std::time::UNIX_EPOCH)
                        .map(|d| d.as_secs())
                        .unwrap_or(0)
                );
                // The board's lists, statuses and people come from the real API before the form is usable.
                pump(&mut cx, |cx| quick.read_with(cx, |q, cx| q.is_ready(cx)));
                cx.update_window(quick_window, |_, window, cx| {
                    quick.update(cx, |q, cx| {
                        q.fill(&title, "created by the journey", window, cx);
                        q.set_due(Due::Today, cx);
                        q.submit(window, cx);
                    })
                })
                .expect("window");
                pump(&mut cx, |cx| {
                    cx.update(|cx| cx.windows().len()) == 1
                        || quick.read_with(cx, |q, _| q.failure().is_some())
                });
                if let Some(line) = cx
                    .update(|cx| cx.windows().len() == 2)
                    .then(|| quick.read_with(&cx, |q, _| q.failure()))
                    .flatten()
                {
                    println!("creation failed: {line}");
                    std::process::exit(3);
                }
                println!("Quick-Add created the item and closed");
                pump(&mut cx, |cx| {
                    home_loaded(cx).is_some_and(|d| d.1 == before.1 + 1)
                });
                let after = home_loaded(&mut cx).expect("digest");
                println!(
                    "Home after: overdue={} today={} (one more, without a reload)",
                    after.0, after.1
                );
                let workspace = shell
                    .read_with(&cx, |s, _| s.workspace())
                    .expect("workspace");
                let found = runtime
                    .handle()
                    .block_on(api_for_check.command_search(workspace, title.clone()))
                    .expect("search");
                for hit in found.work.iter().filter(|h| h.title == title) {
                    println!(
                        "API search finds {:?} on {:?} status={:?} key={:?}",
                        hit.title, hit.board_name, hit.status, hit.key
                    );
                }
            }
        }
        "reopen" => pump(&mut cx, account_ready),
        "expire" => {
            pump(&mut cx, account_ready);
            session_api.session().expire_access_token();
            root.update(&mut cx, |r, cx| r.load_account(cx));
            pump(&mut cx, |cx| {
                root.read_with(cx, |r, _| {
                    matches!(r.account, Some(Account::Loading)) || r.account.is_none()
                })
            });
            pump(&mut cx, account_ready);
        }
        "drop" => {
            pump(&mut cx, account_ready);
            session_api.session().forget_access_token();
            root.update(&mut cx, |r, cx| r.load_account(cx));
            pump(&mut cx, |cx| {
                root.read_with(cx, |r, _| {
                    matches!(r.account, Some(Account::Loading)) || r.account.is_none()
                })
            });
            pump(&mut cx, account_ready);
        }
        "signout" => {
            pump(&mut cx, account_ready);
            root.update(&mut cx, |r, cx| r.sign_out(cx));
            pump(&mut cx, on_sign_in);
        }
        "after-revoke" => pump(&mut cx, on_sign_in),
        other => {
            eprintln!("unknown step {other:?}");
            std::process::exit(64);
        }
    }

    let (screen, who) = root.read_with(&cx, |r, _| {
        (
            if r.sign_in_view().is_some() {
                "Sign-In"
            } else {
                "signed-in"
            },
            match &r.account {
                Some(Account::Ready(scope)) => format!(
                    "account ready: {} <{}>, {} workspace(s)",
                    scope.user.name,
                    scope.user.email,
                    scope.workspaces.len()
                ),
                Some(Account::Loading) => "account loading".into(),
                Some(Account::Failed(e)) => format!("account failed: {e}"),
                None => "no account".into(),
            },
        )
    });
    println!(
        "step={step} screen={screen} session={:?} {who}",
        session_api.session().snapshot().status
    );
    if let Some(view) = root.read_with(&cx, |r, _| r.sign_in_view()) {
        let (step, failure) = view.read_with(&cx, |v, _| (v.form.step, v.form.failure.clone()));
        println!("sign-in step={step:?} failure={failure:?}");
    }
    println!("snapshot={:?}", session_api.session().snapshot());
    for _ in 0..3 {
        cx.update_window(handle, |_, window, cx| window.render_frame(cx))
            .expect("frame");
        cx.run_until_parked();
    }
    if let Some(path) = shot {
        let image = cx.capture_screenshot(handle).expect("screenshot");
        image.save(&path).expect("write");
        println!("screenshot={path}");
    }
    // `NX_HOLD=<seconds>` keeps the loaded shell alive so its memory can be read from outside.
    if let Some(seconds) = std::env::var("NX_HOLD").ok().and_then(|s| s.parse().ok()) {
        println!("holding pid={}", std::process::id());
        std::thread::sleep(Duration::from_secs(seconds));
    }
}
