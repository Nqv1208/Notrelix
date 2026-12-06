//! What each realtime fact makes stale. A pure function from a frame to the cache keys to invalidate, so it is tested
//! without a socket or a window. The keys and the rules are the web's:
//! - `inbox.changed` (the person's own stream): the inbox summary, and the open workspace's inbox list
//!   (`inboxChangedInvalidation`);
//! - `workspace.*`: everything of the workspace (`workspaceRealtimeAdapter`);
//! - `board.board`: the Work Management reads of the workspace (`workManagementRealtimeAdapter`);
//! - `chat.*` on a channel stream: that channel's history, the open threads and the conversation list;
//! - `chat.unread.changed` (the person's own stream): the unread counters and the lists that show them.
//!
//! The desktop never patches a cache from a payload: it marks the keys stale and the mounted views refetch, where
//! the server checks access again. A frame of another workspace than the open one belongs to a previous scope and
//! changes nothing, except the inbox, whose summary spans workspaces.
use crate::{checkpoint::Gap, protocol::Event, protocol::Scope};
use nx_api::{cache::Key, keys};
use uuid::Uuid;

/// What the app has open: the signed-in account and the workspace on screen.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Open {
    pub account: Option<Uuid>,
    pub workspace: Uuid,
}

pub const INBOX_CHANGED: &str = "inbox.changed";
pub const BOARD_CHANGED: &str = "board.board";
pub const CHAT_UNREAD_CHANGED: &str = "chat.unread.changed";

/// The keys one event makes stale.
pub fn invalidations(event: &Event, open: &Open) -> Vec<Key> {
    let kind = event.event_type.as_str();
    let frame_workspace = event.workspace_id;
    if kind == INBOX_CHANGED {
        let mut stale: Vec<Key> = open.account.map(keys::inbox_summary).into_iter().collect();
        if frame_workspace == Some(open.workspace) {
            stale.push(keys::inbox(open.workspace));
        }
        return stale;
    }
    if frame_workspace != Some(open.workspace) {
        return Vec::new();
    }
    let workspace = open.workspace;
    if kind.starts_with("workspace.") {
        return vec![keys::workspace_root(workspace)];
    }
    if kind == BOARD_CHANGED {
        return vec![keys::work_management(workspace), keys::home_feed(workspace)];
    }
    if kind == CHAT_UNREAD_CHANGED {
        return vec![
            keys::chat_unread(workspace),
            keys::chat_conversations(workspace),
            keys::chat_channels(workspace),
        ];
    }
    if let Some(chat) = kind.strip_prefix("chat.") {
        let mut stale = Vec::new();
        if let Some(channel) = event.resource_id {
            stale.push(keys::chat_messages(workspace, channel));
        }
        // A reply joins a thread the person may have open, and a new message moves a conversation's preview.
        stale.push(thread_prefix(workspace));
        if chat.starts_with("message.") {
            stale.push(keys::chat_conversations(workspace));
        } else if chat.starts_with("space.") {
            stale.push(keys::chat_channels(workspace));
        }
        return stale;
    }
    Vec::new()
}

fn thread_prefix(workspace: Uuid) -> Key {
    Key::new([
        "workspace",
        workspace.to_string().as_str(),
        "chat",
        "thread",
    ])
}

/// Why a subscription's incremental history can no longer be trusted.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Recovery {
    /// The gateway confirmed the subscription: what was fetched before it may predate it.
    Subscribed,
    Stream(Gap),
    PermissionLost,
    AccessChanged,
}

