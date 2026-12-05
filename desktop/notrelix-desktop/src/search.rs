//! The Command Palette's logic, with no view in it: how typed text matches (case and diacritics ignored, as the web's
//! `matchesTerm`), how a match is highlighted, how the rows are grouped and filtered, and where a row leads.
//!
//! Folding is one character to one character, so a match found in the folded text maps back to the same range of
//! the original and the highlight can be cut from it.
use crate::{copy, home_catalog as cat, route::Route};
use chrono::{DateTime, FixedOffset, Utc};
use nx_api::{
    home::{Board, Due, classify_due},
    search::{Member, SearchResults},
};
use std::collections::{HashMap, HashSet};
use unicode_normalization::UnicodeNormalization;
use uuid::Uuid;

// ─── Matching ───────────────────────────────────────────────────────────────────────────────────────────────

/// One character without its diacritics and in lower case; `đ` is `d`. A character that folds to anything but one
/// character keeps itself, so offsets hold.
fn fold_char(c: char) -> char {
    if matches!(c, 'đ' | 'Đ') {
        return 'd';
    }
    let base: Vec<char> = std::iter::once(c)
        .nfd()
        .filter(|m| !('\u{300}'..='\u{36f}').contains(m))
        .collect();
    let mut lower = base.first().copied().unwrap_or(c).to_lowercase();
    match (lower.next(), lower.next()) {
        (Some(one), None) if base.len() == 1 => one,
        _ => c,
    }
}

/// `text` in NFC, folded character by character.
fn fold(text: &str) -> Vec<char> {
    text.nfc().map(fold_char).collect()
}

/// Whether `text` holds `term`, ignoring case and diacritics. An empty term matches everything.
pub fn matches(text: &str, term: &str) -> bool {
    rank(text, term).is_some()
}

/// How well `text` matches `term`: 0 when it starts with it, 1 when a word does, 2 when it is inside a word, `None`
/// when it is not there. Lower is better.
pub fn rank(text: &str, term: &str) -> Option<u8> {
    let needle = fold(term.trim());
    if needle.is_empty() {
        return Some(0);
    }
    let hay = fold(text);
    let at = hay.windows(needle.len()).position(|w| w == needle)?;
    Some(if at == 0 {
        0
    } else if !hay[at - 1].is_alphanumeric() {
        1
    } else {
        2
    })
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Segment {
    pub text: String,
    pub hit: bool,
}

/// `text` cut into plain and matching pieces for `term`; every occurrence is a hit, an empty term has none.
pub fn highlight(text: &str, term: &str) -> Vec<Segment> {
    let chars: Vec<char> = text.nfc().collect();
    let needle = fold(term.trim());
    let piece = |from: usize, to: usize, hit: bool| Segment {
        text: chars[from..to].iter().collect(),
        hit,
    };
    if needle.is_empty() {
        return vec![piece(0, chars.len(), false)];
    }
    let hay: Vec<char> = chars.iter().copied().map(fold_char).collect();
    let (mut out, mut from) = (Vec::new(), 0);
    while from + needle.len() <= hay.len() {
        match hay[from..].windows(needle.len()).position(|w| w == needle) {
            Some(offset) => {
                let at = from + offset;
                if at > from {
                    out.push(piece(from, at, false));
                }
                out.push(piece(at, at + needle.len(), true));
                from = at + needle.len();
            }
            None => break,
        }
    }
    if from < chars.len() || out.is_empty() {
        out.push(piece(from, chars.len(), false));
    }
    out
}

// ─── The typed text ─────────────────────────────────────────────────────────────────────────────────────────

/// A leading `>`, `@` or `#` narrows the search to commands, people or boards.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Scope {
    Everything,
    Commands,
    People,
    Boards,
}

/// Reads the typed text: the scope and the term after its prefix, trimmed.
pub fn parse_query(raw: &str) -> (Scope, &str) {
    let text = raw.trim_start();
    let scope = match text.chars().next() {
        Some('>') => Scope::Commands,
        Some('@') => Scope::People,
        Some('#') => Scope::Boards,
        _ => return (Scope::Everything, text.trim()),
    };
    (scope, text[1..].trim())
}

/// Whether the text asks the server anything: a plain word of two characters or more.
pub fn is_searchable(raw: &str) -> bool {
    let (scope, term) = parse_query(raw);
    scope == Scope::Everything && term.chars().count() >= nx_api::search::MIN_SEARCH_CHARS
}

