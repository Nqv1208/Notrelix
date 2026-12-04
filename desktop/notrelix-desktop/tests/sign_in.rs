//! UI tests of the Sign-In screen in a headless GPUI window: every state the board and the flow draw, the keyboard,
//! and what the user sees. The backend is scripted, so no test depends on a network or on elapsed time.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, Role, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    catalog, config, copy,
    fixtures::{FLOW_ID, Scripted},
    sign_in::{Failure, SignInView, Step, Via},
};
use nx_api::{
    ApiError, ErrorKind, LoginOutcome, NativeStart, Provider, Secret, SignInMethod,
    native_flow::FLOW_TIMEOUT,
};
use std::rc::Rc;

fn open(
    cx: &mut TestAppContext,
    backend: Scripted,
    notice: Option<&'static str>,
) -> (AnyWindowHandle, Entity<SignInView>, Scripted) {
    cx.update(nx_ui::init);
    let spy = backend.clone();
    let backend = Rc::new(backend);
    let (handle, view) = cx.update(|cx| {
        gpui_kit::open_window(
            WindowOptions {
                window_bounds: Some(WindowBounds::Windowed(Bounds {
                    origin: point(px(0.), px(0.)),
                    size: size(px(960.), px(640.)),
                })),
                ..Default::default()
            },
            cx,
            move |window, cx| cx.new(|cx| SignInView::new(backend, notice, window, cx)),
        )
        .expect("window")
    });
    settle(cx, handle);
    (handle, view, spy)
}

/// Lets scripted answers arrive and draws the result.
fn settle(cx: &mut TestAppContext, handle: AnyWindowHandle) {
    cx.run_until_parked();
    cx.update_window(handle, |_, window, cx| window.render_frame(cx))
        .expect("window");
    cx.run_until_parked();
}

fn type_email(cx: &mut TestAppContext, handle: AnyWindowHandle, text: &str) {
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        window.click("sign-in-email", cx);
        window.input(text, cx);
    })
    .expect("window");
}

fn press(cx: &mut TestAppContext, handle: AnyWindowHandle, key: &str) {
    cx.update_window(handle, |_, window, cx| window.press(key, cx))
        .expect("window");
    settle(cx, handle);
}

fn has_alert(cx: &mut TestAppContext, handle: AnyWindowHandle, message: &str) -> bool {
    cx.update_window(handle, |_, window, _| {
        window
            .try_find_by_label(message)
            .is_some_and(|node| node.role() == Some(Role::Alert))
    })
    .expect("window")
}

fn on_password_step(cx: &mut TestAppContext, view: &Entity<SignInView>) -> bool {
    view.read_with(cx, |v, _| v.form.step == Step::Password)
}

fn to_password_step(cx: &mut TestAppContext, handle: AnyWindowHandle, view: &Entity<SignInView>) {
    type_email(cx, handle, "nguyenthuha@minhan.vn");
    press(cx, handle, "enter");
    assert!(on_password_step(cx, view));
}

#[gpui_kit::test]
fn the_email_step_matches_the_board_layout(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), None);
    cx.update_window(handle, |_, window, _| {
        let field = window.find("sign-in-email").bounds();
        let submit = window.find("sign-in-submit").bounds();
        // Board: the right column starts at x 420, content 64px in; field 40px, button 42px, 14px apart.
        assert_eq!((field.origin.x, field.size.width), (px(484.), px(412.)));
        assert_eq!(field.size.height, px(40.));
        assert_eq!((submit.origin.x, submit.size.width), (px(484.), px(412.)));
        assert_eq!(submit.size.height, px(42.));
        assert_eq!(
            submit.origin.y - (field.origin.y + field.size.height),
            px(14.)
        );
        assert_eq!(field.origin.y, px(200.));
        assert_eq!(submit.origin.y, px(254.));
    })
    .expect("window");
}

#[gpui_kit::test]
fn the_controls_have_roles_and_labels(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), None);
    cx.update_window(handle, |_, window, _| {
        assert_eq!(
            window.find_by_label(catalog::EMAIL_CONTINUE).role(),
            Some(Role::Button)
        );
        assert_eq!(window.find("sign-in-mark").role(), Some(Role::Image));
        window.find_by_label(catalog::EMAIL_LABEL);
    })
    .expect("window");
}

#[gpui_kit::test]
fn typing_an_email_and_pressing_enter_asks_the_backend_then_shows_the_password(
    cx: &mut TestAppContext,
) {
    let (handle, view, spy) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "nguyenthuha@minhan.vn");
    press(cx, handle, "enter");

    assert_eq!(*spy.calls.borrow(), ["identify:nguyenthuha@minhan.vn"]);
    assert!(on_password_step(cx, &view));
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::PASSWORD_SIGN_IN);
        window.find_by_label(catalog::PASSWORD_LABEL);
        window.find_by_label(catalog::PASSWORD_CHANGE_LABEL);
    })
    .expect("window");
}

