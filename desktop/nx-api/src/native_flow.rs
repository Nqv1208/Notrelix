//! The native sign-in handoff: a provider or company sign-in runs in the system browser and comes back to the app as
//! `notrelix://auth/callback?code=...` (or `?error=<errorCode>`). The app trades the one-time code and its PKCE
//! verifier for the session at `POST /auth/native/exchange`.
//!
//! The rules live here, with no UI and no clock in them:
//! - a callback is accepted only while a flow started by this process is pending, and only once;
//! - a deep link never does anything on its own: with no pending flow it is dropped, whatever it says;
//! - the verifier is a [`Secret`]: it is never formatted, logged or put in an error.
//!
//! The start answers a `flowId` and the callback carries it back as `&flow=<flowId>` (on a code and on an error). A
//! callback whose flow id is not the pending flow's is ignored and the flow stays pending. Until the backend sends the
//! id, a flow started without one accepts a callback without one (`shortcut: the id is optional while the backend
//! lane lands, make it required once the start always answers it`). A code that is not ours also fails at the
//! exchange: the server only redeems a code for the verifier of the challenge the flow started with.
use crate::{ApiError, Secret};
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use sha2::{Digest, Sha256};
use std::{fmt, time::Duration};

/// The one return address the backend accepts for a native start.
pub const RETURN_URI: &str = "notrelix://auth/callback";

/// How long a started flow waits for the browser before it is dropped.
pub const FLOW_TIMEOUT: Duration = Duration::from_secs(10 * 60);

/// A PKCE pair (RFC 7636, method S256).
pub struct Pkce {
    verifier: Secret,
    challenge: String,
}

impl Pkce {
    /// 32 random bytes, base64url without padding: a 43-character verifier.
    pub fn generate() -> Result<Self, ApiError> {
        let mut bytes = [0u8; 32];
        getrandom::fill(&mut bytes)
            .map_err(|_| ApiError::unexpected("no random source for the sign-in"))?;
        Ok(Self::from_verifier(&URL_SAFE_NO_PAD.encode(bytes)))
    }

    pub fn from_verifier(verifier: &str) -> Self {
        let challenge = URL_SAFE_NO_PAD.encode(Sha256::digest(verifier.as_bytes()));
        Self {
            verifier: Secret::new(verifier),
            challenge,
        }
    }

    /// Goes in the start URL; safe to show.
    pub fn challenge(&self) -> &str {
        &self.challenge
    }
}

impl fmt::Debug for Pkce {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("Pkce")
            .field("challenge", &self.challenge)
            .field("verifier", &self.verifier)
            .finish()
    }
}

/// What the browser sent back.
#[derive(Debug, PartialEq, Eq)]
pub enum Callback {
    Code(Secret),
    /// The backend's `errorCode`, exactly as sent. Callers map it to copy and never show it.
    Error(String),
}

/// A callback and the flow id it names, if it names one.
#[derive(Debug, PartialEq, Eq)]
pub struct Parsed {
    pub callback: Callback,
    pub flow: Option<String>,
}

/// Reads `notrelix://auth/callback?code=...[&flow=...]` or `?error=...[&flow=...]`. Anything else (another scheme,
/// host or path, no parameter, both parameters, a code or flow id of the wrong shape) is `None`.
pub fn parse_callback(raw: &str) -> Option<Parsed> {
    let url = reqwest::Url::parse(raw).ok()?;
    if url.scheme() != "notrelix"
        || url.host_str() != Some("auth")
        || url.path() != "/callback"
        || url.port().is_some()
        || !url.username().is_empty()
        || url.password().is_some()
    {
        return None;
    }
    let mut code = None;
    let mut error = None;
    let mut flow = None;
    for (key, value) in url.query_pairs() {
        match &*key {
            "flow" if flow.is_none() => flow = Some(value.into_owned()),
            "code" if code.is_none() => code = Some(value.into_owned()),
            "error" if error.is_none() => error = Some(value.into_owned()),
            _ => {}
        }
    }
    if flow.as_deref().is_some_and(|f| !is_flow_id(f)) {
        return None;
    }
    let callback = match (code, error) {
        (Some(code), None) if is_code(&code) => Callback::Code(Secret::new(code)),
        (None, Some(error)) if is_error_code(&error) => Callback::Error(error),
        _ => return None,
    };
    Some(Parsed { callback, flow })
}

