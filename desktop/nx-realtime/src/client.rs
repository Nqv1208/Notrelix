//! The socket. One task on the tokio runtime owns the connection to the gateway and everything about its life:
//! connect with the bearer token in the `Authorization` header (never in the URL), answer the gateway's pings, ping
//! it back, subscribe, deliver events, reconnect with backoff and resubscribe, and handle a refused token.
//!
//! A refused token (HTTP 401 on the upgrade, or close code 4401) refreshes the session once, through the same single
//! flight refresh the HTTP calls use, and reconnects. When the fresh token is refused too the session ends cleanly,
//! exactly as a refused refresh does on HTTP. Nothing secret reaches a log: diagnostics are fixed strings.
//!
//! The app talks to the task through a [`Handle`]: it sets which scopes it wants, says "typing", and reads
//! [`Incoming`] values from a channel. Dropping the handle ends the task.
use crate::{
    backoff::Backoff,
    checkpoint::{Checkpoints, Gap, Observation},
    protocol::{self, Event, Frame, Scope},
};
use futures_util::{SinkExt, StreamExt};
use nx_api::{CLIENT_HEADER, CLIENT_KIND, Session};
use std::{
    collections::{HashMap, HashSet, VecDeque},
    sync::Arc,
    time::Duration,
};
use tokio::{
    runtime::Handle as Runtime,
    sync::mpsc::{self, UnboundedReceiver, UnboundedSender},
    time::{Instant, interval, sleep},
};
use tokio_tungstenite::{
    Connector, connect_async_tls_with_config,
    tungstenite::{
        self, Message,
        client::IntoClientRequest,
        http::{HeaderValue, header::AUTHORIZATION},
        protocol::CloseFrame,
    },
};
use uuid::Uuid;