#[gpui_kit::test]
fn the_primary_button_submits_like_enter(cx: &mut TestAppContext) {
    let (handle, view, spy) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "an@minhan.vn");
    cx.update_window(handle, |_, window, cx| window.click("sign-in-submit", cx))
        .expect("window");
    settle(cx, handle);
    assert_eq!(*spy.calls.borrow(), ["identify:an@minhan.vn"]);
    assert!(on_password_step(cx, &view));
}

#[gpui_kit::test]
fn every_action_is_reachable_from_the_keyboard(cx: &mut TestAppContext) {
    let (handle, view, spy) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "an@minhan.vn");
    // Space in the field would type a space; on the button it presses it. So Tab must have moved focus there.
    press(cx, handle, "tab");
    press(cx, handle, "space");
    assert_eq!(*spy.calls.borrow(), ["identify:an@minhan.vn"]);
    assert!(on_password_step(cx, &view));
}

#[gpui_kit::test]
fn an_invalid_email_shows_its_error_and_calls_nothing(cx: &mut TestAppContext) {
    let (handle, _, spy) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "nguyenthuha@");
    press(cx, handle, "enter");
    assert!(has_alert(cx, handle, &Failure::InvalidEmail.message()));
    assert!(spy.calls.borrow().is_empty());
}

#[gpui_kit::test]
fn typing_again_clears_the_error(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "x");
    press(cx, handle, "enter");
    assert!(has_alert(cx, handle, &Failure::InvalidEmail.message()));
    cx.update_window(handle, |_, window, cx| window.input("y", cx))
        .expect("window");
    settle(cx, handle);
    assert!(!has_alert(cx, handle, &Failure::InvalidEmail.message()));
}

#[gpui_kit::test]
fn the_loading_state_shows_progress_and_a_second_enter_sends_nothing(cx: &mut TestAppContext) {
    let (handle, _, spy) = open(
        cx,
        Scripted {
            hold: true,
            ..Scripted::default()
        },
        None,
    );
    type_email(cx, handle, "an@minhan.vn");
    press(cx, handle, "enter");
    press(cx, handle, "enter");
    cx.update_window(handle, |_, window, cx| window.click("sign-in-submit", cx))
        .expect("window");
    settle(cx, handle);

    assert_eq!(
        spy.calls.borrow().len(),
        1,
        "one call however often Enter is pressed"
    );
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::EMAIL_CHECKING);
    })
    .expect("window");
}

#[gpui_kit::test]
fn a_network_failure_on_the_email_step_shows_under_the_email(cx: &mut TestAppContext) {
    let backend = Scripted {
        identify: Err(ApiError::network()),
        ..Scripted::default()
    };
    let (handle, view, _) = open(cx, backend, None);
    type_email(cx, handle, "an@minhan.vn");
    press(cx, handle, "enter");
    assert!(!on_password_step(cx, &view));
    assert!(has_alert(cx, handle, &Failure::Network.message()));
}

#[gpui_kit::test]
fn enter_on_the_password_step_signs_in_with_what_was_typed(cx: &mut TestAppContext) {
    let (handle, view, spy) = open(cx, Scripted::default(), None);
    to_password_step(cx, handle, &view);
    cx.update_window(handle, |_, window, cx| {
        window.click("sign-in-password", cx);
        window.input("Notrelix@123", cx);
    })
    .expect("window");
    press(cx, handle, "enter");
    assert_eq!(
        *spy.calls.borrow(),
        [
            "identify:nguyenthuha@minhan.vn",
            "login:nguyenthuha@minhan.vn:Notrelix@123"
        ]
    );
}

fn login_fails_with(
    cx: &mut TestAppContext,
    answer: Result<LoginOutcome, ApiError>,
    expected: Failure,
) {
    let backend = Scripted {
        login: answer,
        ..Scripted::default()
    };
    let (handle, view, _) = open(cx, backend, None);
    to_password_step(cx, handle, &view);
    cx.update_window(handle, |_, window, cx| {
        window.click("sign-in-password", cx);
        window.input("wrong", cx);
    })
    .expect("window");
    press(cx, handle, "enter");
    assert!(has_alert(cx, handle, &expected.message()), "{expected:?}");
    assert!(
        on_password_step(cx, &view),
        "{expected:?} keeps the password step"
    );
}

#[gpui_kit::test]
fn wrong_credentials_show_their_error_under_the_password(cx: &mut TestAppContext) {
    login_fails_with(
        cx,
        Err(ApiError::new(ErrorKind::InvalidCredentials)),
        Failure::InvalidCredentials,
    );
}

#[gpui_kit::test]
fn a_network_failure_shows_its_error(cx: &mut TestAppContext) {
    login_fails_with(cx, Err(ApiError::network()), Failure::Network);
}