/// The chips of the board: "Tất cả", "Việc", "Board", "Tài liệu", "Người".
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default)]
pub enum Filter {
    #[default]
    All,
    Work,
    Board,
    Doc,
    Person,
}

impl Filter {
    pub const CHIPS: [Filter; 5] = [Self::All, Self::Work, Self::Board, Self::Doc, Self::Person];

    pub fn label(self) -> &'static str {
        match self {
            Self::All => cat::FILTERS_ALL,
            Self::Work => cat::FILTERS_WORK,
            Self::Board => cat::FILTERS_BOARD,
            Self::Doc => cat::FILTERS_DOC,
            Self::Person => cat::FILTERS_PERSON,
        }
    }

    /// The next chip, wrapping (`step` is 1 for Tab and -1 for Shift+Tab).
    pub fn next(self, step: i32) -> Self {
        let at = Self::CHIPS.iter().position(|c| *c == self).unwrap_or(0) as i32;
        Self::CHIPS[(at + step).rem_euclid(Self::CHIPS.len() as i32) as usize]
    }
}

// ─── Rows ───────────────────────────────────────────────────────────────────────────────────────────────────

/// Where a row leads.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Target {
    Home,
    MyWork,
    Inbox,
    Chat,
    Board(Uuid),
    Item {
        board: Uuid,
        item: Uuid,
    },
    Doc(Uuid),
    /// A person: the workspace's members page.
    People,
    /// Quick-Add, on a board when one is known.
    NewItem {
        board: Option<Uuid>,
    },
}

impl Target {
    /// The shell route that shows it; `None` for what is not a place (Quick-Add, the members page).
    pub fn route(&self) -> Option<Route> {
        Some(match self {
            Self::Home => Route::Home,
            Self::MyWork => Route::MyWork,
            Self::Inbox => Route::Inbox,
            Self::Chat => Route::Chat,
            Self::Board(id) => Route::Board(*id),
            Self::Item { board, item } => Route::Item {
                board: *board,
                item: *item,
            },
            Self::Doc(id) => Route::Doc(*id),
            Self::People | Self::NewItem { .. } => return None,
        })
    }

    /// The page of the web app for it, below the web origin.
    pub fn web_path(&self, workspace: Uuid) -> Option<String> {
        match self {
            Self::People => Some(format!("/workspaces/{workspace}/members")),
            other => other.route().map(|r| r.web_path(workspace)),
        }
    }
}

/// The icon of a row (an asset of `nx-ui`).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Glyph {
    Board,
    Work,
    Doc,
    Person,
    Create,
    Inbox,
    Home,
    MyWork,
    Chat,
}

impl Glyph {
    pub fn asset(self) -> &'static str {
        match self {
            Self::Board => "kanban",
            Self::Work | Self::MyWork => "circle-check",
            Self::Doc => "file-text",
            Self::Person => "user",
            Self::Create => "circle-plus",
            Self::Inbox => "inbox",
            Self::Home => "house",
            Self::Chat => "message-circle",
        }
    }
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Row {
    pub id: String,
    pub glyph: Glyph,
    /// The row's text; the typed term is highlighted in it.
    pub title: String,
    /// The grey text at the end of the row.
    pub meta: String,
    pub target: Target,
}

