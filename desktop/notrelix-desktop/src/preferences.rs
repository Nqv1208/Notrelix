//! The Preferences window, as far as its Shortcuts pane needs: the toolbar of panes and the pane that lists the two
//! system-wide shortcuts (rebindable) and the app's own (read only). The other panes arrive with their own phases.
//!
//! Rebinding: click the field (or focus it and press Enter), press the new combination. Esc or "Huỷ" cancels. A
//! combination that collides is refused with the reason and the field keeps listening. A good one is registered with
//! the OS at once and written to `shortcuts.json` off the UI thread.
use crate::{
    Bridge, copy, hotkeys,
    shortcuts::{self, Bindings, Chord, Slot},
};
use gpui_kit::{
    AnyElement, AnyWindowHandle, App, AppContext, Bounds, Context, Entity, FontWeight, Global,
    InteractiveElement, IntoElement, Keystroke, ParentElement, Render, Role, SharedString,
    StatefulInteractiveElement, Styled, Subscription, TitlebarOptions, Window, WindowBounds,
    WindowOptions, base::TestSupportExt, div, point, prelude::FluentBuilder, px, size,
};
use nx_ui::{Button, Theme, focus_ring, icon, inset_line};
use std::path::PathBuf;

pub const WIDTH: f32 = 900.;
pub const HEIGHT: f32 = 640.;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Pane {
    General,
    Notifications,
    Shortcuts,
    Updates,
    Account,
}

impl Pane {
    const ALL: [Pane; 5] = [
        Self::General,
        Self::Notifications,
        Self::Shortcuts,
        Self::Updates,
        Self::Account,
    ];

    fn label(self) -> &'static str {
        match self {
            Self::General => copy::PREFS_GENERAL,
            Self::Notifications => copy::PREFS_NOTIFICATIONS,
            Self::Shortcuts => copy::PREFS_SHORTCUTS,
            Self::Updates => copy::PREFS_UPDATES,
            Self::Account => copy::PREFS_ACCOUNT,
        }
    }

    fn icon(self) -> &'static str {
        match self {
            Self::General => "sun",
            Self::Notifications => "bell",
            Self::Shortcuts => "keyboard",
            Self::Updates => "download",
            Self::Account => "user",
        }
    }
}

#[derive(Default)]
struct OpenWindow(Option<(AnyWindowHandle, Entity<Prefs>)>);

impl Global for OpenWindow {}

/// Opens Preferences on `pane`, or brings the open window forward and shows that pane.
pub fn open(pane: Pane, state_dir: Option<PathBuf>, cx: &mut App) {
    if let Some((handle, prefs)) = cx.try_global::<OpenWindow>().and_then(|w| w.0.clone())
        && handle
            .update(cx, |_, window, cx| {
                prefs.update(cx, |p, cx| p.show(pane, cx));
                window.activate_window();
            })
            .is_ok()
    {
        cx.activate(true);
        return;
    }
    let options = WindowOptions {
        window_bounds: Some(WindowBounds::Windowed(Bounds::centered(
            None,
            size(px(WIDTH), px(HEIGHT)),
            cx,
        ))),
        titlebar: Some(TitlebarOptions {
            title: Some(copy::PREFS_NAV_LABEL.into()),
            appears_transparent: true,
            traffic_light_position: Some(point(px(14.), px(19.))),
        }),
        is_resizable: false,
        is_minimizable: false,
        ..Default::default()
    };
    let opened = gpui_kit::open_window(options, cx, move |window, cx| {
        nx_ui::theme::follow_system(window, cx);
        cx.new(|cx| Prefs::new(pane, state_dir, window, cx))
    });
    match opened {
        Ok((handle, prefs)) => {
            cx.set_global(OpenWindow(Some((handle, prefs))));
            cx.activate(true);
        }
        Err(error) => eprintln!("notrelix: cannot open Preferences: {error}"),
    }
}

pub struct Prefs {
    pane: Pane,
    dir: Option<PathBuf>,
    bindings: Bindings,
    /// The slot whose field is listening for a combination.
    recording: Option<Slot>,
    /// What went wrong with the last attempt, under its row.
    message: Option<(Slot, String)>,
    listener: Option<Subscription>,
    _subscriptions: Vec<Subscription>,
}