#[gpui_kit::test]
fn a_locked_account_a_server_fault_and_a_required_enrolment_each_show_theirs(
    cx: &mut TestAppContext,
) {
    login_fails_with(
        cx,
        Err(ApiError::new(ErrorKind::TooManyAttempts)),
        Failure::Locked(None),
    );
    login_fails_with(cx, Err(ApiError::new(ErrorKind::Server)), Failure::Server);
    login_fails_with(
        cx,
        Ok(LoginOutcome::MfaEnrollmentRequired),
        Failure::EnrollRequired,
    );
}

#[gpui_kit::test]
fn the_password_is_cleared_once_the_session_opens_and_kept_after_a_wrong_one(
    cx: &mut TestAppContext,
) {
    for (answer, cleared) in [
        (Ok(LoginOutcome::SignedIn), true),
        (Err(ApiError::new(ErrorKind::InvalidCredentials)), false),
    ] {
        let (handle, view, _) = open(
            cx,
            Scripted {
                login: answer,
                ..Scripted::default()
            },
            None,
        );
        to_password_step(cx, handle, &view);
        cx.update_window(handle, |_, window, cx| {
            window.click("sign-in-password", cx);
            window.input("Notrelix@123", cx);
        })
        .expect("window");
        press(cx, handle, "enter");
        assert_eq!(view.read_with(cx, |v, cx| v.password_is_empty(cx)), cleared);
    }
}

#[gpui_kit::test]
fn going_back_to_the_email_drops_the_typed_password(cx: &mut TestAppContext) {
    let (handle, view, _) = open(cx, Scripted::default(), None);
    to_password_step(cx, handle, &view);
    cx.update_window(handle, |_, window, cx| {
        window.click("sign-in-password", cx);
        window.input("secret", cx);
        window.click("sign-in-back", cx);
    })
    .expect("window");
    settle(cx, handle);
    assert!(view.read_with(cx, |v, cx| v.password_is_empty(cx)));
}

#[gpui_kit::test]
fn change_email_goes_back_and_keeps_the_address(cx: &mut TestAppContext) {
    let (handle, view, _) = open(cx, Scripted::default(), None);
    to_password_step(cx, handle, &view);
    cx.update_window(handle, |_, window, cx| window.click("sign-in-back", cx))
        .expect("window");
    settle(cx, handle);
    assert!(!on_password_step(cx, &view));
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::EMAIL_CONTINUE);
    })
    .expect("window");
}

#[gpui_kit::test]
fn an_expired_session_says_so_above_the_form(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), Some(catalog::EMAIL_SESSION_ENDED));
    assert!(has_alert(cx, handle, catalog::EMAIL_SESSION_ENDED));
}

#[gpui_kit::test]
fn the_email_field_takes_vietnamese_text(cx: &mut TestAppContext) {
    let (handle, _, spy) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "đường@công-ty.vn");
    press(cx, handle, "enter");
    assert_eq!(*spy.calls.borrow(), ["identify:đường@công-ty.vn"]);
}

#[gpui_kit::test]
fn the_screen_draws_in_dark_too(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), None);
    cx.update(|cx| nx_ui::theme::set_dark(true, cx));
    settle(cx, handle);
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::EMAIL_CONTINUE);
    })
    .expect("window");
}

// ---- Provider, company and browser hand-off -------------------------------------------------------------------

const CODE: &str = "k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs";

fn callback_with_code() -> String {
    format!("notrelix://auth/callback?code={CODE}&flow={FLOW_ID}")
}

fn click(cx: &mut TestAppContext, handle: AnyWindowHandle, id: &'static str) {
    cx.update_window(handle, |_, window, cx| window.click(id, cx))
        .expect("window");
    settle(cx, handle);
}

fn deliver(cx: &mut TestAppContext, handle: AnyWindowHandle, view: &Entity<SignInView>, url: &str) {
    cx.update_window(handle, |_, window, cx| {
        view.update(cx, |view, cx| view.open_url(url, window, cx))
    })
    .expect("window");
    settle(cx, handle);
}

fn step(cx: &mut TestAppContext, view: &Entity<SignInView>) -> Step {
    view.read_with(cx, |v, _| v.form.step)
}

fn waiting(cx: &mut TestAppContext, view: &Entity<SignInView>) -> bool {
    view.read_with(cx, |v, _| v.is_waiting_for_browser())
}

fn count(spy: &Scripted, call: &str) -> usize {
    spy.calls
        .borrow()
        .iter()
        .filter(|c| c.as_str() == call)
        .count()
}

fn opened(spy: &Scripted) -> Vec<String> {
    spy.calls
        .borrow()
        .iter()
        .filter_map(|c| c.strip_prefix("open:").map(str::to_owned))
        .collect()
}

/// Starts GitHub from the email step and leaves the screen waiting for the browser.
fn waiting_for_github(
    cx: &mut TestAppContext,
    backend: Scripted,
) -> (AnyWindowHandle, Entity<SignInView>, Scripted) {
    let (handle, view, spy) = open(cx, backend, None);
    click(cx, handle, "sign-in-github");
    assert_eq!(step(cx, &view), Step::Waiting);
    (handle, view, spy)
}

