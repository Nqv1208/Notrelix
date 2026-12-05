//! The session: who is signed in and the tokens that prove it.
//!
//! The access token lives in memory only. The refresh token lives in memory and in the [`Vault`] (the Keychain).
//! A 401 on any call refreshes once and replays the call; N concurrent 401s share one refresh, because the first
//! one in rotates the token and the others find the epoch already moved on. Only the server refusing the refresh
//! token signs the person out; an unreachable server leaves the session alone for the next try.
//!
//! Tokens are [`Secret`]s and are never formatted, logged or put in an error.
use crate::{
    API_VERSION, ApiError, Secret,
    error::ErrorKind,
    generated::{
        Client,
        types::{
            NotrelixApiContractsIdentityAuthSessionResponse as SessionWire,
            NotrelixApiEndpointsIdentityAuthCommandsRefreshTokenRequest as RefreshBody,
        },
    },
    vault::{FirstLaunch, Vault},
};
use progenitor_client::{ClientHooks, ClientInfo, OperationInfo};
use reqwest::{
    Request, Response, StatusCode,
    header::{AUTHORIZATION, HeaderValue},
};
use std::{
    fmt,
    sync::{Arc, Mutex, MutexGuard},
};
use tokio::sync::{Mutex as AsyncMutex, watch};

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SessionUser {
    pub id: String,
    pub email: String,
    pub name: String,
    pub avatar_url: Option<String>,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Status {
    /// Launch: the Keychain has not been read yet.
    Restoring,
    SignedOut,
    SignedIn,
}

/// Why the person is signed out: they chose to, or the server ended the session.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum SignedOutReason {
    SignedOut,
    Expired,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Snapshot {
    pub status: Status,
    pub reason: Option<SignedOutReason>,
    pub user: Option<SessionUser>,
    /// Changes at every sign-in: state kept for the previous person must not be reused.
    pub generation: u64,
}

/// What a sign-in or a refresh hands the session.
#[derive(Clone, Debug)]
pub struct Tokens {
    pub access: Secret,
    pub refresh: Secret,
    pub user: Option<SessionUser>,
}

impl Tokens {
    /// Reads a login, second-step or refresh answer. `None` when it carries no tokens.
    pub fn from_wire(wire: SessionWire) -> Option<Self> {
        let access = wire.access_token.filter(|t| !t.is_empty())?;
        let refresh = wire.refresh_token.filter(|t| !t.is_empty())?;
        Some(Self {
            access: Secret::new(access),
            refresh: Secret::new(refresh),
            user: wire.user.map(|u| SessionUser {
                id: u.id.to_string(),
                email: u.email.unwrap_or_default(),
                name: u.name.unwrap_or_default(),
                avatar_url: u.avatar_url,
            }),
        })
    }
}

/// Why a refresh did not produce tokens.
#[derive(Debug)]
enum RefreshFailure {
    /// There is no refresh token: nobody is signed in.
    NoSession,
    /// The server refused the token (invalid, expired or already rotated). The session is over.
    Refused,
    /// The server could not be reached or failed; the session is untouched.
    Unavailable(ApiError),
}

#[derive(Default)]
struct Core {
    access: Option<Secret>,
    refresh: Option<Secret>,
    /// Bumped each time tokens are adopted or wiped. A call that sees it unchanged after a 401 is the one that
    /// refreshes; a call that sees it moved was overtaken by another refresh and just replays.
    epoch: u64,
    /// Bumped at every wipe: an answer that comes back after one belongs to a session that is gone.
    wipes: u64,
    generation: u64,
}

struct Shared {
    http: reqwest::Client,
    base: String,
    vault: Arc<Vault>,
    first_launch: Arc<dyn FirstLaunch>,
    core: Mutex<Core>,
    /// Held while a refresh runs; this is what makes it single flight.
    gate: AsyncMutex<()>,
    state: watch::Sender<Snapshot>,
}

#[derive(Clone)]
pub struct Session {
    shared: Arc<Shared>,
}

impl fmt::Debug for Session {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.debug_struct("Session")
            .field("status", &self.snapshot().status)
            .finish_non_exhaustive()
    }
}

