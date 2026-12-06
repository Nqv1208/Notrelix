//! The desktop's connection to the realtime gateway: protocol frames, the reconnecting socket, stream ordering and
//! the pure mapping from a frame to the cache keys it makes stale. The socket knows nothing of windows; the app
//! reads [`Incoming`] values from a channel and invalidates the keys [`mapping`] names.
pub mod backoff;
pub mod checkpoint;
pub mod client;
pub mod mapping;
pub mod protocol;

pub use backoff::Backoff;
pub use client::{Handle, Incoming, Options, RecoverReason, State, start};
pub use mapping::{Open, Recovery};
pub use protocol::{Event, Frame, Scope};

/// The one way this crate writes a diagnostic line: a fixed string, so a token cannot reach a log through it.
pub(crate) fn note(message: &'static str) {
    eprintln!("notrelix: realtime: {message}");
}