fn problem(kind: ErrorKind, code: &str) -> ApiError {
    ApiError {
        code: Some(code.to_owned()),
        ..ApiError::new(kind)
    }
}

#[gpui_kit::test]
fn the_email_step_lists_the_providers_in_the_boards_order_in_one_style(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), None);
    cx.update_window(handle, |_, window, _| {
        let ids = [
            "sign-in-github",
            "sign-in-google",
            "sign-in-microsoft",
            "sign-in-sso",
        ];
        let labels = [
            catalog::EMAIL_GITHUB,
            catalog::EMAIL_GOOGLE,
            copy::PROVIDER_MICROSOFT,
            copy::SSO_BUTTON,
        ];
        let mut previous: Option<gpui_kit::Bounds<gpui_kit::Pixels>> = None;
        for (id, label) in ids.into_iter().zip(labels) {
            let node = window.find(id);
            assert_eq!(node.role(), Some(Role::Button), "{id}");
            window.find_by_label(label);
            let bounds = node.bounds();
            // Board: 42px buttons, 412px wide, 10px apart.
            assert_eq!(
                (bounds.size.width, bounds.size.height),
                (px(412.), px(42.)),
                "{id}"
            );
            if let Some(above) = previous {
                assert_eq!(
                    bounds.origin.y - (above.origin.y + above.size.height),
                    px(10.),
                    "{id}"
                );
            }
            previous = Some(bounds);
        }
        // The primary button comes first, the divider between it and the providers.
        let submit = window.find("sign-in-submit").bounds();
        let first = window.find("sign-in-github").bounds();
        assert!(first.origin.y > submit.origin.y + submit.size.height);
    })
    .expect("window");
}

#[gpui_kit::test]
fn a_provider_button_asks_the_backend_then_opens_the_browser_and_waits(cx: &mut TestAppContext) {
    let (handle, view, spy) = waiting_for_github(cx, Scripted::default());
    assert_eq!(count(&spy, "start_provider:github"), 1);
    let challenge = spy
        .challenge
        .borrow()
        .clone()
        .expect("a challenge was made");
    assert_eq!(challenge.len(), 43, "an S256 challenge");
    assert_eq!(
        opened(&spy),
        ["https://idp.example.test/provider"],
        "the browser opens what the backend answered, nothing the app built"
    );
    assert!(waiting(cx, &view));
    cx.update_window(handle, |_, window, _| {
        let status = copy::fill(catalog::EMAIL_REDIRECTING, &[("provider", "GitHub")]);
        assert_eq!(window.find_by_label(&status).role(), Some(Role::Status));
        assert_eq!(
            window.find_by_label(copy::CANCEL).role(),
            Some(Role::Button)
        );
    })
    .expect("window");
}

#[gpui_kit::test]
fn a_refused_provider_start_opens_no_browser_and_leaves_nothing_pending(cx: &mut TestAppContext) {
    let backend = Scripted {
        start_provider: Err(problem(
            ErrorKind::Validation,
            "identity.oauth.provider-unavailable",
        )),
        ..Scripted::default()
    };
    let (handle, view, spy) = open(cx, backend, None);
    click(cx, handle, "sign-in-github");
    assert_eq!(step(cx, &view), Step::Email);
    assert!(has_alert(cx, handle, catalog::EMAIL_PROVIDER_UNAVAILABLE));
    assert!(opened(&spy).is_empty());
    assert!(!waiting(cx, &view));
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(count(&spy, "exchange"), 0);
}

#[gpui_kit::test]
fn each_provider_starts_its_own_flow(cx: &mut TestAppContext) {
    for (id, slug) in [
        ("sign-in-google", "google"),
        ("sign-in-microsoft", "microsoft"),
    ] {
        let (handle, view, spy) = open(cx, Scripted::default(), None);
        click(cx, handle, id);
        assert_eq!(step(cx, &view), Step::Waiting);
        assert_eq!(count(&spy, &format!("start_provider:{slug}")), 1, "{slug}");
        assert_eq!(
            view.read_with(cx, |v, _| v.form.via),
            Some(Via::Provider(match slug {
                "google" => Provider::Google,
                _ => Provider::Microsoft,
            }))
        );
    }
}

#[gpui_kit::test]
fn the_callback_trades_its_code_once_and_a_second_callback_is_ignored(cx: &mut TestAppContext) {
    let (handle, view, spy) = waiting_for_github(cx, Scripted::default());
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(count(&spy, "exchange"), 1);
    assert!(!waiting(cx, &view), "the flow is spent");
    deliver(cx, handle, &view, &callback_with_code());
    deliver(
        cx,
        handle,
        &view,
        "notrelix://auth/callback?error=identity.oauth.denied&flow=flow-1",
    );
    assert_eq!(count(&spy, "exchange"), 1, "a second callback does nothing");
    assert!(!has_alert(cx, handle, catalog::EMAIL_PROVIDER_DENIED));
}

