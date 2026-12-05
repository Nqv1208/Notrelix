//! The query cache: one GPUI [`Entity`] per resource key, the desktop's counterpart of the web's TanStack Query.
//!
//! The rules are the web's, so the app behaves the same:
//! - **Keys** are paths of strings (`["workspace", id, "workspace-feed", "home"]`). Invalidating a key invalidates
//!   every key it is a prefix of.
//! - **Stale while revalidate.** A view that asks for a resource gets what is cached at once and, when it is stale,
//!   a refetch starts behind it; the old data stays until the new data lands. A failed refetch keeps the data and
//!   records the error.
//! - **Invalidation** refetches the keys somebody is looking at (they hold a [`Query`]) and marks the rest stale, so
//!   their next reader refetches.
//! - **Window focus** refetches the stale keys somebody is looking at.
//! - **Optimistic updates** change cached data with [`QueryCache::update`], which hands back a [`Rollback`];
//!   [`QueryCache::mutate`] runs the write, rolls back when it fails and invalidates the keys it touched either way.
//! - **Sign-out** clears the cache. An answer that arrives after a clear belongs to the person who left and is dropped.
//!
//! Fetchers are plain closures returning a future, so the cache knows nothing of HTTP: the app binds them to
//! [`crate::Api`] and tests bind them to scripted answers. Staleness is measured against a duration the caller picks
//! (`Duration::ZERO` is always stale, `Duration::MAX` never), so tests never wait on a clock.
use crate::{ApiError, ErrorKind};
use gpui_kit::{AnyEntity, App, AppContext, Entity, Global};
use std::{
    cell::Cell,
    collections::HashMap,
    future::Future,
    pin::Pin,
    rc::Rc,
    time::{Duration, Instant},
};

pub type BoxFuture<T> = Pin<Box<dyn Future<Output = T>>>;
/// Loads one resource. Called again for every refetch.
pub type Fetch<T> = Rc<dyn Fn() -> BoxFuture<Result<T, ApiError>>>;

/// A resource key: a path of strings. `["workspace", id, "workspace-feed"]` is a prefix of
/// `["workspace", id, "workspace-feed", "home"]`.
#[derive(Clone, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub struct Key(Vec<String>);

impl Key {
    pub fn new<S: AsRef<str>>(parts: impl IntoIterator<Item = S>) -> Self {
        Self(parts.into_iter().map(|p| p.as_ref().to_owned()).collect())
    }

    pub fn parts(&self) -> &[String] {
        &self.0
    }

    pub fn starts_with(&self, prefix: &Key) -> bool {
        self.0.starts_with(&prefix.0)
    }
}

/// What one resource holds right now.
pub struct QueryState<T> {
    pub data: Option<T>,
    /// The last fetch's error. Cleared when a fetch succeeds; `data` is kept when a refetch fails.
    pub error: Option<ApiError>,
    pub fetching: bool,
    fetched_at: Option<Instant>,
    /// Invalidated: stale whatever the clock says.
    dirty: bool,
    /// Another refetch was asked for while one was running.
    restart: bool,
    /// Bumped by every optimistic write: a fetch that started before one is dropped, it would undo the write.
    token: u64,
}

impl<T> Default for QueryState<T> {
    fn default() -> Self {
        Self {
            data: None,
            error: None,
            fetching: false,
            fetched_at: None,
            dirty: false,
            restart: false,
            token: 0,
        }
    }
}

/// What a screen draws for one resource.
#[derive(Debug, PartialEq)]
pub enum Phase<'a, T> {
    /// First load: nothing to show yet.
    Loading,
    /// First load failed: nothing to show.
    Failed(&'a ApiError),
    Ready {
        data: &'a T,
        /// A refetch is running behind the data.
        refreshing: bool,
        /// The last refetch could not reach the server: the data is what was cached.
        offline: bool,
    },
}

impl<T> QueryState<T> {
    pub fn phase(&self) -> Phase<'_, T> {
        match (&self.data, &self.error) {
            (Some(data), error) => Phase::Ready {
                data,
                refreshing: self.fetching,
                offline: error.as_ref().is_some_and(|e| e.kind == ErrorKind::Network),
            },
            (None, Some(error)) if !self.fetching => Phase::Failed(error),
            (None, _) => Phase::Loading,
        }
    }

    fn is_stale(&self, stale_time: Duration) -> bool {
        self.dirty
            || self
                .fetched_at
                .is_none_or(|at| stale_time != Duration::MAX && at.elapsed() >= stale_time)
    }
}

/// Whether the server could be reached the last time the app asked. The shell shows its offline banner from it.
#[derive(Default)]
pub struct Online {
    pub offline: bool,
}

/// Counts the views looking at a key; the key is "active" while one exists.
struct Lease(Rc<Cell<usize>>);

