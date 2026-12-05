//! Words and small derived values the shell and Home show: the greeting, the date line, how long ago, the due label,
//! initials and the tone a workspace or person keeps. Everything here is pure; the clock and the offset come in as
//! arguments.
use crate::{copy, home_catalog as cat};
use chrono::{DateTime, Datelike, FixedOffset, TimeZone, Timelike, Utc};
use nx_api::home::{Ago, Bucket, Due, ago, classify_due};
use nx_ui::{AvatarTone, MarkTone};
use uuid::Uuid;

/// The given name a greeting uses: the last word, the way the web does it ("Nguyễn Thu Hà" greets "Hà"). A trailing
/// "(note)" is not part of the name.
pub fn given_name(full_name: &str) -> Option<&str> {
    let trimmed = full_name.trim_end();
    let name = match trimmed.rfind('(') {
        Some(at) if trimmed.ends_with(')') => &trimmed[..at],
        _ => trimmed,
    };
    name.split_whitespace().next_back()
}

/// "Chào buổi sáng, Hà" by the local hour; without a name the plain welcome.
pub fn greeting(full_name: &str, local_hour: u32) -> String {
    let Some(name) = given_name(full_name) else {
        return cat::HOME_GREETING_PLAIN.to_owned();
    };
    let line = match local_hour {
        0..=10 => cat::HOME_GREETING_MORNING,
        11..=12 => cat::HOME_GREETING_NOON,
        13..=17 => cat::HOME_GREETING_AFTERNOON,
        _ => cat::HOME_GREETING_EVENING,
    };
    copy::fill(line, &[("name", name)])
}

fn weekday(date: &DateTime<FixedOffset>) -> &'static str {
    match date.weekday().num_days_from_sunday() {
        0 => cat::WORK_WEEKDAYS_SUN,
        1 => cat::WORK_WEEKDAYS_MON,
        2 => cat::WORK_WEEKDAYS_TUE,
        3 => cat::WORK_WEEKDAYS_WED,
        4 => cat::WORK_WEEKDAYS_THU,
        5 => cat::WORK_WEEKDAYS_FRI,
        _ => cat::WORK_WEEKDAYS_SAT,
    }
}

/// "Thứ Hai, 12 tháng 10".
pub fn date_line(now: DateTime<Utc>, offset: FixedOffset) -> String {
    let local = now.with_timezone(&offset);
    format!(
        "{}, {} tháng {}",
        weekday(&local),
        local.day(),
        local.month()
    )
}

/// "Thứ Sáu, 16/10": the day a due-date choice stands for.
pub fn day_label(at: DateTime<Utc>, offset: FixedOffset) -> String {
    let local = at.with_timezone(&offset);
    format!("{}, {}/{}", weekday(&local), local.day(), local.month())
}

/// "20/10": the day of a due date on a card.
pub fn day_month(at: DateTime<Utc>, offset: FixedOffset) -> String {
    let local = at.with_timezone(&offset);
    format!("{:02}/{:02}", local.day(), local.month())
}

/// "28/09/2026".
pub fn full_date(at: DateTime<Utc>, offset: FixedOffset) -> String {
    let local = at.with_timezone(&offset);
    format!("{:02}/{:02}/{}", local.day(), local.month(), local.year())
}

/// Reads "dd/mm/yyyy" or "dd/mm" (this year) as the start of that day in the person's calendar. `None` for text
/// that is not a real date.
pub fn parse_day(text: &str, now: DateTime<Utc>, offset: FixedOffset) -> Option<DateTime<Utc>> {
    let mut parts = text.trim().split('/');
    let day: u32 = parts.next()?.trim().parse().ok()?;
    let month: u32 = parts.next()?.trim().parse().ok()?;
    let year: i32 = match parts.next() {
        Some(y) => y
            .trim()
            .parse()
            .ok()
            .filter(|y| (1970..=2100).contains(y))?,
        None => now.with_timezone(&offset).year(),
    };
    if parts.next().is_some() {
        return None;
    }
    let date = chrono::NaiveDate::from_ymd_opt(year, month, day)?;
    offset
        .from_local_datetime(&date.and_hms_opt(0, 0, 0)?)
        .single()
        .map(|t| t.with_timezone(&Utc))
}

/// "Hôm nay 10:12", "Hôm qua 10:12", else "28/09 10:12": when a comment was written.
pub fn comment_time(at: DateTime<Utc>, now: DateTime<Utc>, offset: FixedOffset) -> String {
    let (then, today) = (at.with_timezone(&offset), now.with_timezone(&offset));
    let clock = format!("{:02}:{:02}", then.hour(), then.minute());
    match today
        .date_naive()
        .signed_duration_since(then.date_naive())
        .num_days()
    {
        0 => format!("{} {clock}", cat::WORK_DUE_TODAY),
        1 => format!("{} {clock}", copy::YESTERDAY),
        _ => format!("{} {clock}", day_month(at, offset)),
    }
}