#[gpui_kit::test]
fn a_callback_with_no_pending_flow_does_nothing(cx: &mut TestAppContext) {
    let (handle, view, spy) = open(cx, Scripted::default(), None);
    deliver(cx, handle, &view, &callback_with_code());
    deliver(
        cx,
        handle,
        &view,
        "notrelix://auth/callback?error=identity.oauth.denied",
    );
    assert_eq!(step(cx, &view), Step::Email);
    assert!(
        spy.calls.borrow().is_empty(),
        "no call, no browser, no error shown"
    );
    assert!(!has_alert(cx, handle, catalog::EMAIL_PROVIDER_DENIED));
}

#[gpui_kit::test]
fn a_link_that_is_not_a_callback_leaves_the_wait_alone(cx: &mut TestAppContext) {
    let (handle, view, spy) = waiting_for_github(cx, Scripted::default());
    deliver(cx, handle, &view, "notrelix://auth/callback?junk=1");
    deliver(cx, handle, &view, "notrelix://board/12");
    deliver(
        cx,
        handle,
        &view,
        "https://evil.example/callback?code=abcdefghijklmnopqrstuvwxyz",
    );
    assert_eq!(step(cx, &view), Step::Waiting);
    assert!(waiting(cx, &view));
    assert_eq!(count(&spy, "exchange"), 0);
}

#[gpui_kit::test]
fn cancelling_returns_to_the_email_and_a_late_callback_is_ignored(cx: &mut TestAppContext) {
    let (handle, view, spy) = waiting_for_github(cx, Scripted::default());
    click(cx, handle, "sign-in-cancel");
    assert_eq!(step(cx, &view), Step::Email);
    assert!(!waiting(cx, &view));
    assert!(!has_alert(cx, handle, &Failure::TimedOut.message()));
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::EMAIL_CONTINUE);
        window.find_by_label(catalog::EMAIL_GITHUB);
    })
    .expect("window");
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(count(&spy, "exchange"), 0);
    assert_eq!(step(cx, &view), Step::Email);
}

#[gpui_kit::test]
fn a_provider_error_shows_the_web_wording_and_returns_to_the_email(cx: &mut TestAppContext) {
    for (code, line) in [
        ("identity.oauth.denied", catalog::EMAIL_PROVIDER_DENIED),
        (
            "identity.oauth.state-invalid",
            catalog::EMAIL_PROVIDER_EXPIRED,
        ),
        (
            "identity.oauth.email-in-use",
            catalog::EMAIL_PROVIDER_EMAIL_IN_USE,
        ),
        ("identity.oauth.not-linked", copy::PROVIDER_NOT_LINKED),
        ("identity.oauth.failed", catalog::EMAIL_PROVIDER_FAILED),
    ] {
        let (handle, view, spy) = waiting_for_github(cx, Scripted::default());
        deliver(
            cx,
            handle,
            &view,
            &format!("notrelix://auth/callback?error={code}&flow={FLOW_ID}"),
        );
        assert_eq!(step(cx, &view), Step::Email, "{code}");
        assert!(has_alert(cx, handle, line), "{code}");
        assert_eq!(count(&spy, "exchange"), 0);
        assert!(!waiting(cx, &view));
    }
}

#[gpui_kit::test]
fn a_refused_exchange_shows_the_expired_line_and_starts_over(cx: &mut TestAppContext) {
    let backend = Scripted {
        exchange: Err(problem(
            ErrorKind::Unauthorized,
            copy::native_codes::CODE_INVALID,
        )),
        ..Scripted::default()
    };
    let (handle, view, _) = waiting_for_github(cx, backend);
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(step(cx, &view), Step::Email);
    assert!(has_alert(cx, handle, catalog::EMAIL_PROVIDER_EXPIRED));
}

#[gpui_kit::test]
fn the_wait_ends_after_ten_minutes_without_the_clock(cx: &mut TestAppContext) {
    let (handle, view, spy) = waiting_for_github(cx, Scripted::default());
    // Nearly there: still waiting.
    cx.executor()
        .advance_clock(FLOW_TIMEOUT - std::time::Duration::from_secs(1));
    settle(cx, handle);
    assert_eq!(step(cx, &view), Step::Waiting);
    cx.executor()
        .advance_clock(std::time::Duration::from_secs(1));
    settle(cx, handle);
    assert_eq!(step(cx, &view), Step::Email);
    assert!(has_alert(cx, handle, &Failure::TimedOut.message()));
    assert!(!waiting(cx, &view));
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(
        count(&spy, "exchange"),
        0,
        "a callback after the wait is ignored"
    );
}

#[gpui_kit::test]
fn a_cancelled_flows_timer_does_not_end_the_next_flow(cx: &mut TestAppContext) {
    let (handle, view, _) = waiting_for_github(cx, Scripted::default());
    click(cx, handle, "sign-in-cancel");
    click(cx, handle, "sign-in-google");
    assert_eq!(step(cx, &view), Step::Waiting);
    cx.executor()
        .advance_clock(FLOW_TIMEOUT - std::time::Duration::from_secs(1));
    settle(cx, handle);
    assert_eq!(
        step(cx, &view),
        Step::Waiting,
        "the new flow has its own ten minutes"
    );
}

