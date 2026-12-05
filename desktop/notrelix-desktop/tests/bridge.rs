//! A GPUI view awaits an HTTP call through the tokio bridge while the UI thread keeps running.
//!
//! The test server accepts the request and then holds its answer until the UI side has ticked `TICKS_NEEDED`
//! times and signalled it. If the call blocked the UI thread, or ran on GPUI's executor, the ticker could never
//! reach that count, the server would never be released, and the test fails after the server's timeout. If the UI
//! thread is free the test passes however slow the machine is: no assertion depends on wall-clock time.
use gpui_kit::{AppContext, Context, IntoElement, Render, TestAppContext, Window, div};
use nx_api::{
    Runtime, Session,
    generated::Client,
    http_client,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use serde_json::json;
use std::{sync::Arc, time::Duration};
use tokio::{
    io::{AsyncReadExt, AsyncWriteExt},
    net::TcpListener,
    sync::oneshot,
};

const TICKS_NEEDED: u32 = 5;
/// How long the server waits for the UI to signal before it answers with an error. Only the failure path waits.
const SERVER_TIMEOUT: Duration = Duration::from_secs(20);

#[derive(Default)]
struct View {
    ticks: u32,
    release_server: Option<oneshot::Sender<()>>,
    ticks_when_answered: Option<u32>,
    user_name: Option<String>,
    failure: Option<String>,
}

impl Render for View {
    fn render(&mut self, _: &mut Window, _: &mut Context<Self>) -> impl IntoElement {
        div()
    }
}

fn bootstrap_body() -> String {
    json!({
        "user": { "id": "2b1f7c0e-5d54-4a52-9c63-7a43f21b6a10", "email": "an@minhan.vn", "name": "Minh An" },
        "workspaces": [],
        "personalWorkspace": { "status": "ready" }
    })
    .to_string()
}

/// One-shot HTTP server: reads the request, checks the desktop client header, waits for `gate`, then answers.
async fn serve_gated(listener: TcpListener, gate: oneshot::Receiver<()>) {
    let Ok((mut socket, _)) = listener.accept().await else {
        return;
    };
    let mut head = Vec::new();
    let mut chunk = [0u8; 1024];
    while !head.windows(4).any(|w| w == b"\r\n\r\n") {
        match socket.read(&mut chunk).await {
            Ok(0) | Err(_) => return,
            Ok(n) => head.extend_from_slice(&chunk[..n]),
        }
    }
    let has_client_header = String::from_utf8_lossy(&head)
        .to_ascii_lowercase()
        .contains("x-notrelix-client: desktop");
    let released = matches!(tokio::time::timeout(SERVER_TIMEOUT, gate).await, Ok(Ok(())));
    let (status, body) = match (has_client_header, released) {
        (true, true) => ("200 OK", bootstrap_body()),
        (false, _) => ("400 Bad Request", "missing client header".to_owned()),
        (_, false) => (
            "503 Service Unavailable",
            "the UI never signalled".to_owned(),
        ),
    };
    let reply = format!(
        "HTTP/1.1 {status}\r\ncontent-type: application/json\r\ncontent-length: {}\r\nconnection: close\r\n\r\n{body}",
        body.len()
    );
    let _ = socket.write_all(reply.as_bytes()).await;
    let _ = socket.shutdown().await;
}

#[gpui_kit::test]
fn the_ui_keeps_ticking_while_a_request_is_in_flight(cx: &mut TestAppContext) {
    let runtime = Arc::new(Runtime::start().expect("runtime"));
    let listener = runtime
        .handle()
        .block_on(TcpListener::bind("127.0.0.1:0"))
        .expect("bind");
    let base = format!("http://{}", listener.local_addr().expect("address"));
    let (release, gate) = oneshot::channel();
    runtime.spawn(serve_gated(listener, gate));

    // The server answers in real time on another thread, so let GPUI's test executor wait for it.
    cx.executor().allow_parking();
    let view = cx.new(|_| View {
        release_server: Some(release),
        ..View::default()
    });

    // The UI ticker: runs on GPUI's foreground executor and releases the server after TICKS_NEEDED ticks.
    view.update(cx, |_, cx| {
        cx.spawn(async move |this, cx| {
            loop {
                cx.background_executor()
                    .timer(Duration::from_millis(10))
                    .await;
                let alive = this.update(cx, |this, _| {
                    this.ticks += 1;
                    if this.ticks == TICKS_NEEDED
                        && let Some(release) = this.release_server.take()
                    {
                        let _ = release.send(());
                    }
                });
                if alive.is_err() {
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
                let http = http_client()?;
                let vault = Arc::new(Vault::new(Box::new(MemoryStore::default())));
                let session = Session::new(&base, http.clone(), vault, Arc::new(AlwaysLaunched));
                let client = Client::new_with_client(&base, http, session);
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

    // Advance UI time 10 ms per step (and let real time pass) until the answer lands. The bound is generous:
    // it only matters when something is broken.
    let started = std::time::Instant::now();
    while view.read_with(cx, |v, _| v.ticks_when_answered.is_none()) {
        assert!(started.elapsed() < SERVER_TIMEOUT * 2, "no answer");
        cx.executor().advance_clock(Duration::from_millis(10));
        cx.run_until_parked();
        std::thread::sleep(Duration::from_millis(2));
    }

    view.read_with(cx, |v, _| {
        assert_eq!(
            v.failure, None,
            "the request failed; a blocked UI thread never signals the server"
        );
        assert_eq!(v.user_name.as_deref(), Some("Minh An"));
        let ticks = v.ticks_when_answered.expect("answered");
        assert!(
            ticks >= TICKS_NEEDED,
            "answered after only {ticks} UI ticks"
        );
    });
}