/// The backend's one-time code is base64url; anything else is not worth sending to the server.
fn is_code(value: &str) -> bool {
    (16..=128).contains(&value.len())
        && value
            .bytes()
            .all(|b| b.is_ascii_alphanumeric() || b == b'-' || b == b'_')
}

fn is_flow_id(value: &str) -> bool {
    (1..=128).contains(&value.len())
        && value
            .bytes()
            .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'-' | b'_'))
}

fn is_error_code(value: &str) -> bool {
    (1..=64).contains(&value.len())
        && value
            .bytes()
            .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'-' | b'_'))
}

/// A flow the app started and is waiting on.
struct Flow {
    id: u64,
    pkce: Pkce,
    /// What the backend's start answered; the callback must carry it back.
    flow_id: Option<String>,
}

/// What `begin` hands the caller to start the browser with.
#[derive(Debug, PartialEq, Eq)]
pub struct Started {
    /// Names this flow: a timeout for an older flow must not end a newer one.
    pub id: u64,
    pub challenge: String,
}

/// A callback that belongs to the pending flow, which is now spent.
#[derive(Debug, PartialEq, Eq)]
pub enum Accepted {
    Exchange { code: Secret, verifier: Secret },
    Failed(String),
}

/// The flow this process started and is waiting on: at most one.
#[derive(Default)]
pub struct Handoff {
    pending: Option<Flow>,
    issued: u64,
}

impl fmt::Debug for Handoff {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("Handoff")
            .field("pending", &self.pending.as_ref().map(|flow| flow.id))
            .finish()
    }
}

impl Handoff {
    /// Starts a flow. A flow already pending is dropped: only the newest one can be answered.
    pub fn begin(&mut self) -> Result<Started, ApiError> {
        let pkce = Pkce::generate()?;
        Ok(self.begin_with(pkce))
    }

    pub fn begin_with(&mut self, pkce: Pkce) -> Started {
        self.begin_with_flow(pkce, None)
    }

    /// Starts a flow the backend named `flow_id`: only a callback that names it is accepted.
    pub fn begin_with_flow(&mut self, pkce: Pkce, flow_id: Option<String>) -> Started {
        self.issued += 1;
        let started = Started {
            id: self.issued,
            challenge: pkce.challenge().to_owned(),
        };
        self.pending = Some(Flow {
            id: self.issued,
            pkce,
            flow_id,
        });
        started
    }

    pub fn is_pending(&self) -> bool {
        self.pending.is_some()
    }

    pub fn cancel(&mut self) {
        self.pending = None;
    }

    /// The wait for flow `id` ran out. `false` when that flow is no longer the pending one.
    pub fn expire(&mut self, id: u64) -> bool {
        if self.pending.as_ref().is_some_and(|flow| flow.id == id) {
            self.pending = None;
            return true;
        }
        false
    }