// ---- The second step ------------------------------------------------------------------------------------------

fn mfa_backend() -> Scripted {
    Scripted {
        exchange: Ok(LoginOutcome::MfaRequired {
            challenge: Secret::new("challenge"),
        }),
        ..Scripted::default()
    }
}

/// Signs in with GitHub and arrives on the code step.
fn on_code_step(
    cx: &mut TestAppContext,
    backend: Scripted,
) -> (AnyWindowHandle, Entity<SignInView>, Scripted) {
    let (handle, view, spy) = waiting_for_github(cx, backend);
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(step(cx, &view), Step::Mfa);
    (handle, view, spy)
}

fn type_code(cx: &mut TestAppContext, handle: AnyWindowHandle, text: &str) {
    cx.update_window(handle, |_, window, cx| {
        window.render_frame(cx);
        window.click("sign-in-code", cx);
        window.input(text, cx);
    })
    .expect("window");
    settle(cx, handle);
}

#[gpui_kit::test]
fn a_provider_sign_in_that_needs_a_second_step_shows_the_code_entry(cx: &mut TestAppContext) {
    let (handle, _, spy) = on_code_step(cx, mfa_backend());
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::OTP_TITLE);
        window.find_by_label(catalog::OTP_LEGEND);
        window.find_by_label(catalog::OTP_VERIFY);
        window.find_by_label(catalog::OTP_BACKUP);
        window.find_by_label(catalog::OTP_BACK);
    })
    .expect("window");
    assert_eq!(count(&spy, "exchange"), 1);
}

#[gpui_kit::test]
fn a_password_sign_in_that_needs_a_second_step_shows_it_too(cx: &mut TestAppContext) {
    let backend = Scripted {
        login: Ok(LoginOutcome::MfaRequired {
            challenge: Secret::new("challenge"),
        }),
        ..Scripted::default()
    };
    let (handle, view, _) = open(cx, backend, None);
    to_password_step(cx, handle, &view);
    cx.update_window(handle, |_, window, cx| {
        window.click("sign-in-password", cx);
        window.input("Notrelix@123", cx);
    })
    .expect("window");
    press(cx, handle, "enter");
    assert_eq!(step(cx, &view), Step::Mfa);
    assert!(
        view.read_with(cx, |v, cx| v.password_is_empty(cx)),
        "the password is gone"
    );
}

#[gpui_kit::test]
fn the_sixth_digit_sends_the_code_without_a_button(cx: &mut TestAppContext) {
    let (handle, view, spy) = on_code_step(cx, mfa_backend());
    type_code(cx, handle, "12345");
    assert_eq!(count(&spy, "verify_mfa:12345"), 0);
    assert!(
        spy.calls
            .borrow()
            .iter()
            .all(|c| !c.starts_with("verify_mfa"))
    );
    cx.update_window(handle, |_, window, cx| window.input("6", cx))
        .expect("window");
    settle(cx, handle);
    assert_eq!(count(&spy, "verify_mfa:123456"), 1);
    assert_eq!(step(cx, &view), Step::Mfa);
    assert!(
        view.read_with(cx, |v, cx| v.code_is_empty(cx)),
        "the code is gone after it is sent"
    );
}

#[gpui_kit::test]
fn a_pasted_code_keeps_its_digits_and_is_sent(cx: &mut TestAppContext) {
    let (handle, _, spy) = on_code_step(cx, mfa_backend());
    type_code(cx, handle, "123 456");
    assert_eq!(count(&spy, "verify_mfa:123456"), 1);
}

#[gpui_kit::test]
fn letters_are_not_taken_as_a_code(cx: &mut TestAppContext) {
    let (handle, _, spy) = on_code_step(cx, mfa_backend());
    type_code(cx, handle, "abcdef");
    assert!(
        spy.calls
            .borrow()
            .iter()
            .all(|c| !c.starts_with("verify_mfa"))
    );
}

#[gpui_kit::test]
fn a_wrong_code_says_so_and_clears_the_field_for_another_try(cx: &mut TestAppContext) {
    let backend = Scripted {
        verify_mfa: Err(problem(ErrorKind::Validation, catalog::codes::INVALID_CODE)),
        ..mfa_backend()
    };
    let (handle, view, _) = on_code_step(cx, backend);
    type_code(cx, handle, "123456");
    assert!(has_alert(cx, handle, catalog::OTP_WRONG));
    assert_eq!(step(cx, &view), Step::Mfa);
    assert!(view.read_with(cx, |v, cx| v.code_is_empty(cx)));
    // Typing again clears the message.
    type_code(cx, handle, "1");
    assert!(!has_alert(cx, handle, catalog::OTP_WRONG));
}