impl Prefs {
    pub fn new(
        pane: Pane,
        dir: Option<PathBuf>,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Self {
        // Listening ends when the window loses the focus: the pressed keys would go elsewhere.
        let activation = cx.observe_window_activation(window, |this, window, cx| {
            if !window.is_window_active() {
                this.cancel(cx);
            }
        });
        Self {
            pane,
            dir,
            bindings: hotkeys::bindings(cx),
            recording: None,
            message: None,
            listener: None,
            _subscriptions: vec![activation],
        }
    }

    pub fn pane(&self) -> Pane {
        self.pane
    }

    pub fn recording(&self) -> Option<Slot> {
        self.recording
    }

    pub fn message(&self) -> Option<&(Slot, String)> {
        self.message.as_ref()
    }

    pub fn bindings(&self) -> &Bindings {
        &self.bindings
    }

    pub fn show(&mut self, pane: Pane, cx: &mut Context<Self>) {
        self.cancel(cx);
        self.pane = pane;
        cx.notify();
    }

    /// Starts listening for the new combination of `slot`.
    pub fn listen(&mut self, slot: Slot, cx: &mut Context<Self>) {
        self.cancel(cx);
        self.message = None;
        self.recording = Some(slot);
        // The OS would take a pressed chord before this window saw it.
        hotkeys::pause(cx);
        let this = cx.weak_entity();
        // Every key goes to the field while it listens: ⌘K or Esc must not also run their own action.
        self.listener = Some(cx.intercept_keystrokes(move |event, _, cx| {
            cx.stop_propagation();
            let keystroke = event.keystroke.clone();
            let this = this.clone();
            cx.defer(move |cx| {
                this.update(cx, |prefs, cx| prefs.press(&keystroke, cx))
                    .ok();
            });
        }));
        cx.notify();
    }

    /// Stops listening and puts the OS registrations back.
    pub fn cancel(&mut self, cx: &mut Context<Self>) {
        if self.recording.take().is_some() {
            self.listener = None;
            hotkeys::resume(cx);
            cx.notify();
        }
    }

    /// A key was pressed while a field listens.
    pub fn press(&mut self, keystroke: &Keystroke, cx: &mut Context<Self>) {
        let Some(slot) = self.recording else {
            return;
        };
        if keystroke.key == "escape" && !keystroke.modifiers.modified() {
            self.cancel(cx);
            return;
        }
        // A modifier on its own is not a combination yet: keep listening.
        let Some(chord) = Chord::from_keystroke(keystroke) else {
            return;
        };
        match shortcuts::check(&chord, slot, &self.bindings) {
            Err(conflict) => {
                self.message = Some((slot, conflict.line()));
                cx.notify();
            }
            Ok(()) => self.assign(slot, chord, cx),
        }
    }

    fn assign(&mut self, slot: Slot, chord: Chord, cx: &mut Context<Self>) {
        self.cancel(cx);
        match hotkeys::set(cx, slot, chord.clone()) {
            Ok(()) => {
                self.bindings.set(slot, chord);
                self.message = None;
                self.persist(slot, cx);
            }
            Err(_) => self.message = Some((slot, copy::SC_REFUSED.to_owned())),
        }
        cx.notify();
    }

    /// "Đặt lại": the slot goes back to its default combination.
    pub fn reset(&mut self, slot: Slot, cx: &mut Context<Self>) {
        self.cancel(cx);
        let default = slot.default_chord();
        if self.bindings.get(slot) != &default {
            match shortcuts::check(&default, slot, &self.bindings) {
                Ok(()) => self.assign(slot, default, cx),
                Err(conflict) => {
                    self.message = Some((slot, conflict.line()));
                    cx.notify();
                }
            }
        }
    }

    /// Writes the bindings through the tokio bridge (or the background executor where there is none).
    fn persist(&mut self, slot: Slot, cx: &mut Context<Self>) {
        let Some(dir) = self.dir.clone() else {
            return;
        };
        let bindings = self.bindings.clone();
        let handle = cx.try_global::<Bridge>().map(|b| b.0.handle().clone());
        cx.spawn(async move |this, cx| {
            let saved = match handle {
                Some(handle) => handle
                    .spawn_blocking(move || shortcuts::save(&dir, &bindings))
                    .await
                    .map_err(std::io::Error::other)
                    .and_then(|r| r),
                None => {
                    cx.background_executor()
                        .spawn(async move { shortcuts::save(&dir, &bindings) })
                        .await
                }
            };
            if saved.is_err() {
                this.update(cx, |this, cx| {
                    this.message = Some((slot, copy::SC_SAVE_FAILED.to_owned()));
                    cx.notify();
                })
                .ok();
            }
        })
        .detach();
    }

    // ─── Drawing ───────────────────────────────────────────────────────────────────────────────────────────

    fn toolbar(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        div()
            .id("prefs-toolbar")
            .flex()
            .flex_col()
            .items_center()
            .flex_none()
            .h(px(104.))
            .pt(px(10.))
            .bg(t.page())
            .border_b_1()
            .border_color(t.line())
            .child(
                div()
                    .h(px(24.))
                    .line_height(px(24.))
                    .text_size(px(13.))
                    .font_weight(FontWeight::SEMIBOLD)
                    .child(self.pane.label()),
            )
            .child(
                div()
                    .id("prefs-nav")
                    .role(Role::Navigation)
                    .aria_label(copy::PREFS_NAV_LABEL)
                    .flex()
                    .gap(px(6.))
                    .mt(px(8.))
                    .children(Pane::ALL.into_iter().map(|pane| {
                        let on = pane == self.pane;
                        div()
                            .id(("prefs-tab", pane as usize))
                            .role(Role::Tab)
                            .aria_label(pane.label())
                            .aria_selected(on)
                            .test_support()
                            .flex()
                            .flex_col()
                            .items_center()
                            .justify_center()
                            .gap(px(4.))
                            .w(px(78.))
                            .h(px(54.))
                            .rounded(px(9.))
                            .text_size(px(11.5))
                            .font_weight(if on {
                                FontWeight::SEMIBOLD
                            } else {
                                FontWeight::MEDIUM
                            })
                            .text_color(if on { t.accent_ink() } else { t.muted() })
                            .when(on, |d| d.bg(t.selected()))
                            .when(!on, |d| d.hover(move |s| s.bg(t.hover())))
                            .cursor_pointer()
                            .tab_index(0)
                            .focus_visible(move |s| s.shadow(vec![focus_ring(t.ring())]))
                            .on_click(cx.listener(move |this, _, _, cx| this.show(pane, cx)))
                            .child(icon(
                                pane.icon(),
                                20.,
                                if on { t.accent_ink() } else { t.muted() },
                            ))
                            .child(pane.label())
                    })),
            )
            .into_any_element()
    }

    fn heading(t: Theme, text: &'static str) -> impl IntoElement {
        div()
            .flex()
            .items_center()
            .h(px(22.))
            .px(px(4.))
            .mb(px(8.))
            .text_size(px(13.))
            .line_height(px(18.))
            .font_weight(FontWeight::SEMIBOLD)
            .text_color(t.muted())
            .child(text)
    }

    fn panel(t: Theme) -> gpui_kit::Div {
        div()
            .flex()
            .flex_col()
            .overflow_hidden()
            .rounded(px(12.))
            .border_1()
            .border_color(t.line())
            .bg(t.surface())
    }

    /// The thin line between two rows, inset on the left like the board's.
    fn separator(t: Theme) -> gpui_kit::Div {
        div()
            .absolute()
            .top_0()
            .left(px(18.))
            .right_0()
            .h(px(1.))
            .bg(t.line())
    }

    fn global_row(&self, t: Theme, slot: Slot, first: bool, cx: &mut Context<Self>) -> AnyElement {
        let listening = self.recording == Some(slot);
        let chord = self.bindings.get(slot).glyphs();
        let label = SharedString::from(format!("{} {}", copy::PREFS_SHORTCUTS, slot.label()));
        let message = self
            .message
            .as_ref()
            .filter(|(s, _)| *s == slot)
            .map(|(_, line)| SharedString::from(line.clone()));
        let help = (slot == Slot::QuickAdd).then_some(copy::SC_QUICK_ADD_HELP);
        div()
            .id(("sc-row", slot.index()))
            .relative()
            .flex()
            .items_center()
            .justify_between()
            .gap(px(24.))
            .min_h(px(56.))
            .px(px(18.))
            .py(px(10.))
            .when(!first, |d| d.child(Self::separator(t)))
            .child(
                div()
                    .flex()
                    .flex_col()
                    .child(
                        div()
                            .text_size(px(13.5))
                            .line_height(px(20.))
                            .font_weight(FontWeight::MEDIUM)
                            .child(slot.label()),
                    )
                    .when_some(help, |d, help| {
                        d.child(
                            div()
                                .text_size(px(12.5))
                                .line_height(px(18.))
                                .text_color(t.muted())
                                .child(help),
                        )
                    })
                    .when_some(message, |d, line| {
                        d.child(
                            div()
                                .id(("sc-message", slot.index()))
                                .role(Role::Alert)
                                .aria_label(line.clone())
                                .test_support()
                                .text_size(px(12.5))
                                .line_height(px(18.))
                                .text_color(t.danger())
                                .child(line),
                        )
                    }),
            )
            .child(
                div()
                    .flex()
                    .items_center()
                    .gap(px(10.))
                    .child(
                        div()
                            .id(("sc-kbd", slot.index()))
                            .role(Role::TextInput)
                            .aria_label(label)
                            .test_support()
                            .flex()
                            .items_center()
                            .justify_center()
                            .h(px(32.))
                            .min_w(px(120.))
                            .px(px(12.))
                            .rounded(px(8.))
                            .bg(t.surface())
                            .cursor_pointer()
                            .tab_index(0)
                            .shadow(vec![if listening {
                                gpui_kit::BoxShadow {
                                    spread_radius: px(2.),
                                    ..inset_line(t.accent())
                                }
                            } else {
                                inset_line(t.line_strong())
                            }])
                            .focus_visible(move |s| s.shadow(vec![focus_ring(t.ring())]))
                            .when(listening, |d| {
                                d.text_size(px(13.))
                                    .font_weight(FontWeight::MEDIUM)
                                    .text_color(t.accent_ink())
                            })
                            .when(!listening, |d| d.text_size(px(14.)))
                            .on_click(cx.listener(move |this, _, _, cx| this.listen(slot, cx)))
                            .child(if listening {
                                copy::SC_RECORDING.to_owned()
                            } else {
                                chord
                            }),
                    )
                    .child(if listening {
                        Button::new(
                            ("sc-cancel", slot.index()),
                            crate::home_catalog::LIST_ADD_CANCEL,
                        )
                        .ghost()
                        .small()
                        .on_click(cx.listener(|this, _, _, cx| this.cancel(cx)))
                    } else {
                        Button::new(("sc-reset", slot.index()), copy::SC_RESET)
                            .ghost()
                            .small()
                            .on_click(cx.listener(move |this, _, _, cx| this.reset(slot, cx)))
                    }),
            )
            .into_any_element()
    }

    fn app_row(t: Theme, index: usize, label: &'static str, keys: String) -> AnyElement {
        div()
            .id(("sc-app-row", index))
            .relative()
            .flex()
            .items_center()
            .justify_between()
            .gap(px(24.))
            .min_h(px(44.))
            .px(px(18.))
            .py(px(10.))
            .when(index > 0, |d| d.child(Self::separator(t)))
            .child(div().text_size(px(13.5)).line_height(px(20.)).child(label))
            .child(
                div()
                    .text_size(px(13.5))
                    .text_color(t.muted())
                    .child(SharedString::from(keys)),
            )
            .into_any_element()
    }

    fn shortcuts_pane(&self, t: Theme, cx: &mut Context<Self>) -> AnyElement {
        let all = shortcuts::app_shortcuts();
        let keys = |label: &str| {
            all.iter()
                .find(|(name, _)| *name == label)
                .map(|(_, chord)| chord.glyphs())
                .unwrap_or_default()
        };
        let in_app: Vec<(&'static str, String)> = vec![
            (copy::SC_OPEN_PALETTE, keys(copy::SC_OPEN_PALETTE)),
            (copy::SC_NEW_ITEM, keys(copy::SC_NEW_ITEM)),
            (copy::SC_NEW_WINDOW, keys(copy::SC_NEW_WINDOW)),
            (copy::SC_SWITCH_WORKSPACE, copy::SC_SWITCH_RANGE.to_owned()),
            (copy::SC_GO_INBOX, keys(copy::SC_GO_INBOX)),
        ];
        div()
            .id("shortcuts-pane")
            .flex()
            .flex_col()
            .child(Self::heading(t, copy::SC_SECTION_GLOBAL))
            .child(
                Self::panel(t).children(
                    Slot::ALL
                        .into_iter()
                        .enumerate()
                        .map(|(i, slot)| self.global_row(t, slot, i == 0, cx)),
                ),
            )
            .child(div().h(px(24.)))
            .child(Self::heading(t, copy::SC_SECTION_APP))
            .child(
                Self::panel(t).children(
                    in_app
                        .into_iter()
                        .enumerate()
                        .map(|(i, (label, chord))| Self::app_row(t, i, label, chord)),
                ),
            )
            .into_any_element()
    }
}

impl Render for Prefs {
    fn render(&mut self, _: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let t = Theme::of(cx);
        let body = match self.pane {
            Pane::Shortcuts => self.shortcuts_pane(t, cx),
            _ => div()
                .id("prefs-later")
                .role(Role::Status)
                .aria_label(copy::PREFS_LATER)
                .test_support()
                .text_color(t.muted())
                .child(copy::PREFS_LATER)
                .into_any_element(),
        };
        div()
            .id("preferences")
            .size_full()
            .flex()
            .flex_col()
            .bg(t.canvas())
            .text_color(t.text())
            .font_family(nx_ui::FONT_SANS)
            .text_size(px(13.))
            .line_height(px(18.))
            .child(self.toolbar(t, cx))
            .child(
                div()
                    .id("prefs-main")
                    .flex_1()
                    .min_h_0()
                    .px(px(40.))
                    .py(px(28.))
                    .overflow_y_scroll()
                    .child(body),
            )
    }
}
