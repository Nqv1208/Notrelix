//! Two-sided chat latency against a real backend: this client's gateway socket (the desktop's) and a second person
//! on the HTTP API (what the web does). Run it with the API origin and the two accounts in the environment:
//!
//! `NX_API_URL NX_EMAIL NX_PASSWORD NX_PEER_EMAIL NX_PEER_PASSWORD NX_WORKSPACE NX_CHANNEL live_chat`
//!
//! Each round sends one message from one side and measures how long the other side takes to see it: the gateway
//! frame, then the read the desktop makes after it (the message is in the history). Tokens stay inside `nx-api`.
use nx_api::{
    Api, Runtime,
    chat::Window,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use nx_realtime::{Incoming, Options, Scope, start};
use std::{
    sync::Arc,
    time::{Duration, Instant},
};
use tokio::sync::mpsc::UnboundedReceiver;
use uuid::Uuid;

fn env(name: &str) -> String {
    std::env::var(name).unwrap_or_else(|_| {
        eprintln!("live_chat: set {name}");
        std::process::exit(2)
    })
}

fn id(name: &str) -> Uuid {
    env(name).parse().unwrap_or_else(|_| {
        eprintln!("live_chat: {name} is not a uuid");
        std::process::exit(2)
    })
}

fn api(runtime: &Runtime, origin: &str) -> Api {
    Api::new(
        origin,
        runtime.handle().clone(),
        Arc::new(Vault::new(Box::new(MemoryStore::default()))),
        Arc::new(AlwaysLaunched),
    )
    .expect("api")
}

struct Side {
    api: Api,
    incoming: UnboundedReceiver<Incoming>,
    me: Uuid,
}

async fn join(
    runtime: &Runtime,
    origin: &str,
    email: &str,
    password: &str,
    ws: Uuid,
    ch: Uuid,
) -> Side {
    let api = api(runtime, origin);
    api.login(email, password).await.expect("sign in");
    let me = api
        .session()
        .snapshot()
        .user
        .and_then(|u| u.id.parse().ok())
        .expect("the signed-in person");
    let (handle, mut incoming) = start(
        runtime.handle(),
        api.session().clone(),
        Options::for_origin(origin),
    );
    handle.set_scopes([Scope::Workspace(ws), Scope::User(me), Scope::Channel(ch)]);
    // Subscribed to all three before the first measurement.
    let mut confirmed = 0;
    while confirmed < 3 {
        match tokio::time::timeout(Duration::from_secs(10), incoming.recv()).await {
            Ok(Some(Incoming::Recover { scope, reason })) => {
                if std::env::var("NX_DEBUG").is_ok() {
                    eprintln!("recover {scope:?} {reason:?}");
                }
                confirmed += 1
            }
            Ok(Some(other)) => {
                if std::env::var("NX_DEBUG").is_ok() {
                    eprintln!("join saw {other:?}");
                }
            }
            _ => {
                eprintln!("live_chat: the gateway did not confirm the subscriptions");
                std::process::exit(3)
            }
        }
    }
    std::mem::forget(handle);
    Side { api, incoming, me }
}

/// The time from `t0` until `listener` has the message `text` in its history, and the time its gateway frame took.
async fn watch(
    listener: &mut Side,
    ws: Uuid,
    ch: Uuid,
    text: &str,
    t0: Instant,
) -> (Duration, Duration, Vec<String>) {
    let mut frame_at = None;
    let mut kinds = Vec::new();
    loop {
        let left = Duration::from_secs(10).saturating_sub(t0.elapsed());
        match tokio::time::timeout(left, listener.incoming.recv()).await {
            Ok(Some(Incoming::Event(event))) => {
                kinds.push(event.event_type.clone());
                if event.event_type == "chat.message.created" && frame_at.is_none() {
                    frame_at = Some(t0.elapsed());
                    // What the desktop does with the frame: read the history again.
                    let page = listener
                        .api
                        .chat_messages(ws, ch, Window::Newest)
                        .await
                        .expect("history");
                    if page.items.iter().any(|m| m.text.as_deref() == Some(text)) {
                        return (frame_at.unwrap_or_default(), t0.elapsed(), kinds);
                    }
                }
            }
            Ok(Some(other)) => {
                if std::env::var("NX_DEBUG").is_ok() {
                    eprintln!("saw {other:?}");
                }
            }
            _ => {
                eprintln!("live_chat: no frame within 10 s for {text:?}");
                std::process::exit(4)
            }
        }
    }
}

fn summary(label: &str, mut frame: Vec<Duration>, mut visible: Vec<Duration>) {
    frame.sort();
    visible.sort();
    let ms = |d: &Duration| d.as_secs_f64() * 1000.0;
    let line = |v: &[Duration]| {
        format!(
            "min {:.0} ms, median {:.0} ms, max {:.0} ms",
            ms(&v[0]),
            ms(&v[v.len() / 2]),
            ms(&v[v.len() - 1])
        )
    };
    println!(
        "{label}: n={}  frame: {}  |  in the history: {}",
        frame.len(),
        line(&frame),
        line(&visible)
    );
}

/// The unread badge: this client's socket and the person's inbox count. Something outside (a mention sent by the
/// other account) changes the inbox; the frame that tells the desktop, and the count it reads after it, are printed.
fn listen(runtime: &Runtime, origin: &str, ws: Uuid, ch: Uuid, secs: u64) {
    runtime.handle().block_on(async {
        let mut desktop = join(runtime, origin, &env("NX_EMAIL"), &env("NX_PASSWORD"), ws, ch).await;
        let unread = |summary: nx_api::home::InboxSummary| summary.of(ws).map_or(0, |w| w.unread);
        let before = unread(desktop.api.inbox_summary().await.expect("summary"));
        println!("listening for {secs} s; inbox unread of the workspace: {before}");
        let start = Instant::now();
        while start.elapsed() < Duration::from_secs(secs) {
            let left = Duration::from_secs(secs).saturating_sub(start.elapsed());
            if let Ok(Some(Incoming::Event(event))) =
                tokio::time::timeout(left, desktop.incoming.recv()).await
            {
                let at = start.elapsed();
                if event.event_type == "inbox.changed" {
                    let now = unread(desktop.api.inbox_summary().await.expect("summary"));
                    println!(
                        "inbox.changed frame at +{} ms, count read after it: {now} (was {before}); read took {} ms",
                        at.as_millis(),
                        (start.elapsed() - at).as_millis()
                    );
                } else {
                    println!("{} at +{} ms", event.event_type, at.as_millis());
                }
            }
        }
    });
}

fn main() {
    let runtime = Runtime::start().expect("runtime");
    let origin = std::env::var("NX_API_URL").unwrap_or_else(|_| "http://localhost:8000".into());
    let (ws, ch) = (id("NX_WORKSPACE"), id("NX_CHANNEL"));
    let rounds: usize = std::env::var("NX_ROUNDS")
        .ok()
        .and_then(|n| n.parse().ok())
        .unwrap_or(10);
    if let Some(secs) = std::env::var("NX_LISTEN")
        .ok()
        .and_then(|n| n.parse::<u64>().ok())
    {
        listen(&runtime, &origin, ws, ch, secs);
        return;
    }
    runtime.handle().block_on(async {
        let mut desktop = join(
            &runtime,
            &origin,
            &env("NX_EMAIL"),
            &env("NX_PASSWORD"),
            ws,
            ch,
        )
        .await;
        let mut web = join(
            &runtime,
            &origin,
            &env("NX_PEER_EMAIL"),
            &env("NX_PEER_PASSWORD"),
            ws,
            ch,
        )
        .await;
        println!("both sides connected and subscribed (workspace, own stream, channel)");
        let (mut to_desktop, mut to_web) = (Vec::new(), Vec::new());
        let (mut to_desktop_seen, mut to_web_seen) = (Vec::new(), Vec::new());
        let mut kinds = Vec::new();
        for round in 0..rounds {
            // Web to desktop.
            let text = format!("web to desktop {round} {}", Uuid::new_v4().simple());
            let t0 = Instant::now();
            web.api
                .chat_send(ws, ch, text.clone(), Uuid::new_v4().to_string())
                .await
                .expect("send from the web side");
            let (frame, seen, k) = watch(&mut desktop, ws, ch, &text, t0).await;
            to_desktop.push(frame);
            to_desktop_seen.push(seen);
            kinds.extend(k);
            // Drain what the sender's own socket heard, so it does not pollute the next round.
            while web.incoming.try_recv().is_ok() {}
            // Desktop to web.
            let text = format!("desktop to web {round} {}", Uuid::new_v4().simple());
            let t0 = Instant::now();
            desktop
                .api
                .chat_send(ws, ch, text.clone(), Uuid::new_v4().to_string())
                .await
                .expect("send from the desktop side");
            let (frame, seen, k) = watch(&mut web, ws, ch, &text, t0).await;
            to_web.push(frame);
            to_web_seen.push(seen);
            kinds.extend(k);
            while desktop.incoming.try_recv().is_ok() {}
        }
        summary("web -> desktop", to_desktop, to_desktop_seen);
        summary("desktop -> web", to_web, to_web_seen);
        kinds.sort();
        kinds.dedup();
        println!("event types the receivers saw: {kinds:?}");
        let _ = (desktop.me, web.me);
    });
}
