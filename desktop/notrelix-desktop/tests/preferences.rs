//! The Shortcuts pane in a headless window: the idle and listening states, a recorded combination (kept, remembered
//! for the system-wide registration and written to disk), each kind of refusal, reset, Esc and the panes that come
//! later. Disk writes are awaited by state, never by time.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, Role, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    copy, hotkeys,
    preferences::{Pane, Prefs},
    shortcuts::{self, Chord, Slot},
};
use std::{path::PathBuf, time::Duration};

fn open(cx: &mut TestAppContext, name: &str) -> (AnyWindowHandle, Entity<Prefs>, PathBuf) {
    cx.executor().allow_parking();
    cx.update(nx_ui::init);
    let dir = std::env::temp_dir().join(format!("nx-prefs-test-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&dir);
    std::fs::create_dir_all(&dir).expect("dir");
    let state = dir.clone();
    let (handle, view) = cx.update(|cx| {
        gpui_kit::open_window(
            WindowOptions {
                window_bounds: Some(WindowBounds::Windowed(Bounds {
                    origin: point(px(0.), px(0.)),
                    size: size(px(900.), px(640.)),
                })),
                ..Default::default()
            },
            cx,
            move |window, cx| cx.new(|cx| Prefs::new(Pane::Shortcuts, Some(state), window, cx)),
        )
        .expect("window")
    });
    frame(cx, handle);
    (handle, view, dir)
}

fn frame(cx: &mut TestAppContext, handle: AnyWindowHandle) {
    cx.run_until_parked();
    cx.update_window(handle, |_, window, cx| window.render_frame(cx))
        .expect("window");
}

fn click(cx: &mut TestAppContext, handle: AnyWindowHandle, id: impl Into<gpui_kit::ElementId>) {
    let id = id.into();
    frame(cx, handle);
    cx.update_window(handle, |_, window, cx| {
        window.click(id, cx);
    })
    .expect("window");
    frame(cx, handle);
}

fn press(cx: &mut TestAppContext, handle: AnyWindowHandle, key: &str) {
    cx.update_window(handle, |_, window, cx| window.press(key, cx))
        .expect("window");
    // The listener hands the key on through `defer`.
    frame(cx, handle);
    frame(cx, handle);
}

fn label_of(cx: &mut TestAppContext, handle: AnyWindowHandle, id: (&'static str, usize)) -> bool {
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| window.try_find(id).is_some())
        .expect("window")
}

fn chord(text: &str) -> Chord {
    Chord::parse(text).expect("a chord")
}

fn wait_for_file(
    cx: &mut TestAppContext,
    handle: AnyWindowHandle,
    dir: &std::path::Path,
    slot: Slot,
    want: &Chord,
) {
    for _ in 0..2000 {
        cx.executor().advance_clock(Duration::from_millis(10));
        frame(cx, handle);
        if shortcuts::load(dir).get(slot) == want {
            return;
        }
        std::thread::sleep(Duration::from_millis(2));
    }
    panic!("shortcuts.json never held the new chord");
}

#[gpui_kit::test]
fn idle_shows_the_two_global_chords_and_the_apps_own(cx: &mut TestAppContext) {
    let (handle, view, _) = open(cx, "idle");
    assert_eq!(view.read_with(cx, |p, _| p.pane()), Pane::Shortcuts);
    assert_eq!(view.read_with(cx, |p, _| p.recording()), None);
    assert!(label_of(cx, handle, ("sc-kbd", Slot::QuickAdd.index())));
    assert!(label_of(cx, handle, ("sc-kbd", Slot::OpenApp.index())));
    // The app's own shortcuts are rows without a field: nothing there can listen.
    assert!(!label_of(cx, handle, ("sc-kbd", 2)));
    assert!(!label_of(cx, handle, ("sc-message", 0)));
}

#[gpui_kit::test]
fn clicking_a_field_listens_and_esc_stops_without_a_change(cx: &mut TestAppContext) {
    let (handle, view, dir) = open(cx, "esc");
    click(cx, handle, ("sc-kbd", Slot::QuickAdd.index()));
    assert_eq!(
        view.read_with(cx, |p, _| p.recording()),
        Some(Slot::QuickAdd)
    );
    assert!(
        label_of(cx, handle, ("sc-cancel", Slot::QuickAdd.index())),
        "a cancel button replaces reset"
    );
    assert!(!label_of(cx, handle, ("sc-reset", Slot::QuickAdd.index())));

    press(cx, handle, "escape");

    assert_eq!(
        view.read_with(cx, |p, _| p.recording()),
        None,
        "Esc stops listening"
    );
    assert!(label_of(cx, handle, ("sc-reset", Slot::QuickAdd.index())));
    assert_eq!(
        view.read_with(cx, |p, _| p.bindings().get(Slot::QuickAdd).clone()),
        Slot::QuickAdd.default_chord()
    );
    assert!(!dir.join("shortcuts.json").exists(), "nothing was written");
}

#[gpui_kit::test]
fn a_recorded_chord_is_kept_registered_and_written_to_disk(cx: &mut TestAppContext) {
    let (handle, view, dir) = open(cx, "record");
    click(cx, handle, ("sc-kbd", Slot::QuickAdd.index()));
    // A modifier alone is not a combination: the field keeps listening.
    press(cx, handle, "ctrl");
    assert_eq!(
        view.read_with(cx, |p, _| p.recording()),
        Some(Slot::QuickAdd)
    );

    press(cx, handle, "ctrl-alt-j");

    let wanted = chord("ctrl+alt+j");
    assert_eq!(view.read_with(cx, |p, _| p.recording()), None);
    assert_eq!(
        view.read_with(cx, |p, _| p.bindings().get(Slot::QuickAdd).clone()),
        wanted
    );
    assert_eq!(
        cx.update(|cx| hotkeys::bindings(cx).get(Slot::QuickAdd).clone()),
        wanted,
        "the system-wide registration follows at once"
    );
    wait_for_file(cx, handle, &dir, Slot::QuickAdd, &wanted);
    assert_eq!(
        shortcuts::load(&dir).get(Slot::OpenApp),
        &Slot::OpenApp.default_chord()
    );
}

#[gpui_kit::test]
fn a_refused_chord_names_the_reason_and_keeps_listening(cx: &mut TestAppContext) {
    let (handle, view, dir) = open(cx, "refuse");
    click(cx, handle, ("sc-kbd", Slot::QuickAdd.index()));

    // One of the app's own shortcuts.
    press(cx, handle, "cmd-k");
    let message = view.read_with(cx, |p, _| p.message().cloned());
    let (slot, line) = message.expect("a refusal");
    assert_eq!(slot, Slot::QuickAdd);
    assert!(line.contains("Tìm kiếm") || line.contains("“"), "{line}");
    assert!(label_of(cx, handle, ("sc-message", Slot::QuickAdd.index())));
    assert_eq!(
        view.read_with(cx, |p, _| p.recording()),
        Some(Slot::QuickAdd),
        "the field keeps listening"
    );

    // The other global shortcut.
    press(cx, handle, "ctrl-alt-o");
    let (_, line) = view
        .read_with(cx, |p, _| p.message().cloned())
        .expect("a refusal");
    assert!(line.starts_with("Tổ hợp này đang dùng"), "{line}");

    // macOS keeps this one.
    press(cx, handle, "cmd-space");
    let (_, line) = view
        .read_with(cx, |p, _| p.message().cloned())
        .expect("a refusal");
    assert!(line.starts_with("macOS đang giữ"), "{line}");

    // A plain key has no modifier.
    press(cx, handle, "j");
    let (_, line) = view
        .read_with(cx, |p, _| p.message().cloned())
        .expect("a refusal");
    assert_eq!(line, copy::SC_NEEDS_MODIFIER);

    assert_eq!(
        view.read_with(cx, |p, _| p.bindings().get(Slot::QuickAdd).clone()),
        Slot::QuickAdd.default_chord()
    );
    assert!(
        !dir.join("shortcuts.json").exists(),
        "a refused chord is never written"
    );
}

#[gpui_kit::test]
fn reset_puts_the_default_back_and_writes_it(cx: &mut TestAppContext) {
    let (handle, view, dir) = open(cx, "reset");
    click(cx, handle, ("sc-kbd", Slot::OpenApp.index()));
    press(cx, handle, "ctrl-alt-j");
    let changed = chord("ctrl+alt+j");
    wait_for_file(cx, handle, &dir, Slot::OpenApp, &changed);

    click(cx, handle, ("sc-reset", Slot::OpenApp.index()));

    let default = Slot::OpenApp.default_chord();
    assert_eq!(
        view.read_with(cx, |p, _| p.bindings().get(Slot::OpenApp).clone()),
        default
    );
    assert_eq!(
        cx.update(|cx| hotkeys::bindings(cx).get(Slot::OpenApp).clone()),
        default
    );
    wait_for_file(cx, handle, &dir, Slot::OpenApp, &default);
}

#[gpui_kit::test]
fn a_failed_write_says_so_under_the_row(cx: &mut TestAppContext) {
    let (handle, view, dir) = open(cx, "write-fails");
    // A file where the directory should be: the write cannot succeed.
    std::fs::remove_dir_all(&dir).expect("remove");
    std::fs::write(&dir, b"not a directory").expect("file");
    click(cx, handle, ("sc-kbd", Slot::QuickAdd.index()));
    press(cx, handle, "ctrl-alt-j");

    for _ in 0..2000 {
        cx.executor().advance_clock(Duration::from_millis(10));
        frame(cx, handle);
        if view.read_with(cx, |p, _| p.message().is_some()) {
            break;
        }
        std::thread::sleep(Duration::from_millis(2));
    }
    let (slot, line) = view
        .read_with(cx, |p, _| p.message().cloned())
        .expect("a message");
    assert_eq!(
        (slot, line.as_str()),
        (Slot::QuickAdd, copy::SC_SAVE_FAILED)
    );
    let _ = std::fs::remove_file(&dir);
}

#[gpui_kit::test]
fn the_panes_that_come_later_say_so_and_the_tab_switches_back(cx: &mut TestAppContext) {
    let (handle, view, _) = open(cx, "later");
    click(cx, handle, ("prefs-tab", Pane::General as usize));
    assert_eq!(view.read_with(cx, |p, _| p.pane()), Pane::General);
    frame(cx, handle);
    cx.update_window(handle, |_, window, _| {
        let note = window.find_by_label(copy::PREFS_LATER);
        assert_eq!(note.role(), Some(Role::Status));
    })
    .expect("window");

    click(cx, handle, ("prefs-tab", Pane::Shortcuts as usize));
    assert_eq!(view.read_with(cx, |p, _| p.pane()), Pane::Shortcuts);
    assert!(label_of(cx, handle, ("sc-kbd", Slot::QuickAdd.index())));
}

#[gpui_kit::test]
fn opening_again_brings_the_window_forward_on_the_asked_pane(cx: &mut TestAppContext) {
    cx.executor().allow_parking();
    cx.update(nx_ui::init);
    cx.update(|cx| notrelix_desktop::preferences::open(Pane::General, None, cx));
    assert_eq!(cx.update(|cx| cx.windows().len()), 1);

    cx.update(|cx| notrelix_desktop::preferences::open(Pane::Shortcuts, None, cx));

    assert_eq!(cx.update(|cx| cx.windows().len()), 1, "no second window");
    let handle = cx.update(|cx| cx.windows()[0]);
    frame(cx, handle);
    assert!(
        label_of(cx, handle, ("sc-kbd", Slot::QuickAdd.index())),
        "the Shortcuts pane is shown"
    );
}
