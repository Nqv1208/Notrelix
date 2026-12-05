//! What the shell remembers between launches, per person on this Mac: the workspace they were in and, for each
//! workspace, which Spaces they left open in the sidebar. Small JSON in the support directory, written atomically
//! off the UI thread; a missing or corrupt file means "start fresh".
use serde::{Deserialize, Serialize};
use std::{
    collections::HashMap,
    fs, io,
    path::{Path, PathBuf},
};
use uuid::Uuid;

const FILE: &str = "shell.json";
/// A workspace nobody has touched the tree of opens its first Spaces, so the sidebar is never an empty column.
pub const DEFAULT_OPEN_SPACES: usize = 2;

#[derive(Clone, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
pub struct ShellState {
    /// The workspace shown last, by person (a shared Mac keeps one choice per account).
    #[serde(default)]
    pub workspace: HashMap<String, Uuid>,
    /// Spaces left open, per workspace. Absent until the person opens or closes one.
    #[serde(default)]
    pub open_spaces: HashMap<Uuid, Vec<Uuid>>,
}

impl ShellState {
    pub fn load(dir: &Path) -> Self {
        fs::read(dir.join(FILE))
            .ok()
            .and_then(|bytes| serde_json::from_slice(&bytes).ok())
            .unwrap_or_default()
    }

    pub fn save(&self, dir: &Path) -> io::Result<()> {
        fs::create_dir_all(dir)?;
        let tmp = dir.join(format!("{FILE}.tmp"));
        fs::write(
            &tmp,
            serde_json::to_vec_pretty(self).map_err(io::Error::other)?,
        )?;
        fs::rename(tmp, dir.join(FILE))
    }

    /// The Spaces open in `workspace`, given the top-level Spaces it has in order.
    pub fn open_in(&self, workspace: Uuid, top_level: &[Uuid]) -> Vec<Uuid> {
        self.open_spaces
            .get(&workspace)
            .cloned()
            .unwrap_or_else(|| {
                top_level
                    .iter()
                    .copied()
                    .take(DEFAULT_OPEN_SPACES)
                    .collect()
            })
    }

    /// Opens or closes one Space. `current` is what [`ShellState::open_in`] answered, so the first change keeps the
    /// default choice for the others.
    pub fn toggle_space(&mut self, workspace: Uuid, current: Vec<Uuid>, space: Uuid) {
        let mut open = current;
        match open.iter().position(|s| *s == space) {
            Some(at) => {
                open.remove(at);
            }
            None => open.push(space),
        }
        self.open_spaces.insert(workspace, open);
    }
}

/// `~/Library/Application Support/me.notrelix.desktop`, or none without a home directory.
pub fn dir() -> Option<PathBuf> {
    crate::window_state::support_dir()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn dir(name: &str) -> PathBuf {
        let dir =
            std::env::temp_dir().join(format!("nx-shell-state-{name}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        dir
    }

    fn id(n: u128) -> Uuid {
        Uuid::from_u128(n)
    }

    #[test]
    fn a_workspace_with_no_choice_opens_its_first_spaces() {
        let state = ShellState::default();
        assert_eq!(
            state.open_in(id(1), &[id(10), id(11), id(12)]),
            [id(10), id(11)]
        );
        assert_eq!(state.open_in(id(1), &[id(10)]), [id(10)]);
        assert!(state.open_in(id(1), &[]).is_empty());
    }

    #[test]
    fn the_first_toggle_keeps_the_default_for_the_others() {
        let mut state = ShellState::default();
        let tops = [id(10), id(11), id(12)];
        let current = state.open_in(id(1), &tops);
        state.toggle_space(id(1), current, id(10));
        assert_eq!(
            state.open_in(id(1), &tops),
            [id(11)],
            "closed one, the other stays open"
        );
        let current = state.open_in(id(1), &tops);
        state.toggle_space(id(1), current, id(12));
        assert_eq!(state.open_in(id(1), &tops), [id(11), id(12)]);
    }

    #[test]
    fn each_workspace_remembers_its_own_tree() {
        let mut state = ShellState::default();
        state.toggle_space(id(1), vec![], id(10));
        assert_eq!(state.open_in(id(1), &[id(10)]), [id(10)]);
        assert_eq!(
            state.open_in(id(2), &[id(20)]),
            [id(20)],
            "another workspace is on its default"
        );
        state.toggle_space(id(1), vec![id(10)], id(10));
        assert!(
            state.open_in(id(1), &[id(10)]).is_empty(),
            "closing the last one is remembered too"
        );
    }

    #[test]
    fn the_state_survives_a_restart() {
        let dir = dir("roundtrip");
        let mut state = ShellState::default();
        state.workspace.insert("user-1".into(), id(1));
        state.toggle_space(id(1), vec![], id(10));
        state.save(&dir).expect("save");
        assert_eq!(ShellState::load(&dir), state);
    }

    #[test]
    fn a_missing_or_corrupt_file_starts_fresh() {
        let dir = dir("corrupt");
        assert_eq!(ShellState::load(&dir), ShellState::default());
        fs::create_dir_all(&dir).expect("mkdir");
        fs::write(dir.join(FILE), b"{ nope").expect("write");
        assert_eq!(ShellState::load(&dir), ShellState::default());
    }
}