impl Session {
    pub fn new(
        base: &str,
        http: reqwest::Client,
        vault: Arc<Vault>,
        first_launch: Arc<dyn FirstLaunch>,
    ) -> Self {
        let (state, _) = watch::channel(Snapshot {
            status: Status::Restoring,
            reason: None,
            user: None,
            generation: 0,
        });
        Self {
            shared: Arc::new(Shared {
                http,
                base: base.trim_end_matches('/').to_owned(),
                vault,
                first_launch,
                core: Mutex::new(Core::default()),
                gate: AsyncMutex::new(()),
                state,
            }),
        }
    }

    pub fn snapshot(&self) -> Snapshot {
        self.shared.state.borrow().clone()
    }

    /// Wakes on every change of status, user or generation.
    pub fn subscribe(&self) -> watch::Receiver<Snapshot> {
        self.shared.state.subscribe()
    }

    fn core(&self) -> MutexGuard<'_, Core> {
        // A panic while holding the lock cannot leave `Core` half-written (every update is a plain assignment).
        self.shared
            .core
            .lock()
            .unwrap_or_else(|poisoned| poisoned.into_inner())
    }

    fn publish(&self, change: impl FnOnce(&mut Snapshot)) {
        self.shared.state.send_modify(change);
    }

    async fn blocking<T: Send + 'static>(
        &self,
        work: impl FnOnce(&Vault) -> T + Send + 'static,
    ) -> Option<T> {
        let vault = self.shared.vault.clone();
        tokio::task::spawn_blocking(move || work(&vault)).await.ok()
    }

    /// Launch: reads the Keychain and, when it holds a refresh token, rotates it. Runs once.
    pub async fn restore(&self) {
        if self.shared.first_launch.is_first_launch() {
            self.blocking(|v| v.clear()).await;
            if self.shared.first_launch.mark_launched().is_err() {
                crate::note("cannot write the launch marker");
            }
        }
        let stored = self
            .blocking(|v| v.read())
            .await
            .and_then(Result::ok)
            .flatten();
        let Some(stored) = stored else {
            self.publish(|s| {
                s.status = Status::SignedOut;
                s.reason = None;
            });
            return;
        };
        let epoch = {
            let mut core = self.core();
            core.refresh = Some(Secret::new(stored));
            core.epoch
        };
        match self.refresh_if_stale(epoch).await {
            Ok(()) => self.open(),
            // `rotate` already signed the person out.
            Err(RefreshFailure::Refused | RefreshFailure::NoSession) => {}
            // Offline at launch: the token is still ours. Stay in; the first call refreshes again.
            Err(RefreshFailure::Unavailable(_)) => self.open(),
        }
    }

    /// A sign-in or second step succeeded: keep the tokens and open the session.
    pub async fn start(&self, tokens: Tokens) {
        let user = tokens.user.clone();
        self.adopt(tokens).await;
        let generation = {
            let mut core = self.core();
            core.generation += 1;
            core.generation
        };
        self.publish(|s| {
            s.status = Status::SignedIn;
            s.reason = None;
            s.user = user;
            s.generation = generation;
        });
    }

    fn open(&self) {
        let generation = {
            let mut core = self.core();
            core.generation += 1;
            core.generation
        };
        self.publish(|s| {
            s.status = Status::SignedIn;
            s.reason = None;
            s.generation = generation;
        });
    }

    /// Stores the rotated refresh token before anyone is told: a crash after the answer must not strand the old one.
    async fn adopt(&self, tokens: Tokens) {
        let refresh = tokens.refresh.expose().to_owned();
        let stored = self.blocking(move |v| v.write(&refresh)).await;
        if !matches!(stored, Some(Ok(()))) {
            // The session still works this run; it just will not survive a relaunch. Nothing secret in the line.
            crate::note("the refresh token could not be saved to the Keychain");
        }
        let mut core = self.core();
        core.access = Some(tokens.access);
        core.refresh = Some(tokens.refresh);
        core.epoch += 1;
    }

    async fn clear_local(&self, reason: SignedOutReason) -> (Option<Secret>, Option<Secret>) {
        let held = {
            let mut core = self.core();
            core.wipes += 1;
            core.epoch += 1;
            (core.access.take(), core.refresh.take())
        };
        self.publish(|s| {
            s.status = Status::SignedOut;
            s.reason = Some(reason);
            s.user = None;
        });
        if !matches!(self.blocking(|v| v.clear()).await, Some(Ok(()))) {
            crate::note("the Keychain item could not be cleared");
        }
        held
    }

    /// The person chose to sign out. Local state goes first, so they are out even when the server is unreachable;
    /// the server-side revoke is best effort.
    pub async fn sign_out(&self) {
        let (access, refresh) = self.clear_local(SignedOutReason::SignedOut).await;
        let Some(access) = access else { return };
        let body = RefreshBody {
            refresh_token: refresh.map(|r| r.expose().to_owned()),
        };
        let _ = self
            .shared
            .http
            .post(format!("{}/api/v1/auth/logout", self.shared.base))
            .header("api-version", API_VERSION)
            .bearer_auth(access.expose())
            .json(&body)
            .send()
            .await;
    }

    pub fn access_token_present(&self) -> bool {
        self.core().access.is_some()
    }

    /// Drops the in-memory access token, as if it had been lost. The next call refreshes before it is sent.
    pub fn forget_access_token(&self) {
        self.core().access = None;
    }

    /// Swaps the access token for one the server will refuse, as if it had expired. The next call gets a 401,
    /// refreshes once and replays. For proofs against a real backend.
    #[doc(hidden)]
    pub fn expire_access_token(&self) {
        self.core().access = Some(Secret::new("expired"));
    }

    /// Makes sure an access token is held, refreshing when only the refresh token is. Fails with the reason a
    /// call could not be authenticated: `Network` when the server is out of reach, `Unauthorized` when the
    /// session is over.
    pub async fn ensure_access(&self) -> Result<(), ApiError> {
        let epoch = {
            let core = self.core();
            if core.access.is_some() {
                return Ok(());
            }
            core.epoch
        };
        match self.refresh_if_stale(epoch).await {
            Ok(()) => Ok(()),
            Err(RefreshFailure::Unavailable(error)) => Err(error),
            Err(RefreshFailure::Refused | RefreshFailure::NoSession) => {
                Err(ApiError::new(ErrorKind::Unauthorized))
            }
        }
    }

    /// The access token a long-lived connection (the realtime socket) presents, with the epoch it belongs to, refreshing
    /// first when only the refresh token is held. Hand the epoch back to [`Session::refresh_after`] when the server
    /// refuses the token.
    pub async fn bearer(&self) -> Result<(Secret, u64), ApiError> {
        self.ensure_access().await?;
        let core = self.core();
        match &core.access {
            Some(token) => Ok((token.clone(), core.epoch)),
            None => Err(ApiError::new(ErrorKind::Unauthorized)),
        }
    }

    /// The server refused the token of `epoch`: refresh once (single flight, shared with every HTTP call). When
    /// another caller already moved the epoch on this is a no-op. A refused refresh token signs the person out.
    pub async fn refresh_after(&self, epoch: u64) -> Result<(), ApiError> {
        match self.refresh_if_stale(epoch).await {
            Ok(()) => Ok(()),
            Err(RefreshFailure::Unavailable(error)) => Err(error),
            Err(RefreshFailure::Refused | RefreshFailure::NoSession) => {
                Err(ApiError::new(ErrorKind::Unauthorized))
            }
        }
    }

    /// The server keeps refusing a freshly refreshed token: end the session cleanly, as a refused refresh does.
    pub async fn end_expired(&self) {
        self.clear_local(SignedOutReason::Expired).await;
    }

    /// Single flight: concurrent callers that saw the same epoch share one refresh.
    async fn refresh_if_stale(&self, seen_epoch: u64) -> Result<(), RefreshFailure> {
        let _gate = self.shared.gate.lock().await;
        {
            let core = self.core();
            if core.refresh.is_none() {
                return Err(RefreshFailure::NoSession);
            }
            if core.epoch != seen_epoch {
                return Ok(());
            }
        }
        self.rotate().await
    }

    async fn rotate(&self) -> Result<(), RefreshFailure> {
        let (current, wipes) = {
            let core = self.core();
            match &core.refresh {
                Some(token) => (token.clone(), core.wipes),
                None => return Err(RefreshFailure::NoSession),
            }
        };
        let response = self
            .shared
            .http
            .post(format!("{}/api/v1/auth/refresh", self.shared.base))
            .header("api-version", API_VERSION)
            .json(&RefreshBody {
                refresh_token: Some(current.expose().to_owned()),
            })
            .send()
            .await
            .map_err(|e| RefreshFailure::Unavailable(e.into()))?;
        let status = response.status();
        if !status.is_success() {
            let error = ApiError::from_response(response).await;
            return Err(if is_refusal(status) {
                self.clear_local(SignedOutReason::Expired).await;
                RefreshFailure::Refused
            } else {
                RefreshFailure::Unavailable(error)
            });
        }
        let wire: SessionWire = response
            .json()
            .await
            .map_err(|e| RefreshFailure::Unavailable(e.into()))?;
        let Some(tokens) = Tokens::from_wire(wire) else {
            return Err(RefreshFailure::Unavailable(ApiError::unexpected(
                "the refresh answer carried no tokens",
            )));
        };
        // Signed out while the call was out: the answer belongs to a session that is gone.
        if self.core().wipes != wipes {
            return Err(RefreshFailure::NoSession);
        }
        let user = tokens.user.clone();
        self.adopt(tokens).await;
        if let Some(user) = user {
            self.publish(|s| s.user = Some(user));
        }
        Ok(())
    }

    /// Sends `request` with the bearer token; on a 401 refreshes once (single flight) and replays it.
    pub async fn execute(
        &self,
        http: &reqwest::Client,
        mut request: Request,
    ) -> reqwest::Result<Response> {
        let replay = request.try_clone();
        let (token, epoch) = {
            let core = self.core();
            (core.access.clone(), core.epoch)
        };
        if let Some(token) = &token {
            attach(&mut request, token);
        }
        let response = http.execute(request).await?;
        if response.status() != StatusCode::UNAUTHORIZED || token.is_none() {
            return Ok(response);
        }
        let Some(mut replay) = replay else {
            return Ok(response);
        };
        if self.refresh_if_stale(epoch).await.is_err() {
            return Ok(response);
        }
        let Some(fresh) = self.core().access.clone() else {
            return Ok(response);
        };
        attach(&mut replay, &fresh);
        http.execute(replay).await
    }
}