    /// A deep link arrived. `None` (and nothing changes) when there is no pending flow, the link is not a callback,
    /// or it names another flow than the pending one. Otherwise the pending flow is spent, so a second callback
    /// finds nothing.
    pub fn accept(&mut self, url: &str) -> Option<Accepted> {
        let pending = self.pending.as_ref()?;
        let Parsed { callback, flow } = parse_callback(url)?;
        if pending.flow_id.is_some() && pending.flow_id != flow {
            return None;
        }
        let flow = self.pending.take()?;
        Some(match callback {
            Callback::Code(code) => Accepted::Exchange {
                code,
                verifier: flow.pkce.verifier,
            },
            Callback::Error(error) => Accepted::Failed(error),
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    // RFC 7636, appendix B.
    const RFC_VERIFIER: &str = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    const RFC_CHALLENGE: &str = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
    const CODE: &str = "k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs";

    fn callback(query: &str) -> String {
        format!("notrelix://auth/callback?{query}")
    }

    fn read(url: &str) -> Option<Callback> {
        parse_callback(url).map(|parsed| parsed.callback)
    }

    fn pending() -> Handoff {
        let mut handoff = Handoff::default();
        handoff.begin_with(Pkce::from_verifier(RFC_VERIFIER));
        handoff
    }

    #[test]
    fn the_challenge_is_the_s256_of_the_verifier() {
        assert_eq!(Pkce::from_verifier(RFC_VERIFIER).challenge(), RFC_CHALLENGE);
    }

    #[test]
    fn a_generated_pair_has_the_shape_the_backend_accepts_and_differs_each_time() {
        let a = Pkce::generate().expect("random source");
        let b = Pkce::generate().expect("random source");
        assert_eq!(a.verifier.expose().len(), 43);
        assert_eq!(a.challenge().len(), 43);
        assert_ne!(a.challenge(), b.challenge());
        let from_verifier = Pkce::from_verifier(a.verifier.expose());
        assert_eq!(from_verifier.challenge(), a.challenge());
        for c in a.verifier.expose().chars().chain(a.challenge().chars()) {
            assert!(c.is_ascii_alphanumeric() || c == '-' || c == '_', "{c}");
        }
    }

    #[test]
    fn the_verifier_never_shows_in_debug_output() {
        let mut handoff = Handoff::default();
        let pkce = Pkce::from_verifier(RFC_VERIFIER);
        let shown = format!("{pkce:?}");
        assert!(!shown.contains(RFC_VERIFIER));
        assert!(shown.contains("redacted"));
        handoff.begin_with(pkce);
        assert!(!format!("{handoff:?}").contains(RFC_VERIFIER));
        let accepted = handoff.accept(&callback(&format!("code={CODE}")));
        let shown = format!("{accepted:?}");
        assert!(
            !shown.contains(RFC_VERIFIER) && !shown.contains(CODE),
            "{shown}"
        );
    }

    #[test]
    fn a_callback_is_read_for_its_code_or_its_error_and_nothing_else() {
        assert_eq!(
            read(&callback(&format!("code={CODE}"))),
            Some(Callback::Code(Secret::new(CODE)))
        );
        assert_eq!(
            read(&callback("error=identity.oauth.denied")),
            Some(Callback::Error("identity.oauth.denied".to_owned()))
        );
        // The error code is percent-encoded by the backend.
        assert_eq!(
            read(&callback("error=identity.oauth.state%2Dinvalid")),
            Some(Callback::Error("identity.oauth.state-invalid".to_owned()))
        );
        for bad in [
            "notrelix://auth/callback",
            "notrelix://auth/callback?",
            "notrelix://auth/callback?state=1",
            "notrelix://auth/callback?code=",
            "notrelix://auth/callback?code=short",
            "notrelix://auth/callback?code=has%20space%20and%20symbols%21%21%21%21",
            "notrelix://auth/callback?error=",
            "notrelix://auth/callback?error=a%20b",
            "notrelix://auth/callback?code=k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs&error=identity.oauth.denied",
            "notrelix://auth/other?code=k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs",
            "notrelix://evil/callback?code=k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs",
            "notrelix://user@auth/callback?code=k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs",
            "notrelix://auth:80/callback?code=k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs",
            "https://auth/callback?code=k3Jd9sLq0xVbN7aT2uYwEoPz5mCrHg1iFhXtQ4yBeKs",
            "not a url",
            "",
        ] {
            assert_eq!(read(bad), None, "{bad}");
        }
    }

    #[test]
    fn a_callback_with_no_pending_flow_is_rejected() {
        let mut handoff = Handoff::default();
        assert_eq!(handoff.accept(&callback(&format!("code={CODE}"))), None);
        assert_eq!(
            handoff.accept(&callback("error=identity.oauth.denied")),
            None
        );
        assert!(!handoff.is_pending());
    }

    #[test]
    fn a_pending_flow_is_single_use() {
        let mut handoff = pending();
        let first = handoff.accept(&callback(&format!("code={CODE}")));
        assert_eq!(
            first,
            Some(Accepted::Exchange {
                code: Secret::new(CODE),
                verifier: Secret::new(RFC_VERIFIER),
            })
        );
        assert!(!handoff.is_pending());
        assert_eq!(
            handoff.accept(&callback(&format!("code={CODE}"))),
            None,
            "a second callback is ignored"
        );
        assert_eq!(
            handoff.accept(&callback("error=identity.oauth.denied")),
            None
        );
    }

    #[test]
    fn an_error_callback_spends_the_flow_too() {
        let mut handoff = pending();
        assert_eq!(
            handoff.accept(&callback("error=identity.oauth.denied")),
            Some(Accepted::Failed("identity.oauth.denied".to_owned()))
        );
        assert_eq!(handoff.accept(&callback(&format!("code={CODE}"))), None);
    }

    #[test]
    fn a_link_that_is_not_a_callback_leaves_the_flow_pending() {
        let mut handoff = pending();
        assert_eq!(handoff.accept("notrelix://auth/callback?junk=1"), None);
        assert_eq!(handoff.accept("notrelix://board/123"), None);
        assert!(handoff.is_pending(), "the real callback can still arrive");
    }

    #[test]
    fn cancel_drops_the_flow_and_a_late_callback_is_ignored() {
        let mut handoff = pending();
        handoff.cancel();
        assert_eq!(handoff.accept(&callback(&format!("code={CODE}"))), None);
    }

    #[test]
    fn a_new_flow_replaces_the_old_one_and_only_its_own_timeout_ends_it() {
        let mut handoff = Handoff::default();
        let first = handoff.begin_with(Pkce::from_verifier(RFC_VERIFIER));
        let second = handoff.begin_with(Pkce::from_verifier("another-verifier"));
        assert_ne!(first.id, second.id);
        assert!(!handoff.expire(first.id), "the first flow's timer is stale");
        assert!(handoff.is_pending());
        assert!(handoff.expire(second.id));
        assert!(!handoff.is_pending());
        assert_eq!(handoff.accept(&callback(&format!("code={CODE}"))), None);
    }

    #[test]
    fn the_wait_is_ten_minutes() {
        assert_eq!(FLOW_TIMEOUT, Duration::from_secs(600));
    }

    fn named(flow_id: &str) -> Handoff {
        let mut handoff = Handoff::default();
        handoff.begin_with_flow(Pkce::from_verifier(RFC_VERIFIER), Some(flow_id.to_owned()));
        handoff
    }

    #[test]
    fn a_callback_names_its_flow_on_a_code_and_on_an_error() {
        let parsed = parse_callback(&callback(&format!("code={CODE}&flow=f-1_A"))).expect("parsed");
        assert_eq!(parsed.flow.as_deref(), Some("f-1_A"));
        let parsed =
            parse_callback(&callback("error=identity.oauth.denied&flow=f-1_A")).expect("parsed");
        assert_eq!(parsed.flow.as_deref(), Some("f-1_A"));
        assert_eq!(
            parse_callback(&callback(&format!("code={CODE}")))
                .expect("parsed")
                .flow,
            None
        );
        for bad in ["flow=", "flow=a%20b", "flow=a.b"] {
            assert_eq!(
                parse_callback(&callback(&format!("code={CODE}&{bad}"))),
                None,
                "{bad}"
            );
        }
    }

    #[test]
    fn a_callback_for_another_flow_is_ignored_and_the_flow_stays_pending() {
        let mut handoff = named("flow-1");
        for other in [
            format!("code={CODE}&flow=flow-2"),
            format!("code={CODE}"),
            "error=identity.oauth.denied&flow=flow-2".to_owned(),
            "error=identity.oauth.denied".to_owned(),
        ] {
            assert_eq!(handoff.accept(&callback(&other)), None, "{other}");
            assert!(handoff.is_pending(), "{other}");
        }
        assert!(matches!(
            handoff.accept(&callback(&format!("code={CODE}&flow=flow-1"))),
            Some(Accepted::Exchange { .. })
        ));
        assert!(!handoff.is_pending());
    }

    #[test]
    fn an_error_for_the_pending_flow_is_accepted_once() {
        let mut handoff = named("flow-1");
        assert_eq!(
            handoff.accept(&callback("error=identity.oauth.denied&flow=flow-1")),
            Some(Accepted::Failed("identity.oauth.denied".to_owned()))
        );
        assert_eq!(
            handoff.accept(&callback("error=identity.oauth.denied&flow=flow-1")),
            None
        );
    }

    #[test]
    fn a_flow_started_without_an_id_still_takes_a_callback_without_one() {
        let mut handoff = pending();
        assert!(matches!(
            handoff.accept(&callback(&format!("code={CODE}"))),
            Some(Accepted::Exchange { .. })
        ));
    }
}