/// "12 phút trước".
pub fn ago_label(at: DateTime<Utc>, now: DateTime<Utc>) -> String {
    match ago(at, now) {
        Ago::JustNow => copy::AGO_NOW.to_owned(),
        Ago::Minutes(n) => copy::fill(copy::AGO_MINUTES, &[("count", &n.to_string())]),
        Ago::Hours(n) => copy::fill(copy::AGO_HOURS, &[("count", &n.to_string())]),
        Ago::Days(n) => copy::fill(copy::AGO_DAYS, &[("count", &n.to_string())]),
    }
}

/// What the due column says: "Quá hạn 3 ngày", "Hôm nay", "17:00", or nothing.
pub fn due_label(due: Option<DateTime<Utc>>, now: DateTime<Utc>, offset: FixedOffset) -> String {
    match classify_due(due, now, offset) {
        Due::Overdue { days } => {
            copy::fill(cat::WORK_DUE_OVERDUE_OTHER, &[("count", &days.to_string())])
        }
        Due::Today { time: Some((h, m)) } => format!("{h:02}:{m:02}"),
        Due::Today { time: None } => cat::WORK_DUE_TODAY.to_owned(),
        Due::Later | Due::None => String::new(),
    }
}

/// The catalog's name for a status bucket, for an item whose board names none.
pub fn bucket_label(bucket: Bucket) -> &'static str {
    match bucket {
        Bucket::Todo => cat::WORK_STATUS_TODO,
        Bucket::Doing => cat::WORK_STATUS_DOING,
        Bucket::Review => cat::WORK_STATUS_REVIEW,
        Bucket::Done => cat::WORK_STATUS_DONE,
    }
}

/// Two letters for a workspace tile: the first letters of the first two words, else the first two letters. A
/// trailing number stays whole ("Workspace 10" is "W10"). Same rule as the mobile app.
pub fn workspace_initials(name: &str) -> String {
    let words: Vec<&str> = name.split_whitespace().collect();
    let initials = match words.as_slice() {
        [] => return "?".to_owned(),
        [one] => one.chars().take(2).collect::<String>(),
        [first, .., last] if last.len() <= 2 && last.chars().all(|c| c.is_ascii_digit()) => {
            format!("{}{last}", first.chars().next().unwrap_or('?'))
        }
        [first, second, ..] => [first, second]
            .iter()
            .filter_map(|w| w.chars().next())
            .collect(),
    };
    initials.to_uppercase()
}

/// Two letters for a person: the first letter of the first and of the last word.
pub fn person_initials(name: &str) -> String {
    let words: Vec<&str> = name.split_whitespace().collect();
    let initials = match words.as_slice() {
        [] => return "?".to_owned(),
        [one] => one.chars().take(2).collect::<String>(),
        [first, .., last] => [first, last]
            .iter()
            .filter_map(|w| w.chars().next())
            .collect(),
    };
    initials.to_uppercase()
}

fn hash(id: Uuid) -> usize {
    id.as_bytes()
        .iter()
        .fold(0u32, |h, b| h.wrapping_mul(31).wrapping_add(u32::from(*b))) as usize
}

/// A workspace keeps its tile colour for good: it comes from the id.
pub fn workspace_tone(id: Uuid) -> MarkTone {
    MarkTone::ALL[hash(id) % MarkTone::ALL.len()]
}

/// A person keeps their avatar colour in every list.
pub fn person_tone(id: Option<Uuid>) -> AvatarTone {
    match id {
        Some(id) => AvatarTone::ALL[hash(id) % AvatarTone::ALL.len()],
        None => AvatarTone::Neutral,
    }
}

/// The local hour, for the greeting.
pub fn local_hour(now: DateTime<Utc>, offset: FixedOffset) -> u32 {
    now.with_timezone(&offset).hour()
}

