//! The query cache: stale while revalidate, invalidation by prefix, focus refetch, optimistic updates and rollback,
//! and the clear on sign-out. Answers are released by hand, so no test waits on a clock.
use gpui_kit::TestAppContext;
use nx_api::{
    ApiError, ErrorKind,
    cache::{Fetch, Key, Phase, Query, QueryCache},
};
use std::{cell::RefCell, collections::VecDeque, rc::Rc, time::Duration};
use tokio::sync::oneshot;

type Gate = oneshot::Sender<Result<i32, ApiError>>;

/// A fetcher whose every call waits for the test to answer it.
#[derive(Clone, Default)]
struct Script {
    asked: Rc<RefCell<VecDeque<Gate>>>,
    calls: Rc<RefCell<usize>>,
}

impl Script {
    fn fetch(&self) -> Fetch<i32> {
        let script = self.clone();
        Rc::new(move || {
            let (tx, rx) = oneshot::channel();
            script.asked.borrow_mut().push_back(tx);
            *script.calls.borrow_mut() += 1;
            Box::pin(async move { rx.await.unwrap_or(Err(ApiError::network())) })
        })
    }

    fn answer(&self, value: Result<i32, ApiError>) {
        let gate = self
            .asked
            .borrow_mut()
            .pop_front()
            .expect("a fetch is waiting");
        let _ = gate.send(value);
    }

    fn calls(&self) -> usize {
        *self.calls.borrow()
    }

    fn waiting(&self) -> usize {
        self.asked.borrow().len()
    }
}

fn key(parts: &[&str]) -> Key {
    Key::new(parts.iter().copied())
}

fn setup(cx: &mut TestAppContext) {
    cx.executor().allow_parking();
    cx.update(QueryCache::install);
}

fn data(cx: &mut TestAppContext, q: &Query<i32>) -> Option<i32> {
    cx.update(|cx| q.read(cx).data)
}

fn fetching(cx: &mut TestAppContext, q: &Query<i32>) -> bool {
    cx.update(|cx| q.read(cx).fetching)
}

#[gpui_kit::test]
fn the_first_read_loads_and_then_holds_the_data(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::MAX, script.fetch()));
    cx.update(|cx| assert_eq!(q.read(cx).phase(), Phase::Loading));
    script.answer(Ok(1));
    cx.run_until_parked();
    cx.update(|cx| {
        assert_eq!(
            q.read(cx).phase(),
            Phase::Ready {
                data: &1,
                refreshing: false,
                offline: false
            }
        );
    });
}

#[gpui_kit::test]
fn a_first_failure_is_a_failure_and_a_retry_loads(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::MAX, script.fetch()));
    script.answer(Err(ApiError::new(ErrorKind::Server)));
    cx.run_until_parked();
    cx.update(|cx| {
        let error = ApiError::new(ErrorKind::Server);
        assert_eq!(q.read(cx).phase(), Phase::Failed(&error));
    });
    cx.update(|cx| q.refetch(cx));
    cx.update(|cx| assert_eq!(q.read(cx).phase(), Phase::Loading));
    script.answer(Ok(7));
    cx.run_until_parked();
    assert_eq!(data(cx, &q), Some(7));
}

#[gpui_kit::test]
fn a_fresh_resource_is_not_fetched_again(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let first = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::MAX, script.fetch()));
    script.answer(Ok(1));
    cx.run_until_parked();
    let second = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::MAX, script.fetch()));
    assert_eq!(script.calls(), 1);
    assert_eq!(data(cx, &second), Some(1));
    assert_eq!(data(cx, &first), Some(1), "both readers share one entity");
}

#[gpui_kit::test]
fn a_stale_resource_answers_at_once_and_revalidates_behind_the_data(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let first = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::ZERO, script.fetch()));
    script.answer(Ok(1));
    cx.run_until_parked();
    let second = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::ZERO, script.fetch()));

    assert_eq!(data(cx, &second), Some(1), "the old data is there at once");
    assert!(fetching(cx, &second), "and a refetch runs behind it");
    cx.update(|cx| {
        assert_eq!(
            second.read(cx).phase(),
            Phase::Ready {
                data: &1,
                refreshing: true,
                offline: false
            }
        );
    });
    script.answer(Ok(2));
    cx.run_until_parked();
    assert_eq!(data(cx, &first), Some(2));
    assert!(!fetching(cx, &first));
}

#[gpui_kit::test]
fn a_failed_revalidation_keeps_the_data_and_reads_as_offline_when_the_network_is_gone(
    cx: &mut TestAppContext,
) {
    setup(cx);
    let script = Script::default();
    let q = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::ZERO, script.fetch()));
    script.answer(Ok(1));
    cx.run_until_parked();
    cx.update(|cx| q.refetch(cx));
    script.answer(Err(ApiError::network()));
    cx.run_until_parked();

    cx.update(|cx| {
        assert_eq!(
            q.read(cx).phase(),
            Phase::Ready {
                data: &1,
                refreshing: false,
                offline: true
            }
        );
        assert!(QueryCache::online(cx).read(cx).offline);
    });
    cx.update(|cx| q.refetch(cx));
    script.answer(Ok(3));
    cx.run_until_parked();
    cx.update(|cx| {
        assert!(
            !QueryCache::online(cx).read(cx).offline,
            "an answer means online again"
        );
        assert_eq!(q.read(cx).data, Some(3));
        assert!(q.read(cx).error.is_none());
    });
}

