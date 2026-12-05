//! The socket against a local gateway: how it authenticates, what it subscribes, that it reconnects and subscribes
//! again, and what it does when the gateway refuses the token. The gateway here is a plain tokio-tungstenite server;
//! sign-in and refresh go to a wiremock server, so the session is the real one.
use futures_util::{SinkExt, StreamExt};
use nx_api::{
    Api, SignedOutReason, Status,
    vault::{AlwaysLaunched, MemoryStore, Vault},
};
use nx_realtime::{Backoff, Incoming, Options, RecoverReason, Scope, State, client, start};
use serde_json::{Value, json};
use std::{sync::Arc, time::Duration};
use tokio::{net::TcpListener, sync::mpsc};
use tokio_tungstenite::{
    accept_hdr_async,
    tungstenite::{
        Message,
        handshake::server::{ErrorResponse, Request, Response},
        protocol::{CloseFrame, frame::coding::CloseCode},
    },
};
use uuid::Uuid;
use wiremock::{
    Mock, MockServer, ResponseTemplate,
    matchers::{method, path},
};

const WS: Uuid = Uuid::from_u128(0x11);
const ME: Uuid = Uuid::from_u128(0x22);
const CH: Uuid = Uuid::from_u128(0x33);
const USER: &str = "01a19d73-97cc-76c2-8b1e-7cf9459fe4f5";

fn session_body(access: &str, refresh: &str) -> Value {
    json!({
        "accessToken": access, "refreshToken": refresh,
        "user": { "id": USER, "email": "a@b.c", "name": "A", "emailConfirmed": true },
        "mfaRequired": false
    })
}

async fn signed_in(http: &MockServer, access: &str, refresh: &str) -> Api {
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/login"))
        .respond_with(ResponseTemplate::new(200).set_body_json(session_body(access, refresh)))
        .mount(http)
        .await;
    let vault = Arc::new(Vault::new(Box::new(MemoryStore::default())));
    let api = Api::new(
        &http.uri(),
        tokio::runtime::Handle::current(),
        vault,
        Arc::new(AlwaysLaunched),
    )
    .expect("api");
    api.login("a@b.c", "pw").await.expect("login");
    api
}

/// What the test gateway saw on one connection.
#[derive(Debug)]
struct Seen {
    authorization: Option<String>,
    uri: String,
    client_header: Option<String>,
    frames: mpsc::UnboundedReceiver<Value>,
    push: mpsc::UnboundedSender<Push>,
}

enum Push {
    Text(String),
    Close(u16),
}

/// A gateway that accepts connections one after another and reports each. `on_connect` decides what it does first.
async fn gateway(refuse: usize) -> (String, mpsc::UnboundedReceiver<Seen>) {
    let listener = TcpListener::bind("127.0.0.1:0").await.expect("bind");
    let url = format!(
        "ws://{}/api/v1/realtime",
        listener.local_addr().expect("addr")
    );
    let (seen_tx, seen_rx) = mpsc::unbounded_channel();
    tokio::spawn(async move {
        let mut count = 0usize;
        loop {
            let Ok((tcp, _)) = listener.accept().await else {
                return;
            };
            count += 1;
            let refuse_now = count <= refuse;
            let (seen_tx, mut headers) = (seen_tx.clone(), None);
            let callback =
                |request: &Request, response: Response| -> Result<Response, ErrorResponse> {
                    headers = Some((
                        request
                            .headers()
                            .get("authorization")
                            .and_then(|v| v.to_str().ok())
                            .map(str::to_owned),
                        request.uri().to_string(),
                        request
                            .headers()
                            .get("x-notrelix-client")
                            .and_then(|v| v.to_str().ok())
                            .map(str::to_owned),
                    ));
                    Ok(response)
                };
            let Ok(mut ws) = accept_hdr_async(tcp, callback).await else {
                continue;
            };
            let (authorization, uri, client_header) = headers.take().unwrap_or_default();
            let (frames_tx, frames) = mpsc::unbounded_channel();
            let (push, mut pushed) = mpsc::unbounded_channel();
            let _ = seen_tx.send(Seen {
                authorization,
                uri,
                client_header,
                frames,
                push,
            });
            if refuse_now {
                let _ = ws
                    .close(Some(CloseFrame {
                        code: CloseCode::from(4401),
                        reason: "".into(),
                    }))
                    .await;
                continue;
            }
            let _ = ws
                .send(Message::text(json!({"type":"ready","schemaVersion":1,"connectionId":"c","pingIntervalMs":25000,"idleTimeoutMs":75000}).to_string()))
                .await;
            tokio::spawn(async move {
                loop {
                    tokio::select! {
                        message = ws.next() => match message {
                            Some(Ok(Message::Text(text))) => {
                                let frame: Value = serde_json::from_str(text.as_str()).unwrap_or(Value::Null);
                                if frame["type"] == "subscribe" {
                                    let _ = ws.send(Message::text(json!({
                                        "type":"subscribed","subscriptionId":frame["subscriptionId"],
                                        "scope":frame["scope"],"streamKey":"k"}).to_string())).await;
                                }
                                let _ = frames_tx.send(frame);
                            }
                            Some(Ok(_)) => {}
                            _ => return,
                        },
                        pushed = pushed.recv() => match pushed {
                            Some(Push::Text(text)) => { let _ = ws.send(Message::text(text)).await; }
                            Some(Push::Close(code)) => {
                                let _ = ws.close(Some(CloseFrame { code: CloseCode::from(code), reason: "".into() })).await;
                                return;
                            }
                            None => return,
                        },
                    }
                }
            });
        }
    });
    (url, seen_rx)
}