#[gpui_kit::test]
fn too_many_wrong_codes_say_how_long_to_wait(cx: &mut TestAppContext) {
    let backend = Scripted {
        verify_mfa: Err(ApiError {
            retry_after: Some(45),
            ..ApiError::new(ErrorKind::RateLimited)
        }),
        ..mfa_backend()
    };
    let (handle, _, _) = on_code_step(cx, backend);
    type_code(cx, handle, "123456");
    assert!(has_alert(
        cx,
        handle,
        &Failure::CodeLocked(Some(45)).message()
    ));
    assert!(Failure::CodeLocked(Some(45)).message().contains("45"));
}

#[gpui_kit::test]
fn an_expired_challenge_offers_only_the_way_back(cx: &mut TestAppContext) {
    let backend = Scripted {
        verify_mfa: Err(problem(
            ErrorKind::Conflict,
            catalog::codes::CHALLENGE_INVALID,
        )),
        ..mfa_backend()
    };
    let (handle, view, spy) = on_code_step(cx, backend);
    type_code(cx, handle, "123456");
    assert!(has_alert(cx, handle, catalog::OTP_EXPIRED));
    // The verify button is disabled: pressing it sends nothing more.
    click(cx, handle, "sign-in-submit");
    assert_eq!(count(&spy, "verify_mfa:123456"), 1);
    click(cx, handle, "sign-in-back");
    assert_eq!(step(cx, &view), Step::Email);
}

#[gpui_kit::test]
fn a_recovery_code_is_sent_as_typed_when_the_person_chooses_it(cx: &mut TestAppContext) {
    let (handle, view, spy) = on_code_step(cx, mfa_backend());
    click(cx, handle, "sign-in-recovery");
    assert!(view.read_with(cx, |v, _| v.form.recovery));
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::OTP_BACKUP_LEGEND);
        window.find_by_label(catalog::OTP_USE_APP);
    })
    .expect("window");
    type_code(cx, handle, "ABCD-EFGH-IJKL");
    assert_eq!(
        count(&spy, "verify_mfa:ABCD-EFGH-IJKL"),
        0,
        "no auto-send for a free-form code"
    );
    press(cx, handle, "enter");
    assert_eq!(count(&spy, "verify_mfa:ABCD-EFGH-IJKL"), 1);
}

#[gpui_kit::test]
fn the_code_step_goes_back_to_the_email_and_forgets_the_challenge(cx: &mut TestAppContext) {
    let (handle, view, _) = on_code_step(cx, mfa_backend());
    click(cx, handle, "sign-in-back");
    assert_eq!(step(cx, &view), Step::Email);
    assert!(view.read_with(cx, |v, cx| v.code_is_empty(cx)));
}

// ---- Company sign-in ------------------------------------------------------------------------------------------

fn company_backend() -> Scripted {
    Scripted {
        identify: Ok(SignInMethod::Sso {
            org_name: Some("Minh An".into()),
            provider_label: Some("Okta".into()),
            enforced: true,
        }),
        ..Scripted::default()
    }
}

#[gpui_kit::test]
fn a_company_address_goes_to_the_company_step_instead_of_a_use_the_web_message(
    cx: &mut TestAppContext,
) {
    let (handle, view, _) = open(cx, company_backend(), None);
    type_email(cx, handle, "an@minhan.vn");
    press(cx, handle, "enter");
    assert_eq!(step(cx, &view), Step::Sso);
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(&copy::fill(
            catalog::SSO_TITLE,
            &[("org", "Minh An"), ("provider", "Okta")],
        ));
        window.find_by_label(&copy::fill(catalog::SSO_CONTINUE, &[("org", "Minh An")]));
        window.find_by_label(catalog::SSO_USE_PASSWORD);
    })
    .expect("window");
}

#[gpui_kit::test]
fn continuing_with_the_company_starts_the_native_hand_off(cx: &mut TestAppContext) {
    let (handle, view, spy) = open(cx, company_backend(), None);
    type_email(cx, handle, "an@minhan.vn");
    press(cx, handle, "enter");
    click(cx, handle, "sign-in-submit");
    assert_eq!(count(&spy, "start_sso:an@minhan.vn"), 1);
    assert_eq!(opened(&spy), ["https://idp.example.test/authorize"]);
    assert_eq!(step(cx, &view), Step::Waiting);
    assert_eq!(view.read_with(cx, |v, _| v.form.via), Some(Via::Company));
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(count(&spy, "exchange"), 1);
}

#[gpui_kit::test]
fn the_sso_button_uses_the_typed_address_and_asks_for_one_when_there_is_none(
    cx: &mut TestAppContext,
) {
    let (handle, view, spy) = open(cx, Scripted::default(), None);
    click(cx, handle, "sign-in-sso");
    assert!(has_alert(cx, handle, &Failure::InvalidEmail.message()));
    assert!(spy.calls.borrow().is_empty());
    type_email(cx, handle, "an@minhan.vn");
    click(cx, handle, "sign-in-sso");
    assert_eq!(count(&spy, "start_sso:an@minhan.vn"), 1);
    assert_eq!(step(cx, &view), Step::Waiting);
}