impl Lease {
    fn take(count: &Rc<Cell<usize>>) -> Self {
        count.set(count.get() + 1);
        Self(count.clone())
    }
}

impl Drop for Lease {
    fn drop(&mut self) {
        self.0.set(self.0.get().saturating_sub(1));
    }
}

/// Re-runs a key's fetcher; the flag forces a fetch even when the data is fresh.
type Revalidate = Rc<dyn Fn(&mut App, bool)>;

/// A view's hold on one resource. Keep it as long as the view shows the resource.
pub struct Query<T: 'static> {
    pub entity: Entity<QueryState<T>>,
    revalidate: Revalidate,
    _lease: Lease,
}

impl<T: 'static> Query<T> {
    pub fn read<'a>(&self, cx: &'a App) -> &'a QueryState<T> {
        self.entity.read(cx)
    }

    /// Refetches now ("Thử lại").
    pub fn refetch(&self, cx: &mut App) {
        (self.revalidate)(cx, true);
    }
}

#[derive(Clone)]
struct Entry {
    entity: AnyEntity,
    active: Rc<Cell<usize>>,
    revalidate: Revalidate,
    mark_dirty: Rc<dyn Fn(&mut App)>,
}

/// Undoes one optimistic update.
pub struct Rollback(Box<dyn FnOnce(&mut App)>);

impl Rollback {
    pub fn apply(self, cx: &mut App) {
        (self.0)(cx);
    }
}

pub struct QueryCache {
    entries: HashMap<Key, Entry>,
    /// Bumped by [`QueryCache::clear`]; an answer carrying an older one is dropped.
    epoch: u64,
    online: Entity<Online>,
}

impl Global for QueryCache {}

impl QueryCache {
    /// Installs an empty cache. Call once from `Application::run`.
    pub fn install(cx: &mut App) {
        let online = cx.new(|_| Online::default());
        cx.set_global(Self {
            entries: HashMap::new(),
            epoch: 0,
            online,
        });
    }

    pub fn online(cx: &App) -> Entity<Online> {
        cx.global::<Self>().online.clone()
    }

