//! Ordering of a stream. The gateway numbers the events of each stream +1; the first event after a (re)subscribe
//! sets the checkpoint, the next must be exactly one more. Anything else (a gap, a repeat, a reset) means the app
//! missed something and must read the truth over REST. The checkpoint then moves to the version received, so the
//! next +1 is accepted. Same rule as the web's `StreamCheckpointTracker`.
use std::collections::HashMap;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Observation {
    First,
    Next,
    Recover(Gap),
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Gap {
    Gap,
    Duplicate,
    Reset,
}

#[derive(Default)]
pub struct Checkpoints(HashMap<String, i64>);

impl Checkpoints {
    pub fn observe(&mut self, stream: &str, version: i64) -> Observation {
        let last = self.0.insert(stream.to_owned(), version);
        match last {
            None => Observation::First,
            Some(last) if version == last + 1 => Observation::Next,
            Some(last) if version > last + 1 => Observation::Recover(Gap::Gap),
            Some(last) if version == last => Observation::Recover(Gap::Duplicate),
            Some(_) => Observation::Recover(Gap::Reset),
        }
    }

    /// A (re)subscribe starts a new epoch for the streams of one subscription: `prefix` is the stream key prefix.
    pub fn forget_prefix(&mut self, prefix: &str) {
        self.0.retain(|key, _| !key.starts_with(prefix));
    }

    pub fn clear(&mut self) {
        self.0.clear();
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn consecutive_versions_are_in_order() {
        let mut c = Checkpoints::default();
        assert_eq!(c.observe("s", 5), Observation::First);
        assert_eq!(c.observe("s", 6), Observation::Next);
        assert_eq!(c.observe("s", 7), Observation::Next);
    }

    #[test]
    fn a_gap_a_repeat_and_a_reset_each_ask_for_a_refetch_and_rebase() {
        let mut c = Checkpoints::default();
        c.observe("s", 5);
        assert_eq!(c.observe("s", 8), Observation::Recover(Gap::Gap));
        assert_eq!(c.observe("s", 9), Observation::Next, "rebased on the gap");
        assert_eq!(c.observe("s", 9), Observation::Recover(Gap::Duplicate));
        assert_eq!(c.observe("s", 2), Observation::Recover(Gap::Reset));
        assert_eq!(c.observe("s", 3), Observation::Next);
    }

    #[test]
    fn streams_are_independent_and_a_resubscribe_starts_over() {
        let mut c = Checkpoints::default();
        c.observe("chat:Channel:a", 1);
        c.observe("chat:Channel:b", 10);
        assert_eq!(c.observe("chat:Channel:b", 11), Observation::Next);
        c.forget_prefix("chat:Channel:a");
        assert_eq!(c.observe("chat:Channel:a", 50), Observation::First);
        assert_eq!(c.observe("chat:Channel:b", 12), Observation::Next);
    }
}
