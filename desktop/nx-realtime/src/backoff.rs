//! How long the client waits before it reconnects: the web's policy (`ReconnectPolicy`), 1 s doubling to 30 s, no
//! jitter. The attempt count restarts when the gateway says `ready`.
use std::time::Duration;

#[derive(Clone, Copy, Debug)]
pub struct Backoff {
    pub min: Duration,
    pub max: Duration,
    pub factor: u32,
}

impl Default for Backoff {
    fn default() -> Self {
        Self {
            min: Duration::from_secs(1),
            max: Duration::from_secs(30),
            factor: 2,
        }
    }
}

impl Backoff {
    /// The wait before reconnect number `attempt` (0 is the first).
    pub fn delay(&self, attempt: u32) -> Duration {
        let factor = u128::from(self.factor).saturating_pow(attempt.min(32));
        let millis = self.min.as_millis().saturating_mul(factor);
        Duration::from_millis(millis.min(self.max.as_millis()) as u64)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_wait_doubles_and_stops_at_the_cap() {
        let b = Backoff::default();
        let waits: Vec<u64> = (0..8).map(|n| b.delay(n).as_secs()).collect();
        assert_eq!(waits, [1, 2, 4, 8, 16, 30, 30, 30]);
    }

    #[test]
    fn a_huge_attempt_count_does_not_overflow() {
        assert_eq!(Backoff::default().delay(u32::MAX), Duration::from_secs(30));
    }
}