#[gpui_kit::test]
fn an_address_without_a_company_provider_says_single_sign_on_is_unavailable(
    cx: &mut TestAppContext,
) {
    let backend = Scripted {
        start_sso: Err(problem(
            ErrorKind::NotFound,
            catalog::codes::SSO_UNAVAILABLE,
        )),
        ..Scripted::default()
    };
    let (handle, view, spy) = open(cx, backend, None);
    type_email(cx, handle, "an@minhan.vn");
    click(cx, handle, "sign-in-sso");
    assert!(has_alert(cx, handle, catalog::EMAIL_SSO_UNAVAILABLE));
    assert_eq!(step(cx, &view), Step::Email);
    assert!(
        opened(&spy).is_empty(),
        "no browser for an address that cannot sign in"
    );
    assert!(!waiting(cx, &view));
}

#[gpui_kit::test]
fn a_company_error_callback_reads_with_the_company_wording(cx: &mut TestAppContext) {
    let (handle, view, _) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "an@minhan.vn");
    click(cx, handle, "sign-in-sso");
    deliver(
        cx,
        handle,
        &view,
        "notrelix://auth/callback?error=identity.sso.not-provisioned&flow=flow-1",
    );
    assert!(has_alert(cx, handle, catalog::EMAIL_SSO_NOT_PROVISIONED));
    assert_eq!(step(cx, &view), Step::Email);
}

#[gpui_kit::test]
fn the_company_step_offers_a_password_and_another_email(cx: &mut TestAppContext) {
    let (handle, view, _) = open(cx, company_backend(), None);
    type_email(cx, handle, "an@minhan.vn");
    press(cx, handle, "enter");
    click(cx, handle, "sign-in-use-password");
    assert_eq!(step(cx, &view), Step::Password);

    let (handle, view, _) = open(cx, company_backend(), None);
    type_email(cx, handle, "an@minhan.vn");
    press(cx, handle, "enter");
    click(cx, handle, "sign-in-back");
    assert_eq!(step(cx, &view), Step::Email);
}

// ---- Web pages ------------------------------------------------------------------------------------------------

#[gpui_kit::test]
fn sign_up_and_forgot_password_open_the_web_pages_in_the_browser(cx: &mut TestAppContext) {
    let (handle, view, spy) = open(cx, Scripted::default(), None);
    click(cx, handle, "sign-in-sign-up");
    assert_eq!(opened(&spy), [config::sign_up_url()]);
    assert_eq!(step(cx, &view), Step::Email, "the app stays where it was");

    to_password_step(cx, handle, &view);
    click(cx, handle, "sign-in-forgot");
    assert_eq!(
        opened(&spy).last().cloned(),
        Some(config::forgot_password_url("nguyenthuha@minhan.vn"))
    );
}

// ---- Screens, in both themes ----------------------------------------------------------------------------------

#[gpui_kit::test]
fn the_new_screens_draw_in_dark_too(cx: &mut TestAppContext) {
    let (handle, view, _) = on_code_step(cx, mfa_backend());
    cx.update(|cx| nx_ui::theme::set_dark(true, cx));
    settle(cx, handle);
    cx.update_window(handle, |_, window, _| {
        window.find_by_label(catalog::OTP_TITLE);
    })
    .expect("window");
    assert_eq!(step(cx, &view), Step::Mfa);
}

#[gpui_kit::test]
fn a_callback_that_names_another_flow_changes_nothing_and_the_real_one_still_works(
    cx: &mut TestAppContext,
) {
    let (handle, view, spy) = waiting_for_github(cx, Scripted::default());
    for url in [
        format!("notrelix://auth/callback?code={CODE}&flow=someone-elses"),
        format!("notrelix://auth/callback?code={CODE}"),
        "notrelix://auth/callback?error=identity.oauth.denied&flow=someone-elses".to_owned(),
        "notrelix://auth/callback?error=identity.oauth.denied".to_owned(),
    ] {
        deliver(cx, handle, &view, &url);
        assert_eq!(step(cx, &view), Step::Waiting, "{url}");
        assert!(waiting(cx, &view), "{url}");
    }
    assert_eq!(count(&spy, "exchange"), 0);
    assert!(!has_alert(cx, handle, catalog::EMAIL_PROVIDER_DENIED));
    deliver(cx, handle, &view, &callback_with_code());
    assert_eq!(count(&spy, "exchange"), 1);
}

#[gpui_kit::test]
fn a_start_that_answers_no_flow_id_takes_a_callback_without_one(cx: &mut TestAppContext) {
    let backend = Scripted {
        start_provider: Ok(NativeStart {
            url: "https://idp.example.test/provider".to_owned(),
            flow_id: None,
        }),
        ..Scripted::default()
    };
    let (handle, view, spy) = waiting_for_github(cx, backend);
    deliver(
        cx,
        handle,
        &view,
        &format!("notrelix://auth/callback?code={CODE}"),
    );
    assert_eq!(count(&spy, "exchange"), 1);
}
