//! The app's end of the realtime socket. One [`Realtime`] belongs to a signed-in shell: it opens the socket, keeps
//! the subscriptions in step with what is on screen (the workspace, the person's own stream, the open conversation),
//! and turns every frame into cache invalidations through [`nx_realtime::mapping`]. Views never read frames: they
//! read the cache, which this keeps fresh, and the typing indicators, which live here.
use crate::chat_state::Typers;
use gpui_kit::{App, AppContext, Context, Entity};
use nx_api::{Api, cache::QueryCache};
use nx_realtime::{Incoming, Open, Options, RecoverReason, Recovery, Scope, State, mapping, start};
use std::time::{Duration, Instant};
use uuid::Uuid;

pub struct Realtime {
    handle: Option<nx_realtime::Handle>,
    open: Open,
    user: Option<Uuid>,
    channel: Option<Uuid>,
    state: State,
    /// How many times the socket was lost after it had been open: a subscription confirmed after one has to read
    /// what it missed, while the first confirmation of a launch comes right after the screens fetched.
    reconnects: u32,
    typers: Typers,
    /// Events delivered so far; a proof reads it.
    events: u64,
}

impl Realtime {
    /// Opens the socket of a signed-in person. `user` is their user id (the id of their own stream), `account` their
    /// account (the id the account-scoped cache keys carry).
    pub fn start(
        api: &Api,
        origin: &str,
        user: Option<Uuid>,
        account: Option<Uuid>,
        workspace: Uuid,
        cx: &mut App,
    ) -> Entity<Self> {
        let (handle, mut incoming) = start(
            api.handle(),
            api.session().clone(),
            Options::for_origin(origin),
        );
        let entity = cx.new(|_| Self {
            handle: Some(handle),
            open: Open { account, workspace },
            user,
            channel: None,
            state: State::Connecting,
            reconnects: 0,
            typers: Typers::default(),
            events: 0,
        });
        entity.update(cx, |this, _| this.sync());
        let weak = entity.downgrade();
        cx.spawn(async move |cx| {
            while let Some(frame) = incoming.recv().await {
                if weak.update(cx, |this, cx| this.apply(frame, cx)).is_err() {
                    break;
                }
            }
        })
        .detach();
        entity
    }

    /// A [`Realtime`] with no socket, for tests and the screenshot harness: frames are fed in through [`Realtime::apply`].
    pub fn offline(
        user: Option<Uuid>,
        account: Option<Uuid>,
        workspace: Uuid,
        cx: &mut App,
    ) -> Entity<Self> {
        cx.new(|_| Self {
            handle: None,
            open: Open { account, workspace },
            user,
            channel: None,
            state: State::Open,
            reconnects: 0,
            typers: Typers::default(),
            events: 0,
        })
    }

    pub fn state(&self) -> State {
        self.state
    }

    pub fn events(&self) -> u64 {
        self.events
    }

    pub fn open(&self) -> Open {
        self.open
    }

    /// The scopes the app wants right now.
    pub fn scopes(&self) -> Vec<Scope> {
        let mut scopes = vec![Scope::Workspace(self.open.workspace)];
        scopes.extend(self.user.map(Scope::User));
        scopes.extend(self.channel.map(Scope::Channel));
        scopes
    }

    fn sync(&self) {
        if let Some(handle) = &self.handle {
            handle.set_scopes(self.scopes());
        }
    }

    /// Another workspace is on screen.
    pub fn set_workspace(&mut self, workspace: Uuid, cx: &mut Context<Self>) {
        if self.open.workspace != workspace {
            self.open.workspace = workspace;
            self.channel = None;
            self.sync();
            cx.notify();
        }
    }

    /// The conversation on screen, or none.
    pub fn set_channel(&mut self, channel: Option<Uuid>, cx: &mut Context<Self>) {
        if self.channel != channel {
            self.channel = channel;
            self.sync();
            cx.notify();
        }
    }

    /// Who is typing in `channel` right now.
    pub fn typing(&self, channel: Uuid) -> Vec<Uuid> {
        self.typers.active(channel, Instant::now())
    }

    /// The person types in `channel` (a keystroke) or stopped.
    pub fn signal_typing(&self, channel: Uuid, stopped: bool) {
        if let Some(handle) = &self.handle {
            handle.typing(channel, stopped);
        }
    }

    /// One thing the socket said.
    pub fn apply(&mut self, frame: Incoming, cx: &mut Context<Self>) {
        match frame {
            Incoming::State(state) => {
                if state == State::Reconnecting && self.state == State::Open {
                    self.reconnects += 1;
                }
                self.state = state;
                cx.notify();
            }
            Incoming::Event(event) => {
                self.events += 1;
                for key in mapping::invalidations(&event, &self.open) {
                    QueryCache::invalidate(cx, &key);
                }
            }
            Incoming::Recover { scope, reason } => {
                let why = match reason {
                    RecoverReason::Subscribed => {
                        // A channel read may predate its subscription; the first confirmation of the workspace and
                        // the person's streams at launch follows fetches that were just made.
                        if self.reconnects == 0 && !matches!(scope, Scope::Channel(_)) {
                            return;
                        }
                        Recovery::Subscribed
                    }
                    RecoverReason::Stream(gap) => Recovery::Stream(gap),
                    RecoverReason::PermissionLost => Recovery::PermissionLost,
                    RecoverReason::Failed => return,
                };
                for key in mapping::recovery(&scope, why, &self.open) {
                    QueryCache::invalidate(cx, &key);
                }
            }
            Incoming::Typing {
                channel,
                user,
                expires_in,
            } => {
                let now = Instant::now();
                self.typers.start(channel, user, now, expires_in);
                cx.notify();
                // Redraw when the indicator ends, with nothing else to wake the view.
                let weak = cx.weak_entity();
                cx.spawn(async move |_, cx| {
                    cx.background_executor()
                        .timer(expires_in + Duration::from_millis(50))
                        .await;
                    weak.update(cx, |_, cx| cx.notify()).ok();
                })
                .detach();
            }
            Incoming::AccessChanged { workspace } => {
                if workspace == self.open.workspace {
                    QueryCache::invalidate(cx, &nx_api::keys::workspace_root(workspace));
                }
                if let Some(account) = self.open.account {
                    QueryCache::invalidate(cx, &nx_api::keys::inbox_summary(account));
                }
            }
        }
    }
}