    /// The resource under `key`, created on first use. It answers with what is cached and refetches behind it when
    /// it is stale (older than `stale_time`, or invalidated). `fetch` and `stale_time` of the first caller are kept.
    pub fn query<T: 'static>(
        cx: &mut App,
        key: Key,
        stale_time: Duration,
        fetch: Fetch<T>,
    ) -> Query<T> {
        let existing = cx.global::<Self>().entries.get(&key).cloned();
        let entry = match existing.and_then(|e| {
            e.entity
                .clone()
                .downcast::<QueryState<T>>()
                .ok()
                .map(|t| (e, t))
        }) {
            Some((entry, _)) => entry,
            None => {
                let entity = cx.new(|_| QueryState::<T>::default());
                let epoch = cx.global::<Self>().epoch;
                let handle = entity.clone();
                let revalidate: Revalidate = Rc::new(move |cx, force| {
                    let due = handle.read(cx).is_stale(stale_time);
                    if force || due {
                        start(&handle, &fetch, epoch, cx);
                    }
                });
                let target = entity.clone();
                let mark_dirty: Rc<dyn Fn(&mut App)> =
                    Rc::new(move |cx| target.update(cx, |state, _| state.dirty = true));
                let entry = Entry {
                    entity: entity.into(),
                    active: Rc::default(),
                    revalidate,
                    mark_dirty,
                };
                cx.global_mut::<Self>().entries.insert(key, entry.clone());
                entry
            }
        };
        let entity = entry
            .entity
            .clone()
            .downcast::<QueryState<T>>()
            .unwrap_or_else(|_| unreachable!("the entry was just typed"));
        let query = Query {
            entity,
            revalidate: entry.revalidate.clone(),
            _lease: Lease::take(&entry.active),
        };
        (query.revalidate)(cx, false);
        query
    }

    /// Marks every key under `prefix` stale and refetches the ones somebody is looking at.
    pub fn invalidate(cx: &mut App, prefix: &Key) {
        let hit: Vec<Entry> = cx
            .global::<Self>()
            .entries
            .iter()
            .filter(|(key, _)| key.starts_with(prefix))
            .map(|(_, entry)| entry.clone())
            .collect();
        for entry in hit {
            (entry.mark_dirty)(cx);
            if entry.active.get() > 0 {
                (entry.revalidate)(cx, true);
            }
        }
    }

    /// The app got focus again: refetch the stale keys somebody is looking at.
    pub fn refetch_on_focus(cx: &mut App) {
        let active: Vec<Entry> = cx
            .global::<Self>()
            .entries
            .values()
            .filter(|e| e.active.get() > 0)
            .cloned()
            .collect();
        for entry in active {
            (entry.revalidate)(cx, false);
        }
    }

    /// Sign-out: forget everything. Views still holding a [`Query`] keep what they had but get nothing new.
    pub fn clear(cx: &mut App) {
        let cache = cx.global_mut::<Self>();
        cache.epoch += 1;
        cache.entries.clear();
    }

    /// The keys held, for tests.
    pub fn keys(cx: &App) -> Vec<Key> {
        let mut keys: Vec<Key> = cx.global::<Self>().entries.keys().cloned().collect();
        keys.sort();
        keys
    }

    /// Puts `data` under `key` as if it had just been fetched. For the screenshot harness and tests.
    pub fn seed<T: 'static>(cx: &mut App, key: Key, data: T) {
        let probe: Fetch<T> = Rc::new(|| Box::pin(std::future::pending()));
        let query = Self::query(cx, key, Duration::MAX, probe);
        query.entity.update(cx, |state, cx| {
            state.data = Some(data);
            state.error = None;
            state.fetching = false;
            state.fetched_at = Some(Instant::now());
            state.dirty = false;
            cx.notify();
        });
    }

    /// Changes cached data in place (an optimistic update). `None` when nothing is cached under `key`.
    pub fn update<T: Clone + 'static>(
        cx: &mut App,
        key: &Key,
        change: impl FnOnce(&mut T),
    ) -> Option<Rollback> {
        let entry = cx.global::<Self>().entries.get(key)?.clone();
        let entity = entry.entity.downcast::<QueryState<T>>().ok()?;
        let before = entity.update(cx, |state, cx| {
            let data = state.data.as_mut()?;
            let before = data.clone();
            change(data);
            state.token += 1;
            cx.notify();
            Some(before)
        })?;
        Some(Rollback(Box::new(move |cx| {
            entity.update(cx, |state, cx| {
                state.data = Some(before);
                state.token += 1;
                cx.notify();
            });
        })))
    }

    /// Runs a write. When it fails every `rollback` is applied, newest first; the keys in `invalidate` are
    /// invalidated either way (the server is the truth); then `done` gets the result.
    pub fn mutate<R: 'static>(
        cx: &mut App,
        run: BoxFuture<Result<R, ApiError>>,
        rollbacks: Vec<Rollback>,
        invalidate: Vec<Key>,
        done: impl FnOnce(Result<R, ApiError>, &mut App) + 'static,
    ) {
        let epoch = cx.global::<Self>().epoch;
        cx.spawn(async move |cx| {
            let result = run.await;
            cx.update(|cx| {
                // A sign-out in between means these keys belong to nobody now.
                if cx.global::<Self>().epoch == epoch {
                    if result.is_err() {
                        for rollback in rollbacks.into_iter().rev() {
                            rollback.apply(cx);
                        }
                    }
                    for key in &invalidate {
                        Self::invalidate(cx, key);
                    }
                }
                done(result, cx);
            });
        })
        .detach();
    }
}

/// Starts a fetch for `entity`, unless one is running (then it asks for one more when that ends).
fn start<T: 'static>(entity: &Entity<QueryState<T>>, fetch: &Fetch<T>, epoch: u64, cx: &mut App) {
    let token = entity.update(cx, |state, cx| {
        if state.fetching {
            state.restart = true;
            return None;
        }
        state.fetching = true;
        // An invalidation that lands while this runs sets it again; one before it is answered by this fetch.
        state.dirty = false;
        cx.notify();
        Some(state.token)
    });
    let Some(token) = token else { return };
    let (entity, fetch, future) = (entity.clone(), fetch.clone(), fetch());
    cx.spawn(async move |cx| {
        let result = future.await;
        cx.update(|cx| {
            if cx.global::<QueryCache>().epoch != epoch {
                return;
            }
            let online = cx.global::<QueryCache>().online.clone();
            let unreachable = matches!(&result, Err(e) if e.kind == ErrorKind::Network);
            online.update(cx, |o, cx| {
                if o.offline != unreachable {
                    o.offline = unreachable;
                    cx.notify();
                }
            });
            let again = entity.update(cx, |state, cx| {
                state.fetching = false;
                if state.token != token {
                    // A write landed while this was in flight; its invalidation fetches the truth.
                    state.dirty = true;
                    state.restart = false;
                    cx.notify();
                    return false;
                }
                match result {
                    Ok(data) => {
                        state.data = Some(data);
                        state.error = None;
                        state.fetched_at = Some(Instant::now());
                    }
                    Err(error) => {
                        state.error = Some(error);
                        state.dirty = true;
                    }
                }
                let again = std::mem::take(&mut state.restart);
                cx.notify();
                again
            });
            if again {
                start(&entity, &fetch, epoch, cx);
            }
        });
    })
    .detach();
}