/// The keys to read again after a recovery signal of `scope`. Mirrors the web's host: a workspace-level signal
/// revalidates the whole workspace and the inbox badge; a channel reloads its history; the person's own stream
/// reloads the counters.
pub fn recovery(scope: &Scope, why: Recovery, open: &Open) -> Vec<Key> {
    let workspace = open.workspace;
    match scope {
        Scope::Channel(channel) => match why {
            Recovery::PermissionLost => vec![keys::chat_channels(workspace)],
            _ => vec![
                keys::chat_messages(workspace, *channel),
                keys::chat_conversations(workspace),
            ],
        },
        Scope::User(_) => {
            let mut stale = vec![
                keys::chat_unread(workspace),
                keys::chat_conversations(workspace),
            ];
            stale.extend(open.account.map(keys::inbox_summary));
            stale.push(keys::inbox(workspace));
            stale
        }
        Scope::Page(_) => Vec::new(),
        Scope::Workspace(id) | Scope::Board(id) => {
            let _ = id;
            let mut stale = vec![keys::workspace_root(workspace)];
            stale.extend(open.account.map(keys::inbox_summary));
            stale
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const W: Uuid = Uuid::from_u128(1);
    const OTHER: Uuid = Uuid::from_u128(2);
    const A: Uuid = Uuid::from_u128(3);
    const CH: Uuid = Uuid::from_u128(4);
    const OPEN: Open = Open {
        account: Some(A),
        workspace: W,
    };

    fn event(kind: &str, workspace: Uuid, resource: Option<Uuid>) -> Event {
        Event {
            subscription_id: "x".into(),
            event_id: "e".into(),
            event_type: kind.into(),
            stream_key: "s".into(),
            stream_version: 1,
            resource_id: resource,
            workspace_id: Some(workspace),
            payload_omitted: false,
            payload: None,
        }
    }

    #[test]
    fn an_inbox_change_refreshes_the_badge_and_the_open_workspaces_list() {
        let stale = invalidations(&event(INBOX_CHANGED, W, None), &OPEN);
        assert_eq!(stale, [keys::inbox_summary(A), keys::inbox(W)]);
    }

    #[test]
    fn an_inbox_change_in_another_workspace_refreshes_the_badge_only() {
        let stale = invalidations(&event(INBOX_CHANGED, OTHER, None), &OPEN);
        assert_eq!(stale, [keys::inbox_summary(A)]);
    }

    #[test]
    fn a_frame_of_another_workspace_changes_nothing() {
        for kind in [
            "workspace.space",
            "board.board",
            "chat.message.created",
            CHAT_UNREAD_CHANGED,
        ] {
            assert!(
                invalidations(&event(kind, OTHER, Some(CH)), &OPEN).is_empty(),
                "{kind}"
            );
        }
    }

    #[test]
    fn a_workspace_event_makes_the_whole_workspace_stale() {
        let stale = invalidations(&event("workspace.space", W, None), &OPEN);
        assert_eq!(stale, [keys::workspace_root(W)]);
        assert!(keys::my_work(W).starts_with(&stale[0]));
        assert!(keys::inbox(W).starts_with(&stale[0]));
    }

    #[test]
    fn a_board_event_reaches_my_work_home_and_the_board_reads() {
        let stale = invalidations(&event(BOARD_CHANGED, W, Some(CH)), &OPEN);
        assert!(stale.iter().any(|p| keys::my_work(W).starts_with(p)));
        assert!(stale.iter().any(|p| keys::home_feed(W).starts_with(p)));
        assert!(stale.iter().any(|p| keys::board_form(W, CH).starts_with(p)));
        assert!(!stale.iter().any(|p| keys::inbox(W).starts_with(p)));
    }

    #[test]
    fn a_new_message_reloads_its_channel_and_the_conversation_list_but_not_another_channel() {
        let stale = invalidations(&event("chat.message.created", W, Some(CH)), &OPEN);
        assert!(
            stale
                .iter()
                .any(|p| keys::chat_messages(W, CH).starts_with(p))
        );
        assert!(
            stale
                .iter()
                .any(|p| keys::chat_conversations(W).starts_with(p))
        );
        assert!(
            !stale
                .iter()
                .any(|p| keys::chat_messages(W, OTHER).starts_with(p))
        );
        assert!(
            stale
                .iter()
                .any(|p| keys::chat_thread(W, OTHER).starts_with(p))
        );
    }

    #[test]
    fn a_space_change_reloads_the_channel_list() {
        let stale = invalidations(&event("chat.space.changed", W, Some(CH)), &OPEN);
        assert!(stale.iter().any(|p| keys::chat_channels(W).starts_with(p)));
    }

    #[test]
    fn an_unread_change_reaches_the_counter_and_the_lists_that_show_it() {
        let stale = invalidations(&event(CHAT_UNREAD_CHANGED, W, Some(CH)), &OPEN);
        assert!(
            stale
                .iter()
                .any(|p| keys::chat_unread_summary(W).starts_with(p))
        );
        assert!(stale.iter().any(|p| keys::chat_channels(W).starts_with(p)));
        assert!(
            stale
                .iter()
                .any(|p| keys::chat_conversations(W).starts_with(p))
        );
    }

    #[test]
    fn an_unknown_event_changes_nothing() {
        assert!(invalidations(&event("automation.run.changed", W, None), &OPEN).is_empty());
    }

    #[test]
    fn a_workspace_recovery_also_refreshes_the_inbox_badge() {
        let stale = recovery(&Scope::Workspace(W), Recovery::Subscribed, &OPEN);
        assert!(stale.iter().any(|p| keys::my_work(W).starts_with(p)));
        assert!(stale.iter().any(|p| keys::inbox_summary(A).starts_with(p)));
    }

    #[test]
    fn a_channel_recovery_reloads_its_history_and_losing_access_reloads_the_list() {
        let stale = recovery(&Scope::Channel(CH), Recovery::Stream(Gap::Gap), &OPEN);
        assert!(
            stale
                .iter()
                .any(|p| keys::chat_messages(W, CH).starts_with(p))
        );
        let stale = recovery(&Scope::Channel(CH), Recovery::PermissionLost, &OPEN);
        assert_eq!(stale, [keys::chat_channels(W)]);
    }

    #[test]
    fn the_persons_own_stream_recovers_the_counters_and_the_inbox() {
        let stale = recovery(&Scope::User(A), Recovery::Stream(Gap::Reset), &OPEN);
        assert!(stale.iter().any(|p| keys::chat_unread(W).starts_with(p)));
        assert!(stale.iter().any(|p| keys::inbox_summary(A).starts_with(p)));
        assert!(stale.iter().any(|p| keys::inbox(W).starts_with(p)));
    }
}
