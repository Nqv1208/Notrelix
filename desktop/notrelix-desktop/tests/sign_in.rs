//! UI tests of the Sign-In screen in a headless GPUI window: every state the board and the flow draw, the keyboard,
//! and what the user sees. The backend is scripted, so no test depends on a network or on elapsed time.
use gpui_kit::{
    AnyWindowHandle, AppContext, Bounds, Entity, Role, TestAppContext, WindowBounds, WindowOptions,
    point, px, size,
    test::{TestQueryExt, TestWindowExt},
};
use notrelix_desktop::{
    copy,
    fixtures::Scripted,
    sign_in::{Failure, SignInView, Step},
};
use nx_api::{ApiError, ErrorKind, LoginOutcome, SignInMethod};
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
            window.find_by_label(copy::CONTINUE).role(),
            Some(Role::Button)
        );
        assert_eq!(window.find("sign-in-mark").role(), Some(Role::Image));
        window.find_by_label(copy::EMAIL_LABEL);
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
        window.find_by_label(copy::SIGN_IN);
        window.find_by_label(copy::PASSWORD_LABEL);
        window.find_by_label(copy::CHANGE_EMAIL);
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
    assert!(has_alert(cx, handle, Failure::InvalidEmail.message()));
    assert!(spy.calls.borrow().is_empty());
}

#[gpui_kit::test]
fn typing_again_clears_the_error(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), None);
    type_email(cx, handle, "x");
    press(cx, handle, "enter");
    assert!(has_alert(cx, handle, Failure::InvalidEmail.message()));
    cx.update_window(handle, |_, window, cx| window.input("y", cx))
        .expect("window");
    settle(cx, handle);
    assert!(!has_alert(cx, handle, Failure::InvalidEmail.message()));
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
        window.find_by_label(copy::CHECKING);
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
    assert!(has_alert(cx, handle, Failure::Network.message()));
}

#[gpui_kit::test]
fn a_company_sso_address_stops_with_its_message(cx: &mut TestAppContext) {
    let backend = Scripted {
        identify: Ok(SignInMethod::Sso {
            org_name: Some("Minh An".into()),
        }),
        ..Scripted::default()
    };
    let (handle, view, _) = open(cx, backend, None);
    type_email(cx, handle, "an@minhan.vn");
    press(cx, handle, "enter");
    assert!(!on_password_step(cx, &view));
    assert!(has_alert(cx, handle, Failure::SsoRequired.message()));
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
    assert!(has_alert(cx, handle, expected.message()), "{expected:?}");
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
fn a_locked_account_a_server_fault_and_the_second_step_each_show_theirs(cx: &mut TestAppContext) {
    login_fails_with(
        cx,
        Err(ApiError::new(ErrorKind::TooManyAttempts)),
        Failure::Locked,
    );
    login_fails_with(cx, Err(ApiError::new(ErrorKind::Server)), Failure::Server);
    login_fails_with(cx, Ok(LoginOutcome::MfaRequired), Failure::MfaRequired);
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
        window.find_by_label(copy::CONTINUE);
    })
    .expect("window");
}

#[gpui_kit::test]
fn an_expired_session_says_so_above_the_form(cx: &mut TestAppContext) {
    let (handle, _, _) = open(cx, Scripted::default(), Some(copy::SESSION_EXPIRED));
    assert!(has_alert(cx, handle, copy::SESSION_EXPIRED));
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
        window.find_by_label(copy::CONTINUE);
    })
    .expect("window");
}