/// The person's UTC offset from the system clock.
pub fn system_offset() -> FixedOffset {
    *chrono::Local::now().offset()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn at(s: &str) -> DateTime<Utc> {
        s.parse().expect("timestamp")
    }
    fn vn() -> FixedOffset {
        FixedOffset::east_opt(7 * 3600).expect("offset")
    }

    #[test]
    fn the_greeting_uses_the_given_name_and_the_hour() {
        assert_eq!(greeting("Nguyễn Thu Hà", 9), "Chào buổi sáng, Hà");
        assert_eq!(greeting("Nguyễn Thu Hà", 12), "Chào buổi trưa, Hà");
        assert_eq!(greeting("Nguyễn Thu Hà", 15), "Chào buổi chiều, Hà");
        assert_eq!(greeting("Nguyễn Thu Hà", 21), "Chào buổi tối, Hà");
        assert_eq!(greeting("Hà (Kế toán)", 9), "Chào buổi sáng, Hà");
        assert_eq!(greeting("  ", 9), cat::HOME_GREETING_PLAIN);
    }

    #[test]
    fn the_date_line_names_the_weekday_in_the_persons_day() {
        // 2026-10-12 is a Monday; 20:00 UTC on the 11th is already the 12th in Vietnam.
        assert_eq!(
            date_line(at("2026-10-11T20:00:00Z"), vn()),
            "Thứ Hai, 12 tháng 10"
        );
        assert_eq!(
            date_line(
                at("2026-10-11T20:00:00Z"),
                FixedOffset::east_opt(0).expect("utc")
            ),
            "Chủ nhật, 11 tháng 10"
        );
    }

    #[test]
    fn how_long_ago_is_worded_in_vietnamese() {
        let now = at("2026-12-05T12:00:00Z");
        assert_eq!(ago_label(at("2026-12-05T11:59:50Z"), now), "vừa xong");
        assert_eq!(ago_label(at("2026-12-05T11:48:00Z"), now), "12 phút trước");
        assert_eq!(ago_label(at("2026-12-05T10:30:00Z"), now), "1 giờ trước");
        assert_eq!(ago_label(at("2026-12-02T12:00:00Z"), now), "3 ngày trước");
    }

    #[test]
    fn the_due_label_is_overdue_days_today_or_a_time() {
        let now = at("2026-12-05T03:00:00Z");
        let label = |due: &str| due_label(Some(at(due)), now, vn());
        assert_eq!(label("2026-12-02T03:00:00Z"), "Quá hạn 3 ngày");
        assert_eq!(label("2026-12-05T10:00:00Z"), "17:00");
        assert_eq!(label("2026-12-04T17:00:00Z"), "Hôm nay");
        assert_eq!(label("2026-12-09T10:00:00Z"), "");
        assert_eq!(due_label(None, now, vn()), "");
    }

    #[test]
    fn initials_follow_the_mobile_rule() {
        assert_eq!(workspace_initials("Minh An Group"), "MA");
        assert_eq!(workspace_initials("Workspace 10"), "W10");
        assert_eq!(workspace_initials("notrelix"), "NO");
        assert_eq!(workspace_initials(""), "?");
        assert_eq!(person_initials("Trần Minh Quân"), "TQ");
        assert_eq!(person_initials("Lý Thu Trang"), "LT");
        assert_eq!(person_initials("demo"), "DE");
    }

    #[test]
    fn tones_are_stable_per_id() {
        let id = Uuid::from_u128(42);
        assert_eq!(workspace_tone(id), workspace_tone(id));
        assert_eq!(person_tone(Some(id)), person_tone(Some(id)));
        assert_eq!(person_tone(None), AvatarTone::Neutral);
    }

    #[test]
    fn a_typed_day_is_read_as_the_start_of_that_day_in_the_persons_calendar() {
        let now: DateTime<Utc> = "2026-10-12T02:41:00Z".parse().expect("time");
        let vn = FixedOffset::east_opt(7 * 3600).expect("offset");
        let day = |text: &str| parse_day(text, now, vn).map(|d| d.to_rfc3339());
        assert_eq!(
            day("20/10/2026").as_deref(),
            Some("2026-10-19T17:00:00+00:00")
        );
        assert_eq!(
            day(" 5/1 ").as_deref(),
            Some("2026-01-04T17:00:00+00:00"),
            "this year when none is typed"
        );
        assert_eq!(day("31/02/2026"), None, "not a day");
        assert_eq!(day("20-10-2026"), None);
        assert_eq!(day("1/2/3/4"), None);
        assert_eq!(day("1/1/1800"), None, "a year nobody means");
        assert_eq!(day(""), None);
    }

    #[test]
    fn a_comments_time_says_today_yesterday_or_the_day() {
        let now: DateTime<Utc> = "2026-10-12T04:30:00Z".parse().expect("time");
        let vn = FixedOffset::east_opt(7 * 3600).expect("offset");
        let at = |s: &str| comment_time(s.parse().expect("time"), now, vn);
        assert_eq!(at("2026-10-12T03:12:00Z"), "Hôm nay 10:12");
        assert_eq!(at("2026-10-11T03:05:00Z"), "Hôm qua 10:05");
        assert_eq!(at("2026-09-28T03:00:00Z"), "28/09 10:00");
        assert_eq!(
            day_month("2026-10-08T17:00:00Z".parse().expect("time"), vn),
            "09/10"
        );
        assert_eq!(
            full_date("2026-10-08T17:00:00Z".parse().expect("time"), vn),
            "09/10/2026"
        );
    }
}