#[gpui_kit::test]
fn a_server_error_is_not_offline(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::ZERO, script.fetch()));
    script.answer(Ok(1));
    cx.run_until_parked();
    cx.update(|cx| q.refetch(cx));
    script.answer(Err(ApiError::new(ErrorKind::Server)));
    cx.run_until_parked();
    cx.update(|cx| {
        assert!(!QueryCache::online(cx).read(cx).offline);
        assert!(matches!(
            q.read(cx).phase(),
            Phase::Ready { offline: false, .. }
        ));
    });
}

#[gpui_kit::test]
fn invalidating_a_prefix_refetches_what_is_watched_and_marks_the_rest_stale(
    cx: &mut TestAppContext,
) {
    setup(cx);
    let (watched, left, other) = (Script::default(), Script::default(), Script::default());
    let w = cx.update(|cx| {
        QueryCache::query(
            cx,
            key(&["workspace", "1", "feed", "home"]),
            Duration::MAX,
            watched.fetch(),
        )
    });
    let l = cx.update(|cx| {
        QueryCache::query(
            cx,
            key(&["workspace", "1", "feed", "inbox"]),
            Duration::MAX,
            left.fetch(),
        )
    });
    let o = cx.update(|cx| {
        QueryCache::query(
            cx,
            key(&["workspace", "2", "feed", "home"]),
            Duration::MAX,
            other.fetch(),
        )
    });
    watched.answer(Ok(1));
    left.answer(Ok(10));
    other.answer(Ok(100));
    cx.run_until_parked();
    drop(l); // nobody looks at the inbox any more

    cx.update(|cx| QueryCache::invalidate(cx, &key(&["workspace", "1", "feed"])));
    assert_eq!(watched.waiting(), 1, "the watched key refetches now");
    assert_eq!(
        left.calls(),
        1,
        "an unwatched key waits for its next reader"
    );
    assert_eq!(other.calls(), 1, "another workspace is untouched");
    watched.answer(Ok(2));
    cx.run_until_parked();
    assert_eq!(data(cx, &w), Some(2));
    assert_eq!(data(cx, &o), Some(100));

    let again = cx.update(|cx| {
        QueryCache::query(
            cx,
            key(&["workspace", "1", "feed", "inbox"]),
            Duration::MAX,
            left.fetch(),
        )
    });
    assert_eq!(left.calls(), 2, "the next reader refetches the stale key");
    assert_eq!(data(cx, &again), Some(10), "behind the old data");
}

#[gpui_kit::test]
fn an_invalidation_during_a_fetch_fetches_once_more(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q = cx.update(|cx| QueryCache::query(cx, key(&["a"]), Duration::MAX, script.fetch()));
    cx.update(|cx| QueryCache::invalidate(cx, &key(&["a"])));
    assert_eq!(script.calls(), 1, "one fetch at a time");
    script.answer(Ok(1));
    cx.run_until_parked();
    assert_eq!(
        script.calls(),
        2,
        "the invalidation is answered by a second fetch"
    );
    script.answer(Ok(2));
    cx.run_until_parked();
    assert_eq!(data(cx, &q), Some(2));
    assert_eq!(script.calls(), 2);
}

#[gpui_kit::test]
fn focus_refetches_only_stale_watched_keys(cx: &mut TestAppContext) {
    setup(cx);
    let (stale, fresh, unwatched) = (Script::default(), Script::default(), Script::default());
    let _s = cx.update(|cx| QueryCache::query(cx, key(&["stale"]), Duration::ZERO, stale.fetch()));
    let _f = cx.update(|cx| QueryCache::query(cx, key(&["fresh"]), Duration::MAX, fresh.fetch()));
    let u =
        cx.update(|cx| QueryCache::query(cx, key(&["gone"]), Duration::ZERO, unwatched.fetch()));
    stale.answer(Ok(1));
    fresh.answer(Ok(1));
    unwatched.answer(Ok(1));
    cx.run_until_parked();
    drop(u);

    cx.update(QueryCache::refetch_on_focus);
    assert_eq!(stale.calls(), 2);
    assert_eq!(fresh.calls(), 1);
    assert_eq!(unwatched.calls(), 1);
}

