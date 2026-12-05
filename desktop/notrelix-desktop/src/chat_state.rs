//! The logic of the Chat screen that is not drawing: whether a reader at the end of a conversation follows what
//! arrives, the sends that are not stored yet, who is typing, and the rows a conversation lists. Pure, so every rule
//! is tested without a window.
use chrono::{DateTime, Datelike, FixedOffset, Utc};
use nx_api::{ErrorKind, chat::Message};
use std::time::{Duration, Instant};
use uuid::Uuid;

/// A reader within this many pixels of the end is "at the end".
pub const AT_END_SLACK_PX: f32 = 48.;
/// At most one typing signal per this long: the gateway drops one that comes sooner than 2 s.
pub const TYPING_THROTTLE: Duration = Duration::from_secs(3);
/// How long the indicator lasts when the gateway says nothing else.
pub const TYPING_EXPIRY: Duration = Duration::from_secs(5);

// ─── Following the end of the list ──────────────────────────────────────────────────────────────────────────────

/// Where the reader is, for the list that grows under them. The web had a bug here (the list jumped away from a
/// reader who had scrolled up, or stayed behind one who had not) because "at the end" was measured after the new row
/// was laid out, when the row itself had pushed the end away. The rule is: it is decided from where the reader was
/// *before* the row arrived.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Tail {
    at_end: bool,
    unseen: usize,
}

impl Default for Tail {
    fn default() -> Self {
        Self {
            at_end: true,
            unseen: 0,
        }
    }
}

impl Tail {
    /// The reader moved the list: `at_end` is where they are now.
    pub fn scrolled(&mut self, at_end: bool) {
        self.at_end = at_end;
        if at_end {
            self.unseen = 0;
        }
    }

    /// Rows arrived at the end. `was_at_end` was read before the list laid them out; `messages` of the `rows` are
    /// messages (a typing line is a row but not a message). Answers whether the reader stays anchored to the end (the list needs no scrolling to follow).
    pub fn arrived(&mut self, was_at_end: bool, messages: usize, rows: usize) -> bool {
        if rows == 0 {
            return false;
        }
        if was_at_end {
            self.at_end = true;
            self.unseen = 0;
            true
        } else {
            self.at_end = false;
            self.unseen += messages;
            false
        }
    }

    /// The reader pressed "Xem tin mới nhất": the list scrolls to the end.
    pub fn jumped(&mut self) {
        self.at_end = true;
        self.unseen = 0;
    }

    /// The control that takes a reader who is away from the end back to it.
    pub fn show_jump(&self) -> bool {
        !self.at_end
    }

    pub fn unseen(&self) -> usize {
        self.unseen
    }

    pub fn at_end(&self) -> bool {
        self.at_end
    }
}

// ─── Sends that are not stored yet ──────────────────────────────────────────────────────────────────────────────

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Failure {
    /// The server could not be reached: "Gửi lại" will most likely work.
    Offline,
    /// The server refused it (no right to post here).
    Refused,
    Other,
}

