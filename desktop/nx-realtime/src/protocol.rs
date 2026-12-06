//! The gateway's wire protocol (schema version 1): what the desktop sends and reads. Realtime only notifies. An
//! event frame names a stream and a resource and never carries resource data the app trusts; the app refetches over
//! REST. A frame that is not valid JSON, or that has an unknown type, is skipped, never fatal.
use serde::Deserialize;
use serde_json::{Value, json};
use std::time::Duration;
use uuid::Uuid;

/// What a subscription listens to. The wire id of a subscription is `<kind>:<id>`.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub enum Scope {
    Workspace(Uuid),
    Board(Uuid),
    Channel(Uuid),
    /// The signed-in person's own stream: unread counters and "your inbox changed".
    User(Uuid),
    Page(Uuid),
}

impl Scope {
    pub fn kind(&self) -> &'static str {
        match self {
            Self::Workspace(_) => "workspace",
            Self::Board(_) => "board",
            Self::Channel(_) => "channel",
            Self::User(_) => "user",
            Self::Page(_) => "page",
        }
    }

    pub fn id(&self) -> Uuid {
        match self {
            Self::Workspace(id)
            | Self::Board(id)
            | Self::Channel(id)
            | Self::User(id)
            | Self::Page(id) => *id,
        }
    }

    /// The subscription id the gateway echoes on every frame of the subscription.
    pub fn wire_id(&self) -> String {
        format!("{}:{}", self.kind(), self.id())
    }

    pub fn from_wire_id(wire: &str) -> Option<Self> {
        let (kind, id) = wire.split_once(':')?;
        let id = Uuid::parse_str(id).ok()?;
        Some(match kind {
            "workspace" => Self::Workspace(id),
            "board" => Self::Board(id),
            "channel" => Self::Channel(id),
            "user" => Self::User(id),
            "page" => Self::Page(id),
            _ => return None,
        })
    }
}

/// One domain event of a subscription.
#[derive(Clone, Debug, PartialEq)]
pub struct Event {
    pub subscription_id: String,
    pub event_id: String,
    pub event_type: String,
    pub stream_key: String,
    pub stream_version: i64,
    pub resource_id: Option<Uuid>,
    pub workspace_id: Option<Uuid>,
    /// The gateway dropped the payload to fit its frame limit: the resource is read over REST.
    pub payload_omitted: bool,
    pub payload: Option<Value>,
}

#[derive(Clone, Debug, PartialEq)]
pub enum Frame {
    Ready {
        ping_interval: Option<Duration>,
        idle_timeout: Option<Duration>,
    },
    Subscribed {
        subscription_id: String,
        stream_key: String,
    },
    Unsubscribed,
    AccessChanged {
        workspace_id: Uuid,
    },
    SubscriptionError {
        subscription_id: Option<String>,
        code: String,
    },
    Ping,
    Pong,
    Event(Event),
    /// Someone else is typing in the space of a subscription; the indicator lasts `expires_in`.
    Typing {
        subscription_id: String,
        user_id: Uuid,
        expires_in: Duration,
    },
    Presence,
    /// A type this client does not know: a newer gateway may send one.
    Unknown,
}

#[derive(Deserialize)]
struct Raw {
    #[serde(rename = "type")]
    kind: String,
    #[serde(rename = "subscriptionId")]
    subscription_id: Option<String>,
    #[serde(rename = "pingIntervalMs")]
    ping_interval_ms: Option<u64>,
    #[serde(rename = "idleTimeoutMs")]
    idle_timeout_ms: Option<u64>,
    #[serde(rename = "streamKey")]
    stream_key: Option<String>,
    #[serde(rename = "workspaceId")]
    workspace_id: Option<Uuid>,
    code: Option<String>,
    #[serde(rename = "userId")]
    user_id: Option<Uuid>,
    #[serde(rename = "expiresInMs")]
    expires_in_ms: Option<u64>,
    #[serde(rename = "eventId")]
    event_id: Option<String>,
    #[serde(rename = "eventType")]
    event_type: Option<String>,
    #[serde(rename = "streamVersion")]
    stream_version: Option<i64>,
    #[serde(rename = "resourceId")]
    resource_id: Option<Uuid>,
    #[serde(rename = "payloadOmitted")]
    payload_omitted: Option<bool>,
    payload: Option<Value>,
}

/// Reads one text frame. `None` when it is not a frame at all.
pub fn parse_frame(text: &str) -> Option<Frame> {
    let raw: Raw = serde_json::from_str(text).ok()?;
    Some(match raw.kind.as_str() {
        "ready" => Frame::Ready {
            ping_interval: raw.ping_interval_ms.map(Duration::from_millis),
            idle_timeout: raw.idle_timeout_ms.map(Duration::from_millis),
        },
        "subscribed" => Frame::Subscribed {
            subscription_id: raw.subscription_id?,
            stream_key: raw.stream_key.unwrap_or_default(),
        },
        "unsubscribed" => Frame::Unsubscribed,
        "access-changed" => Frame::AccessChanged {
            workspace_id: raw.workspace_id?,
        },
        "subscription-error" => Frame::SubscriptionError {
            subscription_id: raw.subscription_id,
            code: raw.code.unwrap_or_default(),
        },
        "ping" => Frame::Ping,
        "pong" => Frame::Pong,
        "typing" => Frame::Typing {
            subscription_id: raw.subscription_id?,
            user_id: raw.user_id?,
            expires_in: Duration::from_millis(raw.expires_in_ms.unwrap_or(5_000)),
        },
        "presence" => Frame::Presence,
        "event" => Frame::Event(Event {
            subscription_id: raw.subscription_id?,
            event_id: raw.event_id?,
            event_type: raw.event_type.unwrap_or_default(),
            stream_key: raw.stream_key.unwrap_or_default(),
            stream_version: raw.stream_version?,
            resource_id: raw.resource_id,
            workspace_id: raw.workspace_id,
            payload_omitted: raw.payload_omitted.unwrap_or(false),
            payload: raw.payload,
        }),
        _ => Frame::Unknown,
    })
}