#[gpui_kit::test]
fn an_optimistic_update_shows_at_once_and_a_failed_write_rolls_it_back(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q =
        cx.update(|cx| QueryCache::query(cx, key(&["w", "feed"]), Duration::MAX, script.fetch()));
    script.answer(Ok(5));
    cx.run_until_parked();

    let (write_tx, write_rx) = oneshot::channel::<Result<(), ApiError>>();
    let result = Rc::new(RefCell::new(None));
    let seen = result.clone();
    cx.update(|cx| {
        let rollback = QueryCache::update::<i32>(cx, &key(&["w", "feed"]), |n| *n -= 1)
            .into_iter()
            .collect();
        QueryCache::mutate(
            cx,
            Box::pin(async move { write_rx.await.unwrap_or(Err(ApiError::network())) }),
            rollback,
            vec![key(&["w"])],
            move |r, _| *seen.borrow_mut() = Some(r),
        );
    });
    assert_eq!(
        data(cx, &q),
        Some(4),
        "the change shows before the server answers"
    );

    write_tx
        .send(Err(ApiError::new(ErrorKind::Conflict)))
        .expect("the write is waiting");
    cx.run_until_parked();

    assert_eq!(result.borrow().as_ref().map(|r| r.is_err()), Some(true));
    assert_eq!(data(cx, &q), Some(5), "the failure puts the old value back");
    assert_eq!(
        script.waiting(),
        1,
        "and the touched key is refetched, as after any write"
    );
    script.answer(Ok(5));
    cx.run_until_parked();
}

#[gpui_kit::test]
fn a_successful_write_keeps_the_change_until_the_refetch_replaces_it(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q =
        cx.update(|cx| QueryCache::query(cx, key(&["w", "feed"]), Duration::MAX, script.fetch()));
    script.answer(Ok(5));
    cx.run_until_parked();

    cx.update(|cx| {
        let rollback = QueryCache::update::<i32>(cx, &key(&["w", "feed"]), |n| *n -= 1)
            .into_iter()
            .collect();
        QueryCache::mutate(
            cx,
            Box::pin(async { Ok(()) }),
            rollback,
            vec![key(&["w"])],
            |_, _| {},
        );
    });
    cx.run_until_parked();
    assert_eq!(data(cx, &q), Some(4));
    assert_eq!(script.waiting(), 1);
    script.answer(Ok(4));
    cx.run_until_parked();
    assert_eq!(data(cx, &q), Some(4));
}

#[gpui_kit::test]
fn an_answer_that_started_before_an_optimistic_write_does_not_undo_it(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q = cx.update(|cx| QueryCache::query(cx, key(&["w"]), Duration::ZERO, script.fetch()));
    script.answer(Ok(5));
    cx.run_until_parked();
    cx.update(|cx| q.refetch(cx)); // in flight, carrying the old value
    cx.update(|cx| {
        QueryCache::update::<i32>(cx, &key(&["w"]), |n| *n = 99);
    });
    script.answer(Ok(5));
    cx.run_until_parked();
    assert_eq!(data(cx, &q), Some(99));
}

#[gpui_kit::test]
fn updating_a_key_that_holds_nothing_is_no_update(cx: &mut TestAppContext) {
    setup(cx);
    cx.update(|cx| {
        assert!(QueryCache::update::<i32>(cx, &key(&["nothing"]), |n| *n += 1).is_none());
    });
    let script = Script::default();
    let _q =
        cx.update(|cx| QueryCache::query(cx, key(&["loading"]), Duration::MAX, script.fetch()));
    cx.update(|cx| {
        assert!(
            QueryCache::update::<i32>(cx, &key(&["loading"]), |n| *n += 1).is_none(),
            "no data yet, nothing to change"
        );
    });
}

#[gpui_kit::test]
fn sign_out_clears_the_cache_and_drops_answers_still_on_the_way(cx: &mut TestAppContext) {
    setup(cx);
    let script = Script::default();
    let q = cx.update(|cx| {
        QueryCache::query(
            cx,
            key(&["account", "1", "x"]),
            Duration::MAX,
            script.fetch(),
        )
    });
    script.answer(Ok(1));
    cx.run_until_parked();
    let slow = Script::default();
    let in_flight = cx.update(|cx| {
        QueryCache::query(cx, key(&["account", "1", "y"]), Duration::MAX, slow.fetch())
    });
    assert_eq!(cx.update(|cx| QueryCache::keys(cx)).len(), 2);

    cx.update(QueryCache::clear);
    assert!(cx.update(|cx| QueryCache::keys(cx)).is_empty());

    slow.answer(Ok(2));
    cx.run_until_parked();
    assert_eq!(
        data(cx, &in_flight),
        None,
        "the answer for the person who left is dropped"
    );
    assert_eq!(
        data(cx, &q),
        Some(1),
        "a view that still holds it keeps what it had"
    );

    // The next person reads fresh: a new entity, a new fetch.
    let next = cx.update(|cx| {
        QueryCache::query(
            cx,
            key(&["account", "2", "x"]),
            Duration::MAX,
            script.fetch(),
        )
    });
    assert_eq!(data(cx, &next), None);
    assert_eq!(script.calls(), 2);
}