fn fast(url: String) -> Options {
    Options {
        url,
        heartbeat: Duration::from_secs(25),
        backoff: Backoff {
            min: Duration::from_millis(20),
            max: Duration::from_millis(40),
            factor: 2,
        },
    }
}

async fn next_frame(seen: &mut Seen, kind: &str) -> Value {
    loop {
        let frame = tokio::time::timeout(Duration::from_secs(5), seen.frames.recv())
            .await
            .expect("a frame in time")
            .expect("the connection stayed open");
        if frame["type"] == kind {
            return frame;
        }
    }
}

async fn until(
    incoming: &mut mpsc::UnboundedReceiver<Incoming>,
    want: impl Fn(&Incoming) -> bool,
) -> Incoming {
    loop {
        let got = tokio::time::timeout(Duration::from_secs(5), incoming.recv())
            .await
            .expect("an event in time")
            .expect("the socket task is running");
        if want(&got) {
            return got;
        }
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn it_authenticates_with_a_header_and_never_puts_the_token_in_the_url() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "access-one", "refresh-one").await;
    let (url, mut conns) = gateway(0).await;
    let (handle, mut incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        fast(url),
    );
    handle.set_scopes([Scope::Workspace(WS), Scope::User(ME), Scope::Channel(CH)]);

    let mut seen = conns.recv().await.expect("a connection");
    assert_eq!(seen.authorization.as_deref(), Some("Bearer access-one"));
    assert_eq!(seen.client_header.as_deref(), Some("desktop"));
    assert!(
        !seen.uri.contains("access-one"),
        "the token must not be in the URL: {}",
        seen.uri
    );
    assert!(
        !seen.uri.contains('?'),
        "no query string at all: {}",
        seen.uri
    );

    // The three scopes are subscribed, under the ids the gateway echoes.
    let mut subscribed = Vec::new();
    for _ in 0..3 {
        subscribed.push(
            next_frame(&mut seen, "subscribe").await["subscriptionId"]
                .as_str()
                .unwrap_or_default()
                .to_owned(),
        );
    }
    subscribed.sort();
    let mut want = vec![
        Scope::Workspace(WS).wire_id(),
        Scope::User(ME).wire_id(),
        Scope::Channel(CH).wire_id(),
    ];
    want.sort();
    assert_eq!(subscribed, want);
    until(&mut incoming, |i| {
        matches!(
            i,
            Incoming::Recover {
                reason: RecoverReason::Subscribed,
                ..
            }
        )
    })
    .await;
}