/// The close code the gateway uses for credentials that are expired or revoked.
const CLOSE_CREDENTIALS: u16 = 4401;
/// How many event ids are remembered to drop a repeated delivery.
const SEEN_EVENTS: usize = 256;
/// A subscription the gateway could not authorize right now is asked for again this many times.
const SUBSCRIBE_RETRIES: u32 = 5;
const SUBSCRIBE_RETRY_AFTER: Duration = Duration::from_secs(2);

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum State {
    Connecting,
    /// The gateway said `ready`; subscriptions are being (or have been) confirmed.
    Open,
    /// The connection is lost; the next try comes after the backoff.
    Reconnecting,
    /// The session ended (the token was refused twice): nothing more will be delivered.
    SignedOut,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum RecoverReason {
    Subscribed,
    Stream(Gap),
    PermissionLost,
    Failed,
}

/// What the task tells the app.
#[derive(Clone, Debug, PartialEq)]
pub enum Incoming {
    State(State),
    Event(Event),
    /// A subscription's incremental history is unreliable: read it again over REST.
    Recover {
        scope: Scope,
        reason: RecoverReason,
    },
    Typing {
        channel: Uuid,
        user: Uuid,
        expires_in: Duration,
    },
    /// The person's own access in a workspace changed.
    AccessChanged {
        workspace: Uuid,
    },
}

enum Command {
    SetScopes(Vec<Scope>),
    Typing { channel: Uuid, stopped: bool },
}

/// The app's end of the socket task.
#[derive(Clone)]
pub struct Handle {
    commands: UnboundedSender<Command>,
}

impl Handle {
    /// Replaces what the app listens to. New scopes are subscribed at once (or when the socket is next ready),
    /// dropped ones are unsubscribed.
    pub fn set_scopes(&self, scopes: impl IntoIterator<Item = Scope>) {
        let _ = self
            .commands
            .send(Command::SetScopes(scopes.into_iter().collect()));
    }

    /// The person types in `channel` (a keystroke), or `stopped` typing. The task throttles nothing: callers send
    /// at most one start per 3 s, as the gateway drops a start that comes sooner than 2 s.
    pub fn typing(&self, channel: Uuid, stopped: bool) {
        let _ = self.commands.send(Command::Typing { channel, stopped });
    }
}

#[derive(Clone, Debug)]
pub struct Options {
    /// The gateway's address, `ws://host/api/v1/realtime` or `wss://...`.
    pub url: String,
    /// How often the client pings. The gateway closes a connection that is silent for 75 s.
    pub heartbeat: Duration,
    pub backoff: Backoff,
}

impl Options {
    /// The gateway under an API origin (`http://localhost:8000` gives `ws://localhost:8000/api/v1/realtime`).
    pub fn for_origin(origin: &str) -> Self {
        let origin = origin.trim_end_matches('/');
        let ws = if let Some(rest) = origin.strip_prefix("https://") {
            format!("wss://{rest}")
        } else if let Some(rest) = origin.strip_prefix("http://") {
            format!("ws://{rest}")
        } else {
            origin.to_owned()
        };
        Self {
            url: format!("{ws}/api/v1/realtime"),
            heartbeat: Duration::from_secs(25),
            backoff: Backoff::default(),
        }
    }
}

/// Starts the socket task. The first scopes are set through the returned handle.
pub fn start(
    runtime: &Runtime,
    session: Session,
    options: Options,
) -> (Handle, UnboundedReceiver<Incoming>) {
    let (commands, command_rx) = mpsc::unbounded_channel();
    let (out, incoming) = mpsc::unbounded_channel();
    runtime.spawn(run(session, options, command_rx, out));
    (Handle { commands }, incoming)
}

/// Why one connection ended.
enum Ended {
    /// The app dropped its handle: stop for good.
    Shutdown,
    /// The gateway refused the credentials.
    Refused,
    /// Anything else: connect again after the backoff. `ready` says whether the gateway had said so.
    Lost { ready: bool },
}

struct Wanted {
    scopes: HashSet<Scope>,
}

async fn run(
    session: Session,
    options: Options,
    mut commands: UnboundedReceiver<Command>,
    out: UnboundedSender<Incoming>,
) {
    let mut wanted = Wanted {
        scopes: HashSet::new(),
    };
    let mut attempt: u32 = 0;
    let mut refused_in_a_row: u32 = 0;
    loop {
        send(&out, Incoming::State(State::Connecting));
        let (token, epoch) = match session.bearer().await {
            Ok(held) => held,
            Err(error) if error.kind == nx_api::ErrorKind::Unauthorized => {
                send(&out, Incoming::State(State::SignedOut));
                return;
            }
            Err(_) => {
                // Offline or the server is down: try again after the backoff.
                if !wait(&options, attempt, &mut wanted, &mut commands, &out).await {
                    return;
                }
                attempt = attempt.saturating_add(1);
                continue;
            }
        };
        let ended = match connect(&options.url, token.expose()).await {
            Ok(socket) => {
                drop(token);
                connection(socket, &options, &mut wanted, &mut commands, &out).await
            }
            Err(Refusal::Credentials) => Ended::Refused,
            Err(Refusal::Other) => Ended::Lost { ready: false },
        };
        match ended {
            Ended::Shutdown => return,
            Ended::Refused => {
                refused_in_a_row += 1;
                if refused_in_a_row > 1 || session.refresh_after(epoch).await.is_err() {
                    // The fresh token was refused too, or the refresh token is: the session is over.
                    session.end_expired().await;
                    send(&out, Incoming::State(State::SignedOut));
                    return;
                }
                // The refresh worked: reconnect now with the new token (subscriptions are sent again on `ready`).
            }
            Ended::Lost { ready } => {
                if ready {
                    attempt = 0;
                    refused_in_a_row = 0;
                }
                send(&out, Incoming::State(State::Reconnecting));
                if !wait(&options, attempt, &mut wanted, &mut commands, &out).await {
                    return;
                }
                attempt = attempt.saturating_add(1);
            }
        }
    }
}

/// Sleeps the backoff, still taking commands (the wanted scopes keep changing while the socket is down). `false`
/// when the app dropped its handle.
async fn wait(
    options: &Options,
    attempt: u32,
    wanted: &mut Wanted,
    commands: &mut UnboundedReceiver<Command>,
    out: &UnboundedSender<Incoming>,
) -> bool {
    let timer = sleep(options.backoff.delay(attempt));
    tokio::pin!(timer);
    loop {
        tokio::select! {
            () = &mut timer => return true,
            command = commands.recv() => match command {
                None => return false,
                Some(Command::SetScopes(scopes)) => wanted.scopes = scopes.into_iter().collect(),
                Some(Command::Typing { .. }) => {}
            },
            () = out.closed() => return false,
        }
    }
}

enum Refusal {
    Credentials,
    Other,
}

type Socket =
    tokio_tungstenite::WebSocketStream<tokio_tungstenite::MaybeTlsStream<tokio::net::TcpStream>>;

async fn connect(url: &str, token: &str) -> Result<Socket, Refusal> {
    let mut request = url.into_client_request().map_err(|_| Refusal::Other)?;
    let mut bearer =
        HeaderValue::from_str(&format!("Bearer {token}")).map_err(|_| Refusal::Other)?;
    bearer.set_sensitive(true);
    request.headers_mut().insert(AUTHORIZATION, bearer);
    request
        .headers_mut()
        .insert(CLIENT_HEADER, HeaderValue::from_static(CLIENT_KIND));
    let connector = tls_connector();
    match connect_async_tls_with_config(request, None, false, connector).await {
        Ok((socket, _)) => Ok(socket),
        Err(tungstenite::Error::Http(response)) if response.status() == 401 => {
            Err(Refusal::Credentials)
        }
        Err(_) => Err(Refusal::Other),
    }
}

/// System roots, explicit crypto provider: the process has two TLS stacks linked, so none is the default.
fn tls_connector() -> Option<Connector> {
    let mut roots = rustls::RootCertStore::empty();
    let loaded = rustls_native_certs::load_native_certs();
    roots.add_parsable_certificates(loaded.certs);
    let config = rustls::ClientConfig::builder_with_provider(Arc::new(
        rustls::crypto::aws_lc_rs::default_provider(),
    ))
    .with_safe_default_protocol_versions()
    .ok()?
    .with_root_certificates(roots)
    .with_no_client_auth();
    Some(Connector::Rustls(Arc::new(config)))
}

/// How a subscription stands on this connection.
#[derive(Default)]
struct Subs {
    /// Sent and not yet confirmed, or confirmed.
    sent: HashSet<Scope>,
    confirmed: HashSet<Scope>,
    retries: HashMap<Scope, u32>,
}

async fn connection(
    socket: Socket,
    options: &Options,
    wanted: &mut Wanted,
    commands: &mut UnboundedReceiver<Command>,
    out: &UnboundedSender<Incoming>,
) -> Ended {
    let (mut sink, mut stream) = socket.split();
    let mut ready = false;
    let mut subs = Subs::default();
    let mut checkpoints = Checkpoints::default();
    let mut seen: VecDeque<String> = VecDeque::new();
    let mut heartbeat = interval(options.heartbeat);
    let mut last_rx = Instant::now();
    let mut retry_tick = interval(SUBSCRIBE_RETRY_AFTER);
    let mut retry_due: Vec<Scope> = Vec::new();
    // The gateway's own heartbeat is read from `ready`; until then the client's is used.
    let mut silence_limit = options.heartbeat * 3;

    macro_rules! write {
        ($text:expr) => {
            if sink.send(Message::text($text)).await.is_err() {
                return Ended::Lost { ready };
            }
        };
    }

    loop {
        tokio::select! {
            command = commands.recv() => match command {
                None => {
                    let _ = sink.close().await;
                    return Ended::Shutdown;
                }
                Some(Command::SetScopes(scopes)) => {
                    wanted.scopes = scopes.into_iter().collect();
                    if ready {
                        let _ = reconcile(&mut sink, wanted, &mut subs).await;
                    }
                }
                Some(Command::Typing { channel, stopped }) => {
                    if subs.confirmed.contains(&Scope::Channel(channel)) {
                        write!(protocol::typing_frame(channel, stopped));
                    }
                }
            },
            _ = heartbeat.tick() => {
                if ready {
                    if last_rx.elapsed() > silence_limit {
                        // Nothing, not even the gateway's own ping, for three beats: the link is dead.
                        return Ended::Lost { ready };
                    }
                    write!(protocol::ping_frame(&now_iso()));
                }
            }
            _ = retry_tick.tick() => {
                for scope in std::mem::take(&mut retry_due) {
                    if wanted.scopes.contains(&scope) {
                        subs.sent.insert(scope);
                        write!(protocol::subscribe_frame(&scope));
                    }
                }
            }
            () = out.closed() => {
                let _ = sink.close().await;
                return Ended::Shutdown;
            }
            message = stream.next() => {
                let Some(message) = message else { return Ended::Lost { ready } };
                last_rx = Instant::now();
                let text = match message {
                    Ok(Message::Text(text)) => text,
                    Ok(Message::Ping(payload)) => {
                        if sink.send(Message::Pong(payload)).await.is_err() {
                            return Ended::Lost { ready };
                        }
                        continue;
                    }
                    Ok(Message::Close(frame)) => return closed(frame, ready),
                    Ok(_) => continue,
                    Err(_) => return Ended::Lost { ready },
                };
                let Some(frame) = protocol::parse_frame(text.as_str()) else {
                    crate::note("a frame could not be read");
                    continue;
                };
                match frame {
                    Frame::Ready { ping_interval, idle_timeout } => {
                        ready = true;
                        if let Some(idle) = idle_timeout {
                            // Pings stay well inside the gateway's idle timeout.
                            let beat = options.heartbeat.min(idle / 3);
                            heartbeat = interval(beat.max(Duration::from_millis(50)));
                            silence_limit = beat * 3;
                        } else if let Some(ping) = ping_interval {
                            silence_limit = ping * 3;
                        }
                        send(out, Incoming::State(State::Open));
                        subs = Subs::default();
                        checkpoints.clear();
                        let _ = reconcile(&mut sink, wanted, &mut subs).await;
                    }
                    Frame::Subscribed { subscription_id, .. } => {
                        if let Some(scope) = Scope::from_wire_id(&subscription_id) {
                            subs.confirmed.insert(scope);
                            subs.retries.remove(&scope);
                                                    checkpoints.forget_prefix(&format!("{}|", scope.wire_id()));
                            send(out, Incoming::Recover { scope, reason: RecoverReason::Subscribed });
                        }
                    }
                    Frame::Unsubscribed | Frame::Pong | Frame::Presence | Frame::Unknown => {}
                    Frame::Ping => write!(protocol::pong_frame()),
                    Frame::AccessChanged { workspace_id } => {
                        send(out, Incoming::AccessChanged { workspace: workspace_id });
                    }
                    Frame::SubscriptionError { subscription_id, code } => {
                        let Some(scope) = subscription_id.as_deref().and_then(Scope::from_wire_id) else {
                            continue;
                        };
                        subs.confirmed.remove(&scope);
                        let tries = subs.retries.entry(scope).or_insert(0);
                        if code == "authorization_unavailable" && *tries < SUBSCRIBE_RETRIES {
                            *tries += 1;
                            retry_due.push(scope);
                        } else {
                            let reason = match code.as_str() {
                                "subscription_denied" | "subscription_revoked" => RecoverReason::PermissionLost,
                                _ => RecoverReason::Failed,
                            };
                            send(out, Incoming::Recover { scope, reason });
                        }
                    }
                    Frame::Typing { subscription_id, user_id, expires_in } => {
                        if let Some(Scope::Channel(channel)) = Scope::from_wire_id(&subscription_id) {
                            send(out, Incoming::Typing { channel, user: user_id, expires_in });
                        }
                    }
                    Frame::Event(event) => {
                        if seen.contains(&event.event_id) {
                            continue;
                        }
                        seen.push_back(event.event_id.clone());
                        if seen.len() > SEEN_EVENTS {
                            seen.pop_front();
                        }
                        if let Observation::Recover(gap) = checkpoints.observe(&format!("{}|{}", event.subscription_id, event.stream_key), event.stream_version)
                            && let Some(scope) = Scope::from_wire_id(&event.subscription_id)
                        {
                            send(out, Incoming::Recover { scope, reason: RecoverReason::Stream(gap) });
                        }
                        send(out, Incoming::Event(event));
                    }
                }
            }
        }
    }
}

/// Subscribes what is wanted and not yet sent, unsubscribes what is no longer wanted.
async fn reconcile<S>(sink: &mut S, wanted: &Wanted, subs: &mut Subs) -> Result<(), ()>
where
    S: futures_util::Sink<Message, Error = tungstenite::Error> + Unpin,
{
    let drop_these: Vec<Scope> = subs
        .sent
        .iter()
        .filter(|s| !wanted.scopes.contains(s))
        .copied()
        .collect();
    for scope in drop_these {
        subs.sent.remove(&scope);
        subs.confirmed.remove(&scope);
        sink.send(Message::text(protocol::unsubscribe_frame(&scope)))
            .await
            .map_err(|_| ())?;
    }
    let mut add: Vec<Scope> = wanted
        .scopes
        .iter()
        .filter(|s| !subs.sent.contains(s))
        .copied()
        .collect();
    add.sort();
    for scope in add {
        subs.sent.insert(scope);
        sink.send(Message::text(protocol::subscribe_frame(&scope)))
            .await
            .map_err(|_| ())?;
    }
    Ok(())
}

fn closed(frame: Option<CloseFrame>, ready: bool) -> Ended {
    match frame {
        Some(frame) if u16::from(frame.code) == CLOSE_CREDENTIALS => Ended::Refused,
        _ => Ended::Lost { ready },
    }
}

fn send(out: &UnboundedSender<Incoming>, value: Incoming) {
    let _ = out.send(value);
}

fn now_iso() -> String {
    // The gateway echoes it back; its value is not interpreted, so seconds since the epoch are enough.
    std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map_or_else(|_| "0".to_owned(), |d| d.as_secs().to_string())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_gateway_lives_under_the_api_origin() {
        assert_eq!(
            Options::for_origin("http://localhost:8000").url,
            "ws://localhost:8000/api/v1/realtime"
        );
        assert_eq!(
            Options::for_origin("https://api.notrelix.me/").url,
            "wss://api.notrelix.me/api/v1/realtime"
        );
    }
}