impl Failure {
    pub fn of(kind: ErrorKind) -> Self {
        match kind {
            ErrorKind::Network => Self::Offline,
            ErrorKind::Forbidden | ErrorKind::Unauthorized => Self::Refused,
            _ => Self::Other,
        }
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum SendState {
    Sending,
    Failed(Failure),
}

/// A message the person sent that the server has not confirmed. It shows in the list, in order, as "Đang gửi" or
/// "Chưa gửi được" with a retry, and leaves when the stored copy arrives (matched by its client id).
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Pending {
    pub client_id: String,
    pub space: Uuid,
    /// The thread it replies in, when it is a reply.
    pub thread: Option<Uuid>,
    pub text: String,
    pub state: SendState,
    pub queued_at: DateTime<Utc>,
}

#[derive(Clone, Debug, Default)]
pub struct Outbox {
    entries: Vec<Pending>,
}

impl Outbox {
    /// Queues a send and answers it, in the `Sending` state. The text is kept as typed.
    pub fn queue(
        &mut self,
        space: Uuid,
        thread: Option<Uuid>,
        text: String,
        now: DateTime<Utc>,
    ) -> Pending {
        let entry = Pending {
            client_id: format!("desktop-{}", Uuid::new_v4().simple()),
            space,
            thread,
            text,
            state: SendState::Sending,
            queued_at: now,
        };
        self.entries.push(entry.clone());
        entry
    }

    pub fn fail(&mut self, client_id: &str, failure: Failure) {
        if let Some(e) = self.entries.iter_mut().find(|e| e.client_id == client_id) {
            e.state = SendState::Failed(failure);
        }
    }

    /// "Gửi lại": only a failed send goes again, under the same client id, so the server never posts it twice.
    pub fn retry(&mut self, client_id: &str) -> Option<Pending> {
        let e = self.entries.iter_mut().find(|e| e.client_id == client_id)?;
        if !matches!(e.state, SendState::Failed(_)) {
            return None;
        }
        e.state = SendState::Sending;
        Some(e.clone())
    }

    /// "Bỏ".
    pub fn discard(&mut self, client_id: &str) {
        self.entries.retain(|e| e.client_id != client_id);
    }

    /// The server answered the send: it is stored, so the pending copy goes.
    pub fn confirm(&mut self, client_id: &str) {
        self.discard(client_id);
    }

    /// Messages read from the server: a pending send whose stored copy is among them goes.
    pub fn settle(&mut self, stored: &[Message]) {
        self.entries.retain(|e| {
            !stored
                .iter()
                .any(|m| m.client_message_id.as_deref() == Some(e.client_id.as_str()))
        });
    }

    /// The pending sends of one conversation (or of one thread), oldest first.
    pub fn of(&self, space: Uuid, thread: Option<Uuid>) -> Vec<&Pending> {
        self.entries
            .iter()
            .filter(|e| e.space == space && e.thread == thread)
            .collect()
    }

    pub fn get(&self, client_id: &str) -> Option<&Pending> {
        self.entries.iter().find(|e| e.client_id == client_id)
    }
}

// ─── Typing ─────────────────────────────────────────────────────────────────────────────────────────────────────

/// Who is typing in the conversation on screen, each until their indicator expires.
#[derive(Clone, Debug, Default)]
pub struct Typers {
    entries: Vec<(Uuid, Uuid, Instant)>,
}

impl Typers {
    pub fn start(&mut self, channel: Uuid, user: Uuid, now: Instant, lasts: Duration) {
        self.entries
            .retain(|(c, u, _)| !(*c == channel && *u == user));
        self.entries.push((channel, user, now + lasts));
    }

    /// The person sent their message: the indicator ends at once.
    pub fn stop(&mut self, channel: Uuid, user: Uuid) {
        self.entries
            .retain(|(c, u, _)| !(*c == channel && *u == user));
    }

    pub fn active(&self, channel: Uuid, now: Instant) -> Vec<Uuid> {
        self.entries
            .iter()
            .filter(|(c, _, until)| *c == channel && *until > now)
            .map(|(_, u, _)| *u)
            .collect()
    }

    /// The next moment an indicator ends, so the view can redraw then.
    pub fn next_expiry(&self, now: Instant) -> Option<Instant> {
        self.entries
            .iter()
            .map(|(_, _, until)| *until)
            .filter(|until| *until > now)
            .min()
    }
}

/// When to tell the gateway the person is typing: at most one signal per [`TYPING_THROTTLE`], and a stop at once.
#[derive(Clone, Copy, Debug, Default)]
pub struct TypingSignal {
    last: Option<Instant>,
}

impl TypingSignal {
    /// A keystroke: `true` when a signal is due.
    pub fn keystroke(&mut self, now: Instant) -> bool {
        match self.last {
            Some(last) if now.duration_since(last) < TYPING_THROTTLE => false,
            _ => {
                self.last = Some(now);
                true
            }
        }
    }

    /// The field was emptied or its text was sent: the next keystroke signals again.
    pub fn stopped(&mut self) -> bool {
        self.last.take().is_some()
    }
}

// ─── Rows ───────────────────────────────────────────────────────────────────────────────────────────────────────

/// One row of the list. Indexes point into the message and pending slices the rows were made from.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Row {
    /// "Hôm nay", "Hôm qua" or a date, drawn as a line with a label.
    Day(String),
    Message(usize),
    Pending(usize),
    /// Someone is typing: the line the board shows above the composer, at the end of the list.
    Typing,
}

/// The label of a day divider: the catalog's "Hôm nay" and "Hôm qua", else `dd/mm/yyyy`.
pub fn day_label(
    at: DateTime<Utc>,
    now: DateTime<Utc>,
    offset: FixedOffset,
    today: &str,
    yesterday: &str,
) -> String {
    let (day, now_day) = (
        at.with_timezone(&offset).date_naive(),
        now.with_timezone(&offset).date_naive(),
    );
    match (now_day - day).num_days() {
        0 => today.to_owned(),
        1 => yesterday.to_owned(),
        _ => format!("{:02}/{:02}/{}", day.day(), day.month(), day.year()),
    }
}

/// The rows of a conversation: its messages oldest first with a divider at each new day, then its pending sends,
/// then the typing line.
pub fn rows(
    messages: &[Message],
    pending: &[&Pending],
    typing: bool,
    now: DateTime<Utc>,
    offset: FixedOffset,
    today: &str,
    yesterday: &str,
) -> Vec<Row> {
    let mut rows = Vec::with_capacity(messages.len() + pending.len() + 2);
    let mut last_day = None;
    let days = messages
        .iter()
        .map(|m| m.created_at)
        .chain(pending.iter().map(|p| p.queued_at));
    let mut days = days.map(|at| at.with_timezone(&offset).date_naive());
    for (index, _) in messages.iter().enumerate() {
        let day = days.next();
        if day != last_day {
            // The first day needs no line above it: its stamp says when.
            if last_day.is_some() {
                rows.push(Row::Day(day_label(
                    messages[index].created_at,
                    now,
                    offset,
                    today,
                    yesterday,
                )));
            }
            last_day = day;
        }
        rows.push(Row::Message(index));
    }
    for (index, entry) in pending.iter().enumerate() {
        let day = entry.queued_at.with_timezone(&offset).date_naive();
        if Some(day) != last_day {
            if last_day.is_some() {
                rows.push(Row::Day(day_label(
                    entry.queued_at,
                    now,
                    offset,
                    today,
                    yesterday,
                )));
            }
            last_day = Some(day);
        }
        rows.push(Row::Pending(index));
    }
    if typing {
        rows.push(Row::Typing);
    }
    rows
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::TimeZone;
    use nx_api::chat::MessageKind;

    const SPACE: Uuid = Uuid::from_u128(1);
    const OTHER: Uuid = Uuid::from_u128(2);

    fn at(day: u32, hour: u32) -> DateTime<Utc> {
        Utc.with_ymd_and_hms(2026, 12, day, hour, 0, 0)
            .single()
            .expect("time")
    }

    fn msg(n: u128, when: DateTime<Utc>, client: Option<&str>) -> Message {
        Message {
            id: Uuid::from_u128(n),
            sequence: n as i64,
            author: Uuid::from_u128(9),
            kind: MessageKind::User,
            text: Some(format!("m{n}")),
            created_at: when,
            edited: false,
            deleted: false,
            client_message_id: client.map(str::to_owned),
            thread_root: None,
            reply_count: 0,
            last_reply_at: None,
            attachments: Vec::new(),
        }
    }

    // — follow at the end —

    #[test]
    fn a_reader_at_the_end_follows_a_new_message() {
        let mut tail = Tail::default();
        assert!(tail.arrived(true, 1, 1));
        assert!(!tail.show_jump());
        assert_eq!(tail.unseen(), 0);
    }

    #[test]
    fn a_reader_who_scrolled_up_is_left_alone_and_told_what_they_missed() {
        let mut tail = Tail::default();
        tail.scrolled(false);
        assert!(!tail.arrived(false, 1, 1));
        assert!(!tail.arrived(false, 2, 2));
        assert!(tail.show_jump());
        assert_eq!(tail.unseen(), 3);
        tail.jumped();
        assert!(!tail.show_jump());
        assert_eq!(tail.unseen(), 0);
    }

    #[test]
    fn the_decision_comes_from_where_the_reader_was_before_the_row_not_after_it() {
        // The row itself pushed the end away: measured after it, the reader looks "not at the end". The decision
        // takes the state from before, so a reader who was at the end still follows.
        let mut tail = Tail::default();
        tail.scrolled(true);
        let was_at_end_before_layout = true;
        assert!(tail.arrived(was_at_end_before_layout, 1, 1));
        // And one who was away stays away, even if the list reports "at the end" by accident afterwards.
        let mut tail = Tail::default();
        tail.scrolled(false);
        assert!(!tail.arrived(false, 1, 1));
        assert!(tail.show_jump());
    }

    #[test]
    fn a_typing_row_is_followed_but_does_not_count_as_a_missed_message() {
        let mut tail = Tail::default();
        assert!(tail.arrived(true, 0, 1));
        tail.scrolled(false);
        assert!(!tail.arrived(false, 0, 1));
        assert_eq!(tail.unseen(), 0);
        assert!(tail.show_jump());
    }

    #[test]
    fn nothing_arriving_changes_nothing() {
        let mut tail = Tail::default();
        tail.scrolled(false);
        assert!(!tail.arrived(false, 0, 0));
        assert!(tail.show_jump());
    }

    #[test]
    fn scrolling_back_to_the_end_clears_the_count() {
        let mut tail = Tail::default();
        tail.scrolled(false);
        tail.arrived(false, 4, 4);
        tail.scrolled(true);
        assert_eq!(tail.unseen(), 0);
        assert!(!tail.show_jump());
    }

    // — sends —

    #[test]
    fn a_send_is_pending_then_confirmed_by_its_stored_copy() {
        let mut outbox = Outbox::default();
        let sent = outbox.queue(SPACE, None, "xin chào".into(), at(5, 9));
        assert_eq!(sent.state, SendState::Sending);
        assert_eq!(outbox.of(SPACE, None).len(), 1);
        assert!(outbox.of(OTHER, None).is_empty());
        outbox.settle(&[msg(1, at(5, 9), None)]);
        assert_eq!(
            outbox.of(SPACE, None).len(),
            1,
            "an unrelated message settles nothing"
        );
        outbox.settle(&[msg(2, at(5, 9), Some(&sent.client_id))]);
        assert!(outbox.of(SPACE, None).is_empty());
    }

    #[test]
    fn a_failed_send_keeps_its_text_and_retries_under_the_same_client_id() {
        let mut outbox = Outbox::default();
        let sent = outbox.queue(SPACE, None, "giữ nguyên".into(), at(5, 9));
        assert!(
            outbox.retry(&sent.client_id).is_none(),
            "only a failed send goes again"
        );
        outbox.fail(&sent.client_id, Failure::Offline);
        assert_eq!(
            outbox.get(&sent.client_id).map(|p| p.state),
            Some(SendState::Failed(Failure::Offline))
        );
        let again = outbox.retry(&sent.client_id).expect("retry");
        assert_eq!(again.client_id, sent.client_id);
        assert_eq!(again.text, "giữ nguyên");
        assert_eq!(again.state, SendState::Sending);
    }

    #[test]
    fn a_failed_send_can_be_discarded_and_a_confirmed_one_leaves() {
        let mut outbox = Outbox::default();
        let a = outbox.queue(SPACE, None, "a".into(), at(5, 9));
        let b = outbox.queue(SPACE, None, "b".into(), at(5, 9));
        outbox.fail(&a.client_id, Failure::Other);
        outbox.discard(&a.client_id);
        outbox.confirm(&b.client_id);
        assert!(outbox.of(SPACE, None).is_empty());
    }

    #[test]
    fn a_thread_reply_is_kept_apart_from_the_channels_sends() {
        let mut outbox = Outbox::default();
        outbox.queue(SPACE, None, "kênh".into(), at(5, 9));
        outbox.queue(SPACE, Some(OTHER), "luồng".into(), at(5, 9));
        assert_eq!(outbox.of(SPACE, None).len(), 1);
        assert_eq!(outbox.of(SPACE, Some(OTHER))[0].text, "luồng");
    }

    #[test]
    fn why_a_send_failed_is_told_apart() {
        assert_eq!(Failure::of(ErrorKind::Network), Failure::Offline);
        assert_eq!(Failure::of(ErrorKind::Forbidden), Failure::Refused);
        assert_eq!(Failure::of(ErrorKind::Conflict), Failure::Other);
    }

    // — typing —

    #[test]
    fn an_indicator_lasts_until_it_expires_and_a_fresh_signal_extends_it() {
        let mut typers = Typers::default();
        let t0 = Instant::now();
        let who = Uuid::from_u128(7);
        typers.start(SPACE, who, t0, Duration::from_secs(5));
        assert_eq!(typers.active(SPACE, t0 + Duration::from_secs(4)), [who]);
        assert!(typers.active(SPACE, t0 + Duration::from_secs(6)).is_empty());
        typers.start(
            SPACE,
            who,
            t0 + Duration::from_secs(4),
            Duration::from_secs(5),
        );
        assert_eq!(typers.active(SPACE, t0 + Duration::from_secs(8)), [who]);
        assert!(typers.active(OTHER, t0).is_empty());
        typers.stop(SPACE, who);
        assert!(typers.active(SPACE, t0).is_empty());
    }

    #[test]
    fn the_typing_signal_goes_out_at_most_every_three_seconds_and_again_after_a_stop() {
        let mut signal = TypingSignal::default();
        let t0 = Instant::now();
        assert!(signal.keystroke(t0));
        assert!(!signal.keystroke(t0 + Duration::from_secs(1)));
        assert!(!signal.keystroke(t0 + Duration::from_millis(2900)));
        assert!(signal.keystroke(t0 + Duration::from_secs(3)));
        assert!(signal.stopped());
        assert!(!signal.stopped(), "nothing to stop twice");
        assert!(signal.keystroke(t0 + Duration::from_secs(4)));
    }

    // — rows —

    #[test]
    fn rows_put_a_divider_at_each_new_day_then_pending_then_typing() {
        let offset = FixedOffset::east_opt(0).expect("offset");
        let now = at(5, 12);
        let messages = [
            msg(1, at(4, 16), None),
            msg(2, at(5, 9), None),
            msg(3, at(5, 10), None),
        ];
        let mut outbox = Outbox::default();
        outbox.queue(SPACE, None, "x".into(), at(5, 11));
        let pending = outbox.of(SPACE, None);
        let rows = rows(&messages, &pending, true, now, offset, "Hôm nay", "Hôm qua");
        assert_eq!(
            rows,
            [
                Row::Message(0),
                Row::Day("Hôm nay".into()),
                Row::Message(1),
                Row::Message(2),
                Row::Pending(0),
                Row::Typing,
            ]
        );
    }

    #[test]
    fn an_old_day_is_a_date_and_an_empty_conversation_has_no_rows() {
        let offset = FixedOffset::east_opt(0).expect("offset");
        assert_eq!(
            day_label(at(1, 9), at(5, 9), offset, "a", "b"),
            "01/12/2026"
        );
        assert!(rows(&[], &[], false, at(5, 9), offset, "a", "b").is_empty());
    }
}