/// A 4xx other than "slow down" says the token itself is no good.
fn is_refusal(status: StatusCode) -> bool {
    status.is_client_error()
        && status != StatusCode::TOO_MANY_REQUESTS
        && status != StatusCode::REQUEST_TIMEOUT
}

fn attach(request: &mut Request, token: &Secret) {
    if let Ok(mut value) = HeaderValue::from_str(&format!("Bearer {}", token.expose())) {
        // Marked sensitive so `reqwest` prints it as such in its own `Debug` output.
        value.set_sensitive(true);
        request.headers_mut().insert(AUTHORIZATION, value);
    }
}

/// Every generated call goes through the session: bearer token on the way out, one refresh and replay on a 401.
impl ClientHooks<Session> for Client {
    async fn exec(&self, request: Request, _info: &OperationInfo) -> reqwest::Result<Response> {
        self.inner().execute(self.client(), request).await
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn wire(access: Option<&str>, refresh: Option<&str>) -> SessionWire {
        SessionWire {
            access_token: access.map(str::to_owned),
            refresh_token: refresh.map(str::to_owned),
            ..SessionWire::default()
        }
    }

    #[test]
    fn an_answer_without_both_tokens_opens_no_session() {
        assert!(Tokens::from_wire(wire(None, Some("r"))).is_none());
        assert!(Tokens::from_wire(wire(Some("a"), None)).is_none());
        assert!(Tokens::from_wire(wire(Some(""), Some("r"))).is_none());
        assert!(Tokens::from_wire(wire(Some("a"), Some("r"))).is_some());
    }

    #[test]
    fn only_a_refusal_of_the_token_ends_a_session() {
        for refused in [400, 401, 403, 404] {
            assert!(
                is_refusal(StatusCode::from_u16(refused).unwrap()),
                "{refused}"
            );
        }
        for kept in [408, 429, 500, 502, 503] {
            assert!(!is_refusal(StatusCode::from_u16(kept).unwrap()), "{kept}");
        }
    }

    #[test]
    fn the_authorization_header_is_marked_sensitive() {
        let mut request = Request::new(reqwest::Method::GET, "http://localhost/x".parse().unwrap());
        attach(&mut request, &Secret::new("very-secret-access-token"));
        let header = request.headers().get(AUTHORIZATION).unwrap();
        assert!(header.is_sensitive());
        assert!(!format!("{request:?}").contains("very-secret-access-token"));
    }
}