#[tokio::test(flavor = "multi_thread")]
async fn nothing_the_client_prints_or_hands_over_carries_the_token() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "access-secret", "refresh-secret").await;
    let (url, mut conns) = gateway(0).await;
    let options = fast(url);
    let (handle, mut incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        options.clone(),
    );
    handle.set_scopes([Scope::Workspace(WS)]);
    let mut seen = conns.recv().await.expect("a connection");
    next_frame(&mut seen, "subscribe").await;
    let mut printed = vec![format!("{options:?}"), format!("{:?}", api.session())];
    for _ in 0..3 {
        if let Ok(Some(got)) =
            tokio::time::timeout(Duration::from_millis(300), incoming.recv()).await
        {
            printed.push(format!("{got:?}"));
        }
    }
    for line in printed {
        assert!(
            !line.contains("access-secret") && !line.contains("refresh-secret"),
            "a token leaked into: {line}"
        );
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn events_typing_and_pings_are_handled_and_a_typing_frame_goes_out() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "a", "r").await;
    let (url, mut conns) = gateway(0).await;
    let (handle, mut incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        fast(url),
    );
    handle.set_scopes([Scope::Channel(CH)]);
    let mut seen = conns.recv().await.expect("a connection");
    until(&mut incoming, |i| matches!(i, Incoming::Recover { .. })).await;

    let sub = Scope::Channel(CH).wire_id();
    for (id, version) in [("e1", 1), ("e2", 2), ("e2", 2), ("e4", 4)] {
        let _ = seen.push.send(Push::Text(json!({
            "type":"event","subscriptionId":sub,"eventId":id,"eventType":"chat.message.created",
            "streamKey":"chat:Channel:x","streamVersion":version,"resourceId":CH,"workspaceId":WS
        }).to_string()));
    }
    // The repeated e2 is dropped by event id; e4 after e2 is a gap and asks for a refetch.
    let mut events = Vec::new();
    let mut gap = false;
    while events.len() < 3 {
        match until(&mut incoming, |i| {
            matches!(
                i,
                Incoming::Event(_)
                    | Incoming::Recover {
                        reason: RecoverReason::Stream(_),
                        ..
                    }
            )
        })
        .await
        {
            Incoming::Event(e) => events.push(e.event_id),
            Incoming::Recover { .. } => gap = true,
            _ => {}
        }
    }
    assert_eq!(events, ["e1", "e2", "e4"]);
    assert!(gap, "the jump from 2 to 4 is a gap");

    let _ = seen.push.send(Push::Text(
        json!({"type":"typing","subscriptionId":sub,"userId":ME,"expiresInMs":5000}).to_string(),
    ));
    let typing = until(&mut incoming, |i| matches!(i, Incoming::Typing { .. })).await;
    assert_eq!(
        typing,
        Incoming::Typing {
            channel: CH,
            user: ME,
            expires_in: Duration::from_secs(5)
        }
    );

    let _ = seen
        .push
        .send(Push::Text(json!({"type":"ping"}).to_string()));
    next_frame(&mut seen, "pong").await;

    handle.typing(CH, false);
    let frame = next_frame(&mut seen, "typing").await;
    assert_eq!(frame["subscriptionId"], sub);
    handle.typing(CH, true);
    assert_eq!(next_frame(&mut seen, "typing").await["state"], "stop");
}

#[tokio::test(flavor = "multi_thread")]
async fn a_lost_connection_reconnects_and_subscribes_again() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "a", "r").await;
    let (url, mut conns) = gateway(0).await;
    let (handle, mut incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        fast(url),
    );
    handle.set_scopes([Scope::Workspace(WS), Scope::User(ME)]);
    let first = conns.recv().await.expect("first connection");
    until(&mut incoming, |i| matches!(i, Incoming::State(State::Open))).await;

    let _ = first.push.send(Push::Close(1001));
    until(&mut incoming, |i| {
        matches!(i, Incoming::State(State::Reconnecting))
    })
    .await;
    let mut second = conns.recv().await.expect("a second connection");
    assert_eq!(second.authorization.as_deref(), Some("Bearer a"));
    let mut ids = [
        next_frame(&mut second, "subscribe").await["subscriptionId"].to_string(),
        next_frame(&mut second, "subscribe").await["subscriptionId"].to_string(),
    ];
    ids.sort();
    assert!(
        ids.iter().any(|i| i.contains("workspace:")) && ids.iter().any(|i| i.contains("user:"))
    );
}