impl Row {
    /// The row as "Gần đây" lists it after it was opened: its kind comes first in the note ("Việc · Chờ duyệt").
    pub fn remembered(&self) -> Row {
        let kind = match self.glyph {
            Glyph::Work => cat::FILTERS_WORK,
            Glyph::Doc => cat::FILTERS_DOC,
            Glyph::Board => cat::FILTERS_BOARD,
            _ => "",
        };
        let meta = if self.meta.starts_with(kind) || kind.is_empty() {
            self.meta.clone()
        } else {
            dot(&[kind, &self.meta])
        };
        Row {
            id: format!("recent:{}", self.id),
            meta,
            ..self.clone()
        }
    }
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Group {
    pub label: &'static str,
    pub rows: Vec<Row>,
}

/// What the search itself is doing, as far as the list shows it.
#[derive(Clone, Copy, Debug)]
pub enum Search<'a> {
    /// No search applies (the text is short, or a command prefix is typed).
    Idle,
    Loading,
    Failed,
    Ready(&'a SearchResults),
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Notice {
    None,
    Loading,
    /// The search could not run: this does not mean nothing matches.
    Failed,
    NoResults,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct View {
    pub groups: Vec<Group>,
    pub notice: Notice,
}

impl View {
    pub fn rows(&self) -> Vec<&Row> {
        self.groups.iter().flat_map(|g| g.rows.iter()).collect()
    }
}

pub struct Inputs<'a> {
    pub query: &'a str,
    pub filter: Filter,
    /// The boards opened lately, newest first.
    pub recents: &'a [Board],
    /// What the person opened through the palette in this session, newest first, as "Gần đây" rows.
    pub opened: &'a [Row],
    pub boards: &'a [Board],
    pub people: &'a [Member],
    pub search: Search<'a>,
    /// The Space names, for "Tài liệu · Công nghệ".
    pub spaces: &'a HashMap<Uuid, String>,
    pub now: DateTime<Utc>,
    pub offset: FixedOffset,
}

/// Rows listed per kind while "Tất cả" is the chip, and while one kind is (the web's limits).
const ALL_LIMIT: usize = 6;
const KIND_LIMIT: usize = 50;
const RECENT_LIMIT: usize = 3;

fn dot(parts: &[&str]) -> String {
    parts
        .iter()
        .filter(|p| !p.is_empty())
        .copied()
        .collect::<Vec<_>>()
        .join(" · ")
}

fn board_row(prefix: &str, board: &Board) -> Row {
    Row {
        id: format!("{prefix}:{}", board.id),
        glyph: Glyph::Board,
        title: board.title.clone(),
        meta: dot(&[
            cat::FILTERS_BOARD,
            board.space_name.as_deref().unwrap_or_default(),
        ]),
        target: Target::Board(board.id),
    }
}

/// Keeps the rows `term` matches, best match first and otherwise in the order they came.
fn ranked<T>(items: impl IntoIterator<Item = T>, term: &str, text: impl Fn(&T) -> &str) -> Vec<T> {
    let mut hits: Vec<(u8, T)> = items
        .into_iter()
        .filter_map(|item| Some((rank(text(&item), term)?, item)))
        .collect();
    hits.sort_by_key(|(rank, _)| *rank);
    hits.into_iter().map(|(_, item)| item).collect()
}

/// What the palette lists for the typed text and the chip.
pub fn build(input: &Inputs) -> View {
    let (scope, term) = parse_query(input.query);
    let everything = scope == Scope::Everything;
    let all = everything && input.filter == Filter::All;
    let limit = if all { ALL_LIMIT } else { KIND_LIMIT };
    let hits = match input.search {
        Search::Ready(hits) => Some(hits),
        _ => None,
    };
    let last_board = input.recents.first();
    let wants = |kind: Filter| everything && (input.filter == Filter::All || input.filter == kind);
    // Boards and people are listed in full only for their own chip; under "Tất cả" they are found by typing.
    let wants_listed = |kind: Filter| wants(kind) && (!term.is_empty() || input.filter == kind);

    let mut groups: Vec<Group> = Vec::new();
    let mut push = |label: &'static str, mut rows: Vec<Row>, cap: usize| {
        rows.truncate(cap);
        if !rows.is_empty() {
            groups.push(Group { label, rows });
        }
    };

    // Gần đây: the boards opened lately, then what was opened here, that the text matches.
    let mut recent_rows: Vec<Row> = Vec::new();
    if all {
        recent_rows.extend(
            ranked(input.recents.iter(), term, |b| b.title.as_str())
                .into_iter()
                .map(|b| board_row("recent", b)),
        );
        for row in input.opened {
            if matches(&row.title, term) && !recent_rows.iter().any(|r| r.target == row.target) {
                recent_rows.push(row.clone());
            }
        }
        recent_rows.truncate(RECENT_LIMIT);
    }
    let recent_boards: HashSet<Uuid> = recent_rows
        .iter()
        .filter_map(|r| match r.target {
            Target::Board(id) => Some(id),
            _ => None,
        })
        .collect();
    push(copy::GROUP_RECENT, recent_rows, RECENT_LIMIT);

    // Hành động: creating an item is always offered; the places only when the text asks for them.
    if all || scope == Scope::Commands {
        let mut actions = vec![Row {
            id: "action:create".into(),
            glyph: Glyph::Create,
            title: match last_board {
                Some(b) => copy::fill(copy::ACTION_CREATE_IN, &[("board", &b.title)]),
                None => copy::ACTION_CREATE.to_owned(),
            },
            meta: copy::META_CREATE.to_owned(),
            target: Target::NewItem {
                board: last_board.map(|b| b.id),
            },
        }];
        let places = [
            ("home", Glyph::Home, copy::ACTION_OPEN_HOME, Target::Home),
            (
                "my-work",
                Glyph::MyWork,
                copy::ACTION_OPEN_MY_WORK,
                Target::MyWork,
            ),
            (
                "inbox",
                Glyph::Inbox,
                copy::ACTION_OPEN_INBOX,
                Target::Inbox,
            ),
            ("chat", Glyph::Chat, copy::ACTION_OPEN_CHAT, Target::Chat),
        ];
        for (id, glyph, title, target) in places {
            // The inbox is always offered, as the board draws it; the other places when the text asks for them.
            if id == "inbox" || matches(title, term) {
                actions.push(Row {
                    id: format!("action:{id}"),
                    glyph,
                    title: title.to_owned(),
                    meta: copy::META_GO.to_owned(),
                    target,
                });
            }
        }
        push(copy::GROUP_ACTIONS, actions, usize::MAX);
    }

    // Việc: what the server found.
    if let (true, Some(hits)) = (wants(Filter::Work), hits) {
        let rows = hits
            .work
            .iter()
            .map(|w| {
                let overdue = matches!(
                    classify_due(w.due_at, input.now, input.offset),
                    Due::Overdue { .. }
                );
                let meta = if overdue {
                    cat::HOME_SECTIONS_OVERDUE.to_owned()
                } else if let Some(note) = &w.child_note {
                    copy::fill(cat::NOTES_CHILD, &[("text", note)])
                } else if let Some(status) = &w.status {
                    status.label.clone()
                } else {
                    w.board_name.clone()
                };
                Row {
                    id: format!("work:{}", w.id),
                    glyph: Glyph::Work,
                    title: match &w.key {
                        Some(key) => format!("{key} {}", w.title),
                        None => w.title.clone(),
                    },
                    meta,
                    target: Target::Item {
                        board: w.board_id,
                        item: w.id,
                    },
                }
            })
            .collect();
        push(cat::FILTERS_WORK, rows, limit);
    }

    // Board: the workspace's boards the text matches, then the server's, once each.
    if scope == Scope::Boards || wants_listed(Filter::Board) {
        let mut seen = recent_boards;
        let mut boards: Vec<Board> = Vec::new();
        for board in ranked(input.boards.iter(), term, |b| b.title.as_str()) {
            if seen.insert(board.id) {
                boards.push(board.clone());
            }
        }
        for hit in hits.iter().flat_map(|h| h.boards.iter()) {
            if seen.insert(hit.id) {
                boards.push(Board {
                    id: hit.id,
                    title: hit.name.clone(),
                    space_id: hit.space_id,
                    space_name: hit.space_id.and_then(|s| input.spaces.get(&s).cloned()),
                });
            }
        }
        push(
            cat::FILTERS_BOARD,
            boards.iter().map(|b| board_row("board", b)).collect(),
            limit,
        );
    }

    // Tài liệu: what the server found.
    if let (true, Some(hits)) = (wants(Filter::Doc), hits) {
        let rows = hits
            .docs
            .iter()
            .map(|d| Row {
                id: format!("doc:{}", d.id),
                glyph: Glyph::Doc,
                title: d.title.clone(),
                meta: dot(&[
                    cat::FILTERS_DOC,
                    d.space_id
                        .and_then(|s| input.spaces.get(&s))
                        .map(String::as_str)
                        .unwrap_or_default(),
                ]),
                target: Target::Doc(d.id),
            })
            .collect();
        push(cat::FILTERS_DOC, rows, limit);
    }

    // Người: the workspace's members the text matches.
    if scope == Scope::People || wants_listed(Filter::Person) {
        let rows = ranked(input.people.iter(), term, |p| p.name.as_str())
            .into_iter()
            .map(|p| Row {
                id: format!("person:{}", p.id),
                glyph: Glyph::Person,
                title: p.name.clone(),
                meta: p
                    .job_title
                    .clone()
                    .unwrap_or_else(|| cat::FILTERS_PERSON.to_owned()),
                target: Target::People,
            })
            .collect();
        push(cat::FILTERS_PERSON, rows, limit);
    }

    // Only the always-offered actions are left: nothing matched.
    let nothing_found = groups
        .iter()
        .flat_map(|g| g.rows.iter())
        .all(|r| r.id.starts_with("action:"));
    let notice = match input.search {
        Search::Failed => Notice::Failed,
        Search::Loading => Notice::Loading,
        _ if !term.is_empty() && nothing_found => Notice::NoResults,
        _ => Notice::None,
    };
    View { groups, notice }
}

/// The index that stays selected after a move; wraps around, `None` for an empty list.
pub fn step(current: Option<usize>, count: usize, forward: bool) -> Option<usize> {
    if count == 0 {
        return None;
    }
    Some(match (current, forward) {
        (None, true) => 0,
        (None, false) => count - 1,
        (Some(i), true) => (i + 1) % count,
        (Some(i), false) => (i + count - 1) % count,
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    use nx_api::{
        home::{Bucket, WorkStatus},
        search::{BoardHit, DocHit, WorkHit},
    };

    fn board(n: u128, title: &str, space: &str) -> Board {
        Board {
            id: Uuid::from_u128(n),
            title: title.into(),
            space_id: None,
            space_name: Some(space.into()),
        }
    }

    fn offset() -> FixedOffset {
        FixedOffset::east_opt(7 * 3600).unwrap_or_else(|| unreachable!())
    }

    fn now() -> DateTime<Utc> {
        DateTime::parse_from_rfc3339("2026-10-12T02:00:00Z")
            .map(|t| t.with_timezone(&Utc))
            .unwrap_or_default()
    }

    struct World {
        recents: Vec<Board>,
        boards: Vec<Board>,
        people: Vec<Member>,
        hits: SearchResults,
        spaces: HashMap<Uuid, String>,
    }

    fn world() -> World {
        let erp = board(1, "Triển khai ERP Q4", "Công nghệ");
        let dong = board(2, "Đóng sổ tháng 10", "Kế toán");
        let sprint = board(3, "Sprint tháng 10", "Công nghệ");
        World {
            recents: vec![erp.clone(), dong.clone()],
            boards: vec![erp, dong, sprint],
            people: vec![
                Member {
                    id: Uuid::from_u128(10),
                    name: "Nguyễn Thu Hà".into(),
                    job_title: Some("Kế toán trưởng".into()),
                },
                Member {
                    id: Uuid::from_u128(11),
                    name: "Hà Minh".into(),
                    job_title: None,
                },
            ],
            hits: SearchResults {
                work: vec![
                    WorkHit {
                        id: Uuid::from_u128(20),
                        key: Some("ERP-142".into()),
                        title: "Chuyển dữ liệu khách hàng sang ERP".into(),
                        board_id: Uuid::from_u128(1),
                        board_name: "Triển khai ERP Q4".into(),
                        status: Some(WorkStatus {
                            label: "Đang làm".into(),
                            bucket: Bucket::Doing,
                        }),
                        due_at: DateTime::parse_from_rfc3339("2026-10-09T10:00:00Z")
                            .ok()
                            .map(|t| t.with_timezone(&Utc)),
                        child_note: None,
                    },
                    WorkHit {
                        id: Uuid::from_u128(21),
                        key: Some("ERP-149".into()),
                        title: "Tối ưu truy vấn".into(),
                        board_id: Uuid::from_u128(1),
                        board_name: "Triển khai ERP Q4".into(),
                        status: Some(WorkStatus {
                            label: "Đang làm".into(),
                            bucket: Bucket::Doing,
                        }),
                        due_at: None,
                        child_note: None,
                    },
                ],
                docs: vec![DocHit {
                    id: Uuid::from_u128(30),
                    title: "Hướng dẫn cutover hệ thống ERP".into(),
                    space_id: Some(Uuid::from_u128(100)),
                    location: None,
                }],
                boards: vec![BoardHit {
                    id: Uuid::from_u128(1),
                    name: "Triển khai ERP Q4".into(),
                    space_id: None,
                }],
            },
            spaces: HashMap::from([(Uuid::from_u128(100), "Công nghệ".to_owned())]),
        }
    }

    fn view(w: &World, query: &str, filter: Filter, ready: bool) -> View {
        let search = if ready {
            Search::Ready(&w.hits)
        } else {
            Search::Idle
        };
        build(&Inputs {
            query,
            filter,
            recents: &w.recents,
            opened: &[],
            boards: &w.boards,
            people: &w.people,
            search,
            spaces: &w.spaces,
            now: now(),
            offset: offset(),
        })
    }

    fn labels(v: &View) -> Vec<&'static str> {
        v.groups.iter().map(|g| g.label).collect()
    }

    #[test]
    fn matching_ignores_case_and_vietnamese_diacritics() {
        assert!(matches("Hoá đơn đầu vào", "hoa don"));
        assert!(matches("Hoá đơn đầu vào", "HOÁ ĐƠN"));
        assert!(matches("hoa don", "Hóa Đơn"));
        assert!(matches("Đóng sổ tháng 10", "dong so"));
        assert!(matches("Nguyễn Thu Hà", "thu ha"));
        assert!(!matches("Nguyễn Thu Hà", "thu hb"));
        assert!(matches("anything", ""));
        // The same text in decomposed form (what some keyboards type) matches the composed one.
        assert!(matches("Hoa\u{301} don", "hoá"));
        assert!(matches("Hoá", "hoa\u{301}"));
    }

    #[test]
    fn ranking_prefers_the_start_then_a_word_then_the_inside() {
        assert_eq!(rank("Đơn hàng", "don"), Some(0));
        assert_eq!(rank("Hoá đơn", "don"), Some(1));
        assert_eq!(rank("Hoá đơn", "oa"), Some(2));
        assert_eq!(rank("Hoá đơn", "xyz"), None);
        let ordered = ranked(
            ["Báo cáo công nợ", "Công nợ", "Quy trình công nợ"],
            "cong",
            |s| s,
        );
        assert_eq!(ordered, ["Công nợ", "Báo cáo công nợ", "Quy trình công nợ"]);
    }

    #[test]
    fn highlight_cuts_the_original_text_at_every_match() {
        let segs = highlight("ERP-142 Chuyển dữ liệu sang erp", "ERP");
        let hits: Vec<_> = segs
            .iter()
            .filter(|s| s.hit)
            .map(|s| s.text.as_str())
            .collect();
        assert_eq!(hits, ["ERP", "erp"]);
        assert_eq!(
            segs.iter().map(|s| s.text.as_str()).collect::<String>(),
            "ERP-142 Chuyển dữ liệu sang erp"
        );
        // A term without diacritics lights the accented word, with the original letters.
        let segs = highlight("Hướng dẫn cutover", "huong");
        assert_eq!(
            segs[0],
            Segment {
                text: "Hướng".into(),
                hit: true
            }
        );
        assert!(highlight("abc", "").iter().all(|s| !s.hit));
    }

    #[test]
    fn a_prefix_narrows_the_scope() {
        assert_eq!(parse_query("  >mở"), (Scope::Commands, "mở"));
        assert_eq!(parse_query("@ hà"), (Scope::People, "hà"));
        assert_eq!(parse_query("#erp"), (Scope::Boards, "erp"));
        assert_eq!(parse_query(" erp "), (Scope::Everything, "erp"));
        assert!(is_searchable("er"));
        assert!(!is_searchable("e"));
        assert!(!is_searchable(">erp"));
    }

    #[test]
    fn nothing_typed_lists_the_recent_boards_and_the_actions() {
        let w = world();
        let v = view(&w, "", Filter::All, false);
        assert_eq!(labels(&v), [copy::GROUP_RECENT, copy::GROUP_ACTIONS]);
        assert_eq!(v.groups[0].rows.len(), 2);
        assert_eq!(v.groups[0].rows[0].meta, "Board · Công nghệ");
        let actions = &v.groups[1].rows;
        assert!(actions[0].title.contains("Triển khai ERP Q4"));
        assert_eq!(
            actions[0].target,
            Target::NewItem {
                board: Some(Uuid::from_u128(1))
            }
        );
        assert_eq!(v.notice, Notice::None);
    }

    #[test]
    fn typing_groups_the_results_and_opens_each_through_its_place() {
        let w = world();
        let v = view(&w, "erp", Filter::All, true);
        assert_eq!(
            labels(&v),
            [
                copy::GROUP_RECENT,
                copy::GROUP_ACTIONS,
                cat::FILTERS_WORK,
                cat::FILTERS_DOC
            ]
        );
        let work = &v.groups[2].rows;
        assert_eq!(work[0].title, "ERP-142 Chuyển dữ liệu khách hàng sang ERP");
        // A due date in the past outranks the status as the row's note.
        assert_eq!(work[0].meta, cat::HOME_SECTIONS_OVERDUE);
        assert_eq!(work[1].meta, "Đang làm");
        assert_eq!(
            work[1].target.web_path(Uuid::from_u128(7)).as_deref(),
            Some(
                format!(
                    "/workspaces/{}/boards/{}?item={}",
                    Uuid::from_u128(7),
                    Uuid::from_u128(1),
                    Uuid::from_u128(21)
                )
                .as_str()
            )
        );
        assert_eq!(v.groups[3].rows[0].meta, "Tài liệu · Công nghệ");
        // The recent board is not listed a second time under Board.
        assert!(
            v.rows()
                .iter()
                .filter(|r| r.target == Target::Board(Uuid::from_u128(1)))
                .count()
                == 1
        );
    }

    #[test]
    fn a_chip_keeps_only_its_kind() {
        let w = world();
        let work = view(&w, "erp", Filter::Work, true);
        assert_eq!(labels(&work), [cat::FILTERS_WORK]);
        let docs = view(&w, "erp", Filter::Doc, true);
        assert_eq!(labels(&docs), [cat::FILTERS_DOC]);
        let boards = view(&w, "erp", Filter::Board, true);
        assert_eq!(labels(&boards), [cat::FILTERS_BOARD]);
        assert_eq!(
            boards.groups[0].rows.len(),
            1,
            "the server's copy of a local board is one row"
        );
        let people = view(&w, "ha", Filter::Person, false);
        assert_eq!(labels(&people), [cat::FILTERS_PERSON]);
        // Both match "ha" ignoring marks; the one that starts with it comes first.
        assert_eq!(people.groups[0].rows[0].title, "Hà Minh");
        assert_eq!(people.groups[0].rows[0].target, Target::People);
    }

    #[test]
    fn a_chip_cycles_in_both_directions() {
        assert_eq!(Filter::All.next(1), Filter::Work);
        assert_eq!(Filter::Person.next(1), Filter::All);
        assert_eq!(Filter::All.next(-1), Filter::Person);
    }

    #[test]
    fn a_failed_search_is_not_an_empty_one() {
        let w = world();
        let v = build(&Inputs {
            query: "erp",
            filter: Filter::All,
            recents: &w.recents,
            opened: &[],
            boards: &w.boards,
            people: &w.people,
            search: Search::Failed,
            spaces: &w.spaces,
            now: now(),
            offset: offset(),
        });
        assert_eq!(v.notice, Notice::Failed);
        let empty = SearchResults::default();
        let none = build(&Inputs {
            query: "zzzz",
            filter: Filter::All,
            recents: &w.recents,
            opened: &[],
            boards: &w.boards,
            people: &w.people,
            search: Search::Ready(&empty),
            spaces: &w.spaces,
            now: now(),
            offset: offset(),
        });
        assert_eq!(none.notice, Notice::NoResults);
    }

    #[test]
    fn places_without_a_desktop_screen_say_so() {
        assert!(Route::Home.has_screen());
        for target in [Target::MyWork] {
            assert!(!target.route().is_some_and(|r| r.has_screen()));
        }
        // These open the desktop's own screens.
        for target in [
            Target::Inbox,
            Target::Chat,
            Target::Board(Uuid::nil()),
            Target::Item {
                board: Uuid::nil(),
                item: Uuid::nil(),
            },
        ] {
            assert!(target.route().is_some_and(|r| r.has_screen()));
        }
        assert_eq!(
            Target::People.web_path(Uuid::from_u128(7)),
            Some(format!("/workspaces/{}/members", Uuid::from_u128(7)))
        );
        assert_eq!(Target::NewItem { board: None }.web_path(Uuid::nil()), None);
    }

    #[test]
    fn selection_wraps_around_the_list() {
        assert_eq!(step(None, 3, true), Some(0));
        assert_eq!(step(None, 3, false), Some(2));
        assert_eq!(step(Some(2), 3, true), Some(0));
        assert_eq!(step(Some(0), 3, false), Some(2));
        assert_eq!(step(None, 0, true), None);
    }
}