pub fn subscribe_frame(scope: &Scope) -> String {
    json!({
        "type": "subscribe",
        "subscriptionId": scope.wire_id(),
        "scope": { "kind": scope.kind(), "id": scope.id().to_string() },
    })
    .to_string()
}

pub fn unsubscribe_frame(scope: &Scope) -> String {
    json!({ "type": "unsubscribe", "subscriptionId": scope.wire_id() }).to_string()
}

/// A keystroke in the composer of `channel`, or (`stopped`) the person stopped typing at once.
pub fn typing_frame(channel: Uuid, stopped: bool) -> String {
    let id = Scope::Channel(channel).wire_id();
    if stopped {
        json!({ "type": "typing", "subscriptionId": id, "state": "stop" }).to_string()
    } else {
        json!({ "type": "typing", "subscriptionId": id }).to_string()
    }
}

pub fn pong_frame() -> String {
    json!({ "type": "pong" }).to_string()
}

pub fn ping_frame(sent_at: &str) -> String {
    json!({ "type": "ping", "sentAt": sent_at }).to_string()
}

#[cfg(test)]
mod tests {
    use super::*;

    const CH: Uuid = Uuid::from_u128(7);

    #[test]
    fn a_scope_round_trips_through_its_wire_id() {
        for scope in [
            Scope::Workspace(CH),
            Scope::Board(CH),
            Scope::Channel(CH),
            Scope::User(CH),
            Scope::Page(CH),
        ] {
            assert_eq!(Scope::from_wire_id(&scope.wire_id()), Some(scope));
        }
        assert_eq!(Scope::from_wire_id("nope:1"), None);
        assert_eq!(Scope::from_wire_id("channel:not-a-uuid"), None);
    }

    #[test]
    fn the_subscribe_frame_is_what_the_gateway_parses() {
        let frame: Value = serde_json::from_str(&subscribe_frame(&Scope::Channel(CH))).unwrap();
        assert_eq!(frame["type"], "subscribe");
        assert_eq!(frame["subscriptionId"], format!("channel:{CH}"));
        assert_eq!(frame["scope"]["kind"], "channel");
        assert_eq!(frame["scope"]["id"], CH.to_string());
        // The gateway accepts letters, digits and - _ . : in a subscription id, at most 64 of them.
        let id = Scope::Channel(CH).wire_id();
        assert!(id.len() <= 64);
        assert!(
            id.chars()
                .all(|c| c.is_ascii_alphanumeric() || "-_.:".contains(c))
        );
    }

    #[test]
    fn a_typing_frame_ends_with_stop() {
        let start: Value = serde_json::from_str(&typing_frame(CH, false)).unwrap();
        assert!(start.get("state").is_none());
        let stop: Value = serde_json::from_str(&typing_frame(CH, true)).unwrap();
        assert_eq!(stop["state"], "stop");
    }

    #[test]
    fn an_event_frame_is_read() {
        let frame = parse_frame(
            &json!({
                "type": "event", "subscriptionId": format!("user:{CH}"), "eventId": "e1",
                "eventType": "inbox.changed", "streamKey": "user:notifications:x", "streamVersion": 4,
                "resourceId": CH, "workspaceId": CH, "payloadOmitted": true
            })
            .to_string(),
        );
        let Some(Frame::Event(event)) = frame else {
            panic!("not an event: {frame:?}");
        };
        assert_eq!(event.event_type, "inbox.changed");
        assert_eq!(event.stream_version, 4);
        assert!(event.payload_omitted);
        assert_eq!(event.workspace_id, Some(CH));
    }

    #[test]
    fn control_frames_are_read_and_junk_is_not_a_frame() {
        assert!(matches!(
            parse_frame(r#"{"type":"ready","pingIntervalMs":25000,"idleTimeoutMs":75000}"#),
            Some(Frame::Ready { ping_interval: Some(p), idle_timeout: Some(i) })
                if p == Duration::from_secs(25) && i == Duration::from_secs(75)
        ));
        assert_eq!(parse_frame(r#"{"type":"ping"}"#), Some(Frame::Ping));
        assert_eq!(
            parse_frame(r#"{"type":"something-new"}"#),
            Some(Frame::Unknown)
        );
        assert_eq!(parse_frame("not json"), None);
        // An event with no stream version cannot be ordered: dropped rather than guessed.
        assert_eq!(
            parse_frame(r#"{"type":"event","subscriptionId":"a","eventId":"b"}"#),
            None
        );
    }

    #[test]
    fn a_typing_frame_carries_who_and_for_how_long() {
        let frame = parse_frame(
            &json!({"type":"typing","subscriptionId":format!("channel:{CH}"),"userId":CH,"expiresInMs":5000})
                .to_string(),
        );
        assert!(matches!(
            frame,
            Some(Frame::Typing { user_id, expires_in, .. })
                if user_id == CH && expires_in == Duration::from_secs(5)
        ));
    }
}