#[tokio::test(flavor = "multi_thread")]
async fn scopes_changed_while_connected_are_subscribed_and_dropped() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "a", "r").await;
    let (url, mut conns) = gateway(0).await;
    let (handle, _incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        fast(url),
    );
    handle.set_scopes([Scope::Channel(CH)]);
    let mut seen = conns.recv().await.expect("a connection");
    next_frame(&mut seen, "subscribe").await;
    let other = Uuid::from_u128(0x44);
    handle.set_scopes([Scope::Channel(other)]);
    let off = next_frame(&mut seen, "unsubscribe").await;
    assert_eq!(off["subscriptionId"], Scope::Channel(CH).wire_id());
    let on = next_frame(&mut seen, "subscribe").await;
    assert_eq!(on["subscriptionId"], Scope::Channel(other).wire_id());
}

#[tokio::test(flavor = "multi_thread")]
async fn a_refused_token_refreshes_once_reconnects_with_the_new_token_and_subscribes_again() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "old-access", "old-refresh").await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(session_body("new-access", "new-refresh")),
        )
        .expect(1)
        .mount(&http)
        .await;
    let (url, mut conns) = gateway(1).await; // the first connection is closed with 4401
    let (handle, mut incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        fast(url),
    );
    handle.set_scopes([Scope::Workspace(WS)]);

    let refused = conns.recv().await.expect("first");
    assert_eq!(refused.authorization.as_deref(), Some("Bearer old-access"));
    let mut second = conns.recv().await.expect("second");
    assert_eq!(second.authorization.as_deref(), Some("Bearer new-access"));
    next_frame(&mut second, "subscribe").await;
    until(&mut incoming, |i| matches!(i, Incoming::State(State::Open))).await;
    assert_eq!(api.session().snapshot().status, Status::SignedIn);
}

#[tokio::test(flavor = "multi_thread")]
async fn a_token_refused_twice_ends_the_session_cleanly() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "old-access", "old-refresh").await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(
            ResponseTemplate::new(200).set_body_json(session_body("new-access", "new-refresh")),
        )
        .mount(&http)
        .await;
    let (url, mut conns) = gateway(2).await; // both the old and the fresh token are refused
    let (handle, mut incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        fast(url),
    );
    handle.set_scopes([Scope::Workspace(WS)]);
    until(&mut incoming, |i| {
        matches!(i, Incoming::State(State::SignedOut))
    })
    .await;
    let snapshot = api.session().snapshot();
    assert_eq!(snapshot.status, Status::SignedOut);
    assert_eq!(snapshot.reason, Some(SignedOutReason::Expired));
    // Two connections only: one refresh, no endless loop.
    conns.recv().await.expect("first");
    conns.recv().await.expect("second");
    assert!(conns.try_recv().is_err());
    drop(handle);
}

#[tokio::test(flavor = "multi_thread")]
async fn a_refused_refresh_signs_out_without_a_second_connection() {
    let http = MockServer::start().await;
    let api = signed_in(&http, "old-access", "old-refresh").await;
    Mock::given(method("POST"))
        .and(path("/api/v1/auth/refresh"))
        .respond_with(
            ResponseTemplate::new(401)
                .set_body_json(json!({"status":401,"errorCode":"invalid_refresh_token"})),
        )
        .mount(&http)
        .await;
    let (url, mut conns) = gateway(5).await;
    let (handle, mut incoming) = start(
        &tokio::runtime::Handle::current(),
        api.session().clone(),
        fast(url),
    );
    handle.set_scopes([Scope::Workspace(WS)]);
    until(&mut incoming, |i| {
        matches!(i, Incoming::State(State::SignedOut))
    })
    .await;
    assert_eq!(api.session().snapshot().status, Status::SignedOut);
    conns.recv().await.expect("first");
    assert!(
        conns.try_recv().is_err(),
        "no reconnect after the session ended"
    );
    drop(handle);
    let _ = client::State::Connecting;
}
