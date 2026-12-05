//! The Space tree of the sidebar as the flat list of rows it draws. Pure: the Spaces, boards and Docs go in, with
//! the set of open Spaces, and the visible rows come out.
use nx_api::home::{Board, Doc, Space};
use std::collections::HashSet;
use uuid::Uuid;

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum RowKind {
    Space { open: bool },
    Board,
    Doc,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Row {
    pub id: Uuid,
    pub kind: RowKind,
    pub title: String,
    /// Nesting level: 0 for a top-level Space, 1 for what is inside it, and so on.
    pub depth: usize,
}

/// A Space shows its boards, then its Docs at the root of the Space, then its child Spaces. A closed Space shows
/// none of them. Boards and Docs that sit in no Space (or in one the person cannot see) come last, at the top level,
/// so nothing the person can open goes missing.
pub fn rows(spaces: &[Space], boards: &[Board], docs: &[Doc], open: &HashSet<Uuid>) -> Vec<Row> {
    let known: HashSet<Uuid> = spaces.iter().map(|s| s.id).collect();
    let mut out = Vec::new();
    for space in spaces
        .iter()
        .filter(|s| s.parent.is_none_or(|p| !known.contains(&p)))
    {
        push_space(space, 0, spaces, boards, docs, open, &mut out);
    }
    let placed = |space: Option<Uuid>| space.is_some_and(|s| known.contains(&s));
    out.extend(boards.iter().filter(|b| !placed(b.space_id)).map(|b| Row {
        id: b.id,
        kind: RowKind::Board,
        title: b.title.clone(),
        depth: 0,
    }));
    out.extend(
        docs.iter()
            .filter(|d| d.parent.is_none() && !placed(d.space_id))
            .map(|d| Row {
                id: d.id,
                kind: RowKind::Doc,
                title: d.title.clone(),
                depth: 0,
            }),
    );
    out
}

fn push_space(
    space: &Space,
    depth: usize,
    spaces: &[Space],
    boards: &[Board],
    docs: &[Doc],
    open: &HashSet<Uuid>,
    out: &mut Vec<Row>,
) {
    let is_open = open.contains(&space.id);
    out.push(Row {
        id: space.id,
        kind: RowKind::Space { open: is_open },
        title: space.name.clone(),
        depth,
    });
    if !is_open {
        return;
    }
    out.extend(
        boards
            .iter()
            .filter(|b| b.space_id == Some(space.id))
            .map(|b| Row {
                id: b.id,
                kind: RowKind::Board,
                title: b.title.clone(),
                depth: depth + 1,
            }),
    );
    out.extend(
        docs.iter()
            .filter(|d| d.space_id == Some(space.id) && d.parent.is_none())
            .map(|d| Row {
                id: d.id,
                kind: RowKind::Doc,
                title: d.title.clone(),
                depth: depth + 1,
            }),
    );
    for child in spaces.iter().filter(|s| s.parent == Some(space.id)) {
        push_space(child, depth + 1, spaces, boards, docs, open, out);
    }
}

/// The top-level Spaces, in order: what a workspace opens by default.
pub fn top_level(spaces: &[Space]) -> Vec<Uuid> {
    let known: HashSet<Uuid> = spaces.iter().map(|s| s.id).collect();
    spaces
        .iter()
        .filter(|s| s.parent.is_none_or(|p| !known.contains(&p)))
        .map(|s| s.id)
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn id(n: u128) -> Uuid {
        Uuid::from_u128(n)
    }
    fn space(n: u128, name: &str, parent: Option<u128>) -> Space {
        Space {
            id: id(n),
            parent: parent.map(id),
            name: name.into(),
            position: String::new(),
        }
    }
    fn board(n: u128, title: &str, space: Option<u128>) -> Board {
        Board {
            id: id(n),
            title: title.into(),
            space_id: space.map(id),
            space_name: None,
        }
    }
    fn doc(n: u128, title: &str, space: Option<u128>, parent: Option<u128>) -> Doc {
        Doc {
            id: id(n),
            title: title.into(),
            space_id: space.map(id),
            parent: parent.map(id),
        }
    }

    fn titles(rows: &[Row]) -> Vec<(usize, &str)> {
        rows.iter().map(|r| (r.depth, r.title.as_str())).collect()
    }

    #[test]
    fn an_open_space_shows_boards_then_docs_and_a_closed_one_shows_nothing() {
        let spaces = [space(1, "Công nghệ", None), space(2, "Kế toán", None)];
        let boards = [
            board(10, "Triển khai ERP Q4", Some(1)),
            board(11, "Đóng sổ", Some(2)),
        ];
        let docs = [doc(20, "Tài liệu kỹ thuật", Some(1), None)];
        let open: HashSet<Uuid> = [id(1)].into();
        let rows = rows(&spaces, &boards, &docs, &open);
        assert_eq!(
            titles(&rows),
            [
                (0, "Công nghệ"),
                (1, "Triển khai ERP Q4"),
                (1, "Tài liệu kỹ thuật"),
                (0, "Kế toán")
            ]
        );
        assert_eq!(rows[0].kind, RowKind::Space { open: true });
        assert_eq!(rows[3].kind, RowKind::Space { open: false });
    }

    #[test]
    fn child_spaces_nest_under_their_parent_and_nested_docs_stay_out() {
        let spaces = [space(1, "Công nghệ", None), space(2, "Backend", Some(1))];
        let boards = [board(10, "API", Some(2))];
        let docs = [
            doc(20, "Gốc", Some(1), None),
            doc(21, "Con", Some(1), Some(20)),
        ];
        let open: HashSet<Uuid> = [id(1), id(2)].into();
        assert_eq!(
            titles(&rows(&spaces, &boards, &docs, &open)),
            [(0, "Công nghệ"), (1, "Gốc"), (1, "Backend"), (2, "API")]
        );
    }

    #[test]
    fn what_sits_in_no_visible_space_comes_last_at_the_top_level() {
        let spaces = [space(1, "Công nghệ", None)];
        let boards = [board(10, "Lạc", None), board(11, "Của space ẩn", Some(99))];
        let docs = [doc(20, "Tài liệu lạc", None, None)];
        let rows = rows(&spaces, &boards, &docs, &HashSet::new());
        assert_eq!(
            titles(&rows),
            [
                (0, "Công nghệ"),
                (0, "Lạc"),
                (0, "Của space ẩn"),
                (0, "Tài liệu lạc")
            ]
        );
    }

    #[test]
    fn a_child_of_a_hidden_space_is_shown_as_top_level() {
        let spaces = [space(2, "Backend", Some(99))];
        assert_eq!(top_level(&spaces), [id(2)]);
        assert_eq!(
            titles(&rows(&spaces, &[], &[], &HashSet::new())),
            [(0, "Backend")]
        );
    }
}
