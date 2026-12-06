//! The resource keys of the shell and Home, spelled as the web spells them (`@notrelix/query` scopes every key under
//! `account/<id>` or `workspace/<id>`). Same names mean the same invalidation: a write that refreshes
//! `["workspace", id, "work-management", "my-work-extended"]` on the web refreshes it here.
use crate::cache::Key;
use uuid::Uuid;

fn account(account_id: Uuid, rest: &[&str]) -> Key {
    let id = account_id.to_string();
    Key::new(
        ["account", id.as_str()]
            .into_iter()
            .chain(rest.iter().copied()),
    )
}

fn workspace(workspace_id: Uuid, rest: &[&str]) -> Key {
    let id = workspace_id.to_string();
    Key::new(
        ["workspace", id.as_str()]
            .into_iter()
            .chain(rest.iter().copied()),
    )
}

/// `workspaceQueryKeys.all`: the person's workspaces.
pub fn workspaces(account_id: Uuid) -> Key {
    account(account_id, &["workspaces"])
}

/// `inboxSummaryQueryKey`: unread per workspace and in total.
pub fn inbox_summary(account_id: Uuid) -> Key {
    account(account_id, &["workspace-feed", "inbox-summary"])
}

/// Everything a workspace-feed write refreshes for the account (the inbox badges ride on it).
pub fn account_feed(account_id: Uuid) -> Key {
    account(account_id, &["workspace-feed"])
}

/// `myWorkExtendedQueryKey`.
pub fn my_work(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["work-management", "my-work-extended"])
}

/// `homeFeedQueryKey`.
pub fn home_feed(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["workspace-feed", "home"])
}

/// `inboxQueryKey`: the workspace's inbox list (read by the Inbox screen, refreshed by every feed write).
pub fn inbox(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["workspace-feed", "inbox"])
}

/// `wmQueryKeys.workspaceList`: the boards the person can read.
pub fn boards(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["work-management", "boards", "workspace"])
}

/// `docsQueryKeys.list`: the Docs the person can read.
pub fn docs(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["documents", "list"])
}

/// `workspaceQueryKeys.spaceTree`.
pub fn space_tree(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["workspace", "spaces", "tree"])
}

/// A Space's overview (board progress). Under `spaces`, so any Space write refreshes it.
pub fn space_overview(workspace_id: Uuid, space_id: Uuid) -> Key {
    let space = space_id.to_string();
    workspace(
        workspace_id,
        &["workspace", "spaces", "overview", space.as_str()],
    )
}

/// `workspaceQueryKeys.recents`.
pub fn recents(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["workspace", "navigation", "recents"])
}

/// `chatQueryKeys.unread`.
pub fn chat_unread(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["chat", "unread"])
}

/// `chatQueryKeys.all`: every chat read of a workspace.
pub fn chat_all(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["chat"])
}

/// `chatQueryKeys.channels`.
pub fn chat_channels(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["chat", "channels"])
}

/// `chatQueryKeys.conversations`: the direct and group conversations.
pub fn chat_conversations(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["chat", "conversations"])
}

/// `chatQueryKeys.messages`: the history of one channel or conversation.
pub fn chat_messages(workspace_id: Uuid, space_id: Uuid) -> Key {
    let space = space_id.to_string();
    workspace(workspace_id, &["chat", "messages", space.as_str()])
}

/// `chatQueryKeys.thread`: the replies of one thread (its root message id).
pub fn chat_thread(workspace_id: Uuid, root_id: Uuid) -> Key {
    let root = root_id.to_string();
    workspace(workspace_id, &["chat", "thread", root.as_str()])
}

/// `chatQueryKeys.unread` with the per-space counters: one read serves the sidebar total and each row's badge.
pub fn chat_unread_summary(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["chat", "unread", "summary"])
}

/// The root of every read of a workspace (`["workspace", id]`): what a workspace-wide recovery refreshes.
pub fn workspace_root(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &[])
}

/// Every Work Management read of a workspace: a board change makes them stale.
pub fn work_management(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["work-management"])
}

/// `command-search`: what a typed word finds in a workspace (one entry per word).
pub fn command_search(workspace_id: Uuid, term: &str) -> Key {
    workspace(workspace_id, &["command-search", term])
}

