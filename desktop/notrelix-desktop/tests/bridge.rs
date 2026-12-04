//! A GPUI view awaits an HTTP call through the tokio bridge while the UI thread keeps running.
//!
//! The mock server answers after 400 ms. While the request is in flight, a second foreground task ticks every
//! 10 ms of (simulated) UI time. If the call blocked the UI thread, or ran on GPUI's executor, the ticker could
//! not advance until the answer arrived.
use gpui_kit::{AppContext, Context, IntoElement, Render, TestAppContext, Window, div};
use nx_api::{Runtime, generated::Client, http_client};
use serde_json::json;
use std::{sync::Arc, time::Duration};
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{header, method, path},
};

#[derive(Default)]
struct View {
    ticks: u32,
    ticks_when_answered: Option<u32>,
    user_name: Option<String>,
    failure: Option<String>,
}

impl Render for View {
    fn render(&mut self, _: &mut Window, _: &mut Context<Self>) -> impl IntoElement {
        div()
    }
}

fn bootstrap() -> serde_json::Value {
    json!({
        "user": { "id": "2b1f7c0e-5d54-4a52-9c63-7a43f21b6a10", "email": "an@minhan.vn", "name": "Minh An" },
        "workspaces": [],
        "personalWorkspace": { "status": "ready" }
    })
}

#[gpui_kit::test]
fn the_ui_keeps_ticking_while_a_request_is_in_flight(cx: &mut TestAppContext) {
    let runtime = Arc::new(Runtime::start().expect("runtime"));
    let server = runtime.handle().block_on(MockServer::start());
    runtime.handle().block_on(
        Mock::given(method("GET"))
            .and(path("/api/v1/auth/bootstrap"))
            .and(header("X-Notrelix-Client", "desktop"))
            .respond_with(
                ResponseTemplate::new(200)
                    .set_body_json(bootstrap())
                    .set_delay(Duration::from_millis(400)),
            )
            .mount(&server),
    );
    let base = server.uri();

    // The mock answers in real time on another thread, so let GPUI's test executor wait for it.
    cx.executor().allow_parking();
    let view = cx.new(|_| View::default());

    // The UI ticker: runs on GPUI's foreground executor.
    view.update(cx, |_, cx| {
        cx.spawn(async move |this, cx| {
            loop {
                cx.background_executor()
                    .timer(Duration::from_millis(10))
                    .await;
                if this.update(cx, |this, _| this.ticks += 1).is_err() {
                    break;
                }
            }
        })
        .detach();
    });

    // The request: built and driven on the runtime thread, awaited from the view.
    view.update(cx, |_, cx| {
        let runtime = runtime.clone();
        cx.spawn(async move |this, cx| {
            let call = runtime.spawn(async move {
                let client = Client::new_with_client(&base, http_client()?);
                let response = client.identity_auth_get_bootstrap().send().await?;
                Ok::<_, Box<dyn std::error::Error + Send + Sync>>(response.into_inner().user.name)
            });
            let outcome = call.await;
            this.update(cx, |this, _| {
                this.ticks_when_answered = Some(this.ticks);
                match outcome {
                    Ok(Ok(name)) => this.user_name = name,
                    Ok(Err(error)) => this.failure = Some(error.to_string()),
                    Err(error) => this.failure = Some(error.to_string()),
                }
            })
            .ok();
        })
        .detach();
    });

    // Drive UI time forward 10 ms per step, and real time by the same amount, until the answer lands.
    let mut steps = 0;
    while view.read_with(cx, |v, _| v.ticks_when_answered.is_none()) {
        assert!(steps < 500, "no answer after 5 s");
        cx.executor().advance_clock(Duration::from_millis(10));
        cx.run_until_parked();
        std::thread::sleep(Duration::from_millis(10));
        steps += 1;
    }

    view.read_with(cx, |v, _| {
        assert_eq!(v.failure, None);
        assert_eq!(v.user_name.as_deref(), Some("Minh An"));
        let ticks = v.ticks_when_answered.expect("answered");
        assert!(
            ticks >= 20,
            "UI ticked only {ticks} times during a 400 ms request"
        );
    });
}