/// The workspace's people.
pub fn members(workspace_id: Uuid) -> Key {
    workspace(workspace_id, &["workspace", "members"])
}

/// What Quick-Add offers on one board (lists, statuses, people).
pub fn board_form(workspace_id: Uuid, board_id: Uuid) -> Key {
    let board = board_id.to_string();
    workspace(
        workspace_id,
        &["work-management", "board-form", board.as_str()],
    )
}

/// `wmQueryKeys.fullBoard`: a board with its lanes and cards.
pub fn board_full(workspace_id: Uuid, board_id: Uuid) -> Key {
    let board = board_id.to_string();
    workspace(
        workspace_id,
        &["work-management", "boards", "full", board.as_str()],
    )
}

/// `wmQueryKeys.cardDetail`: one item as the popup shows it.
pub fn item(workspace_id: Uuid, item_id: Uuid) -> Key {
    let item = item_id.to_string();
    workspace(
        workspace_id,
        &["work-management", "cards", "detail", item.as_str()],
    )
}

/// `wmQueryKeys.cardComments`: an item's comments.
pub fn item_comments(workspace_id: Uuid, item_id: Uuid) -> Key {
    let item = item_id.to_string();
    workspace(
        workspace_id,
        &["work-management", "cards", "comments", item.as_str()],
    )
}

/// Every key a write on an item refreshes: its board, the item, and what the work feed shows of it.
pub fn item_write_scope(
    account_id: Option<Uuid>,
    workspace_id: Uuid,
    board_id: Uuid,
    item_id: Uuid,
) -> Vec<Key> {
    let mut keys = vec![
        board_full(workspace_id, board_id),
        item(workspace_id, item_id),
    ];
    keys.extend(feed_write_scope(account_id, workspace_id));
    keys
}

/// Every key the work feed's writes refresh in a workspace (`invalidateFeed` on the web): My work, Home, the inbox
/// and the account's feed badges. The board's own cache is not held by the desktop yet.
pub fn feed_write_scope(account_id: Option<Uuid>, workspace_id: Uuid) -> Vec<Key> {
    let mut keys = vec![
        my_work(workspace_id),
        home_feed(workspace_id),
        inbox(workspace_id),
    ];
    keys.extend(account_id.map(account_feed));
    keys
}

#[cfg(test)]
mod tests {
    use super::*;

    const W: Uuid = Uuid::from_u128(1);
    const A: Uuid = Uuid::from_u128(2);

    #[test]
    fn keys_are_the_webs_paths() {
        assert_eq!(
            home_feed(W).parts(),
            ["workspace", &W.to_string(), "workspace-feed", "home"]
        );
        assert_eq!(
            inbox_summary(A).parts(),
            ["account", &A.to_string(), "workspace-feed", "inbox-summary"]
        );
    }

    #[test]
    fn a_feed_write_reaches_the_inbox_summary_through_the_account_feed_prefix() {
        assert!(inbox_summary(A).starts_with(&account_feed(A)));
        let scope = feed_write_scope(Some(A), W);
        assert!(
            scope
                .iter()
                .any(|prefix| inbox_summary(A).starts_with(prefix))
        );
        assert!(scope.iter().any(|prefix| my_work(W).starts_with(prefix)));
    }

    #[test]
    fn a_card_write_reaches_its_board_its_detail_and_the_feed() {
        let scope = item_write_scope(Some(A), W, A, W);
        assert!(scope.contains(&board_full(W, A)) && scope.contains(&item(W, W)));
        assert!(scope.iter().any(|p| my_work(W).starts_with(p)));
        assert_eq!(
            board_full(W, A).parts()[2..4],
            ["work-management", "boards"]
        );
    }

    #[test]
    fn a_space_write_prefix_covers_the_tree_and_the_overviews() {
        let spaces = Key::new(["workspace", &W.to_string(), "workspace", "spaces"]);
        assert!(space_tree(W).starts_with(&spaces));
        assert!(space_overview(W, A).starts_with(&spaces));
        assert!(!recents(W).starts_with(&spaces));
    }
}
