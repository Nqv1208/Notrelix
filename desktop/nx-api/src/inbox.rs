//! The person's Inbox of one workspace: the generated DTOs mapped to the view model the screen draws, the filters and
//! counts the tabs show, and the calls that read and change it. The mapping follows the web's (`toInboxDto`): an entry
//! without an id is dropped, a type the screen does not know is drawn as a plain system row, never dropped.
//!
//! Every call goes through [`Api::authed_client`] like the rest, so the session refreshes the token and replays a 401.
use crate::{
    Api, ApiError,
    api::settle,
    generated::types::{
        NotrelixApiContractsCollaborationNotificationsRequestsSnoozeInboxEntryRequest as SnoozeBody,
        NotrelixApplicationFeaturesWorkManagementBoardItemsQueriesGetWorkspaceInboxInboxEntryDto as EntryDto,
        NotrelixApplicationFeaturesWorkManagementBoardItemsQueriesGetWorkspaceInboxWorkspaceInboxDto as InboxDto,
    },
};
use chrono::{DateTime, Utc};
use uuid::Uuid;

/// The most entries one read loads: the web's page size.
pub const PAGE_LIMIT: i32 = 30;

/// Which list is read: the default one, the entries marked done, or the snoozed ones.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum View {
    Inbox,
    Done,
    Snoozed,
}

impl View {
    fn state(self) -> Option<&'static str> {
        match self {
            Self::Inbox => None,
            Self::Done => Some("done"),
            Self::Snoozed => Some("snoozed"),
        }
    }
}

/// What kind of notification an entry is, by the producer's type (`INBOX_TYPES` of the web).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Kind {
    ApprovalRequested,
    ApprovalApproved,
    ApprovalRejected,
    Mention,
    Overdue,
    Assigned,
    FollowedStatus,
    FollowedComment,
    FollowedAssignee,
    CommentReply,
    Automation,
    DueTomorrow,
    DueReminder,
    Nudge,
    FormResponse,
    ChatMention,
    ChatDirect,
    ChatThread,
    ChatBroadcast,
    ChatRemoved,
    /// A type this version does not know.
    System,
}

pub fn kind_of(producer_type: &str) -> Kind {
    match producer_type {
        "approval.requested" => Kind::ApprovalRequested,
        "approval.approved" => Kind::ApprovalApproved,
        "approval.rejected" => Kind::ApprovalRejected,
        "mention.created" => Kind::Mention,
        "work.item.assigned" => Kind::Assigned,
        "work.item.assignee-added" => Kind::FollowedAssignee,
        "work.item.status-changed" => Kind::FollowedStatus,
        "work.item.commented" | "documents.page.commented" => Kind::FollowedComment,
        "collaboration.comment.replied" => Kind::CommentReply,
        "work.item.automation" => Kind::Automation,
        "work.item.due-tomorrow" => Kind::DueTomorrow,
        "work.item.overdue" => Kind::Overdue,
        "work.item.due-reminder" => Kind::DueReminder,
        "work.item.reminder" => Kind::Nudge,
        "work.form.submission-created" => Kind::FormResponse,
        "chat.mention" => Kind::ChatMention,
        "chat.direct-message" => Kind::ChatDirect,
        "chat.thread-reply" => Kind::ChatThread,
        "chat.broadcast" => Kind::ChatBroadcast,
        "chat.message-removed" => Kind::ChatRemoved,
        _ => Kind::System,
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ApprovalStatus {
    Pending,
    Approved,
    Rejected,
    Cancelled,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Approval {
    pub request_id: Uuid,
    pub status: ApprovalStatus,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum TargetKind {
    Item,
    Doc,
    Board,
    Chat,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Person {
    pub id: Uuid,
    pub name: String,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Target {
    pub kind: TargetKind,
    pub id: Option<Uuid>,
    pub key: Option<String>,
    pub title: String,
    pub board_id: Option<Uuid>,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Entry {
    pub id: Uuid,
    pub created_at: DateTime<Utc>,
    pub unread: bool,
    pub kind: Kind,
    pub actor: Option<Person>,
    pub needs_reply: bool,
    pub approval: Option<Approval>,
    pub muted: bool,
    pub snoozed_until: Option<DateTime<Utc>>,
    pub target: Target,
    pub excerpt: Option<String>,
}

impl Entry {
    pub fn is_mention(&self) -> bool {
        matches!(self.kind, Kind::Mention | Kind::ChatMention)
    }

    /// An approval request still waiting for the person's answer: "Duyệt" and "Yêu cầu sửa" act on it.
    pub fn awaits_approval(&self) -> bool {
        self.kind == Kind::ApprovalRequested
            && self
                .approval
                .is_some_and(|a| a.status == ApprovalStatus::Pending)
    }
}

/// The tabs above the list.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Filter {
    All,
    Unread,
    Mention,
    Approval,
}

impl Filter {
    pub const ALL: [Filter; 4] = [Self::All, Self::Unread, Self::Mention, Self::Approval];

    pub fn admits(self, entry: &Entry) -> bool {
        match self {
            Self::All => true,
            Self::Unread => entry.unread,
            Self::Mention => entry.is_mention(),
            Self::Approval => entry.awaits_approval(),
        }
    }
}

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Inbox {
    pub items: Vec<Entry>,
    pub next_cursor: Option<String>,
}

impl Inbox {
    pub fn from_dto(dto: InboxDto) -> Self {
        let mut items: Vec<Entry> = dto
            .items
            .unwrap_or_default()
            .into_iter()
            .filter_map(entry)
            .collect();
        // Newest first: the screen groups by day from the top.
        items.sort_by_key(|a| std::cmp::Reverse(a.created_at));
        Self {
            items,
            next_cursor: dto.next_cursor.filter(|c| !c.is_empty()),
        }
    }

    pub fn count(&self, filter: Filter) -> usize {
        self.items.iter().filter(|e| filter.admits(e)).count()
    }

    pub fn visible(&self, filter: Filter) -> Vec<&Entry> {
        self.items.iter().filter(|e| filter.admits(e)).collect()
    }

    pub fn get(&self, id: Uuid) -> Option<&Entry> {
        self.items.iter().find(|e| e.id == id)
    }

    /// An optimistic read or unread mark.
    pub fn set_unread(&mut self, id: Uuid, unread: bool) {
        if let Some(entry) = self.items.iter_mut().find(|e| e.id == id) {
            entry.unread = unread;
        }
    }

    /// An entry leaves this list (done, snoozed, or reopened from the other list).
    pub fn remove(&mut self, id: Uuid) {
        self.items.retain(|e| e.id != id);
    }

    pub fn mark_all_read(&mut self) {
        for entry in &mut self.items {
            entry.unread = false;
        }
    }

    /// The entry an arrow key moves to from `current`, among the ones the filter shows.
    pub fn neighbour(&self, filter: Filter, current: Option<Uuid>, down: bool) -> Option<Uuid> {
        let shown = self.visible(filter);
        let at = current.and_then(|id| shown.iter().position(|e| e.id == id));
        let next = match (at, down) {
            (None, _) => 0,
            (Some(i), true) => (i + 1).min(shown.len().saturating_sub(1)),
            (Some(i), false) => i.saturating_sub(1),
        };
        shown.get(next).map(|e| e.id)
    }
}

fn entry(dto: EntryDto) -> Option<Entry> {
    let target = dto.target;
    let target_kind = match target.as_ref().and_then(|t| t.kind.as_deref()) {
        Some("doc") => TargetKind::Doc,
        Some("board") => TargetKind::Board,
        Some("chat") => TargetKind::Chat,
        _ => TargetKind::Item,
    };
    let approval = dto.approval.and_then(|a| {
        let status = match a.status.as_deref()?.to_ascii_lowercase().as_str() {
            "pending" => ApprovalStatus::Pending,
            "approved" => ApprovalStatus::Approved,
            "rejected" => ApprovalStatus::Rejected,
            "cancelled" => ApprovalStatus::Cancelled,
            _ => return None,
        };
        Some(Approval {
            request_id: a.request_id?,
            status,
        })
    });
    Some(Entry {
        id: dto.id?,
        created_at: dto.created_at?,
        unread: dto.unread == Some(true),
        kind: kind_of(dto.type_.as_deref().unwrap_or_default()),
        actor: dto.actor.and_then(|a| {
            Some(Person {
                id: a.id?,
                name: a.name.unwrap_or_default(),
            })
        }),
        needs_reply: dto.needs_reply == Some(true),
        approval,
        muted: dto.muted == Some(true),
        snoozed_until: dto.snoozed_until,
        target: Target {
            kind: target_kind,
            id: target.as_ref().and_then(|t| t.id),
            key: target.as_ref().and_then(|t| t.key.clone()),
            title: target
                .as_ref()
                .and_then(|t| t.title.clone())
                .unwrap_or_default(),
            board_id: target.as_ref().and_then(|t| t.board_id),
        },
        excerpt: dto.excerpt.filter(|e| !e.is_empty()),
    })
}

/// A write whose answer carries nothing to read: a 2xx the contract cannot decode is still a 2xx.
async fn accepted<T>(
    sent: Result<crate::generated::ResponseValue<T>, crate::generated::Error<()>>,
) -> Result<(), ApiError> {
    match sent {
        Ok(_) | Err(crate::generated::Error::InvalidResponsePayload(..)) => Ok(()),
        // The contract names a 200; a 204 is as good.
        Err(crate::generated::Error::UnexpectedResponse(r)) if r.status().is_success() => Ok(()),
        Err(error) => Err(crate::error::from_generated(error).await),
    }
}

impl Api {
    /// `GET /workspaces/{id}/inbox`: the newest page of one list.
    pub async fn inbox(&self, workspace: Uuid, view: View) -> Result<Inbox, ApiError> {
        self.read(move |c| async move {
            let mut request = c
                .collaboration_notifications_get_workspace_inbox()
                .workspace_id(workspace)
                .limit(PAGE_LIMIT);
            if let Some(state) = view.state() {
                request = request.state(state);
            }
            Ok(Inbox::from_dto(settle(request.send().await).await?))
        })
        .await
    }

    /// `POST /workspaces/{id}/inbox/{id}/read` or `/unread`.
    pub async fn inbox_mark(
        &self,
        workspace: Uuid,
        entry: Uuid,
        read: bool,
    ) -> Result<(), ApiError> {
        self.read(move |c| async move {
            if read {
                accepted(
                    c.collaboration_notifications_mark_inbox_entry_read()
                        .workspace_id(workspace)
                        .notification_id(entry)
                        .send()
                        .await,
                )
                .await
            } else {
                accepted(
                    c.collaboration_notifications_mark_inbox_entry_unread()
                        .workspace_id(workspace)
                        .notification_id(entry)
                        .send()
                        .await,
                )
                .await
            }
        })
        .await
    }

    /// `POST /workspaces/{id}/inbox/{id}/done`.
    pub async fn inbox_done(&self, workspace: Uuid, entry: Uuid) -> Result<(), ApiError> {
        self.read(move |c| async move {
            accepted(
                c.collaboration_notifications_mark_inbox_entry_done()
                    .workspace_id(workspace)
                    .notification_id(entry)
                    .send()
                    .await,
            )
            .await
        })
        .await
    }

    /// `POST /workspaces/{id}/inbox/{id}/snooze`: the entry leaves the list and comes back at `until`.
    pub async fn inbox_snooze(
        &self,
        workspace: Uuid,
        entry: Uuid,
        until: DateTime<Utc>,
    ) -> Result<(), ApiError> {
        self.read(move |c| async move {
            accepted(
                c.collaboration_notifications_snooze_inbox_entry()
                    .workspace_id(workspace)
                    .notification_id(entry)
                    .body(SnoozeBody { until: Some(until) })
                    .send()
                    .await,
            )
            .await
        })
        .await
    }

    /// `POST /workspaces/{id}/inbox/read-all`.
    pub async fn inbox_read_all(&self, workspace: Uuid) -> Result<(), ApiError> {
        self.read(move |c| async move {
            accepted(
                c.collaboration_notifications_mark_workspace_inbox_read()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await
        })
        .await
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::TimeZone;

    fn at(h: u32) -> DateTime<Utc> {
        Utc.with_ymd_and_hms(2026, 12, 5, h, 0, 0)
            .single()
            .expect("time")
    }

    fn e(n: u128, hour: u32, kind: Kind, unread: bool) -> Entry {
        Entry {
            id: Uuid::from_u128(n),
            created_at: at(hour),
            unread,
            kind,
            actor: None,
            needs_reply: false,
            approval: None,
            muted: false,
            snoozed_until: None,
            target: Target {
                kind: TargetKind::Item,
                id: None,
                key: None,
                title: String::new(),
                board_id: None,
            },
            excerpt: None,
        }
    }

    fn pending(mut entry: Entry) -> Entry {
        entry.approval = Some(Approval {
            request_id: Uuid::from_u128(99),
            status: ApprovalStatus::Pending,
        });
        entry
    }

    #[test]
    fn producer_types_map_and_an_unknown_one_is_a_system_row() {
        assert_eq!(kind_of("approval.requested"), Kind::ApprovalRequested);
        assert_eq!(kind_of("chat.mention"), Kind::ChatMention);
        assert_eq!(kind_of("documents.page.commented"), Kind::FollowedComment);
        assert_eq!(kind_of("something.new"), Kind::System);
    }

    #[test]
    fn the_tabs_filter_and_count() {
        let inbox = Inbox {
            items: vec![
                pending(e(1, 9, Kind::ApprovalRequested, true)),
                e(2, 8, Kind::Mention, true),
                e(3, 7, Kind::ChatMention, false),
                e(4, 6, Kind::Assigned, true),
                // An approval that was answered is not "waiting".
                {
                    let mut done = pending(e(5, 5, Kind::ApprovalRequested, false));
                    done.approval = done.approval.map(|a| Approval {
                        status: ApprovalStatus::Approved,
                        ..a
                    });
                    done
                },
            ],
            next_cursor: None,
        };
        assert_eq!(inbox.count(Filter::All), 5);
        assert_eq!(inbox.count(Filter::Unread), 3);
        assert_eq!(inbox.count(Filter::Mention), 2);
        assert_eq!(inbox.count(Filter::Approval), 1);
        let ids: Vec<u128> = inbox
            .visible(Filter::Mention)
            .iter()
            .map(|e| e.id.as_u128())
            .collect();
        assert_eq!(ids, [2, 3]);
    }

    #[test]
    fn read_marks_removal_and_read_all_change_the_list() {
        let mut inbox = Inbox {
            items: vec![e(1, 9, Kind::Mention, true), e(2, 8, Kind::Mention, true)],
            next_cursor: None,
        };
        inbox.set_unread(Uuid::from_u128(1), false);
        assert_eq!(inbox.count(Filter::Unread), 1);
        inbox.set_unread(Uuid::from_u128(1), true);
        inbox.remove(Uuid::from_u128(2));
        assert_eq!(inbox.items.len(), 1);
        inbox.mark_all_read();
        assert_eq!(inbox.count(Filter::Unread), 0);
    }

    #[test]
    fn the_arrow_keys_move_inside_the_filtered_list_and_stop_at_its_ends() {
        let inbox = Inbox {
            items: vec![
                e(1, 9, Kind::Mention, true),
                e(2, 8, Kind::Assigned, true),
                e(3, 7, Kind::Mention, false),
            ],
            next_cursor: None,
        };
        let id = |n| Some(Uuid::from_u128(n));
        assert_eq!(inbox.neighbour(Filter::Mention, None, true), id(1));
        assert_eq!(inbox.neighbour(Filter::Mention, id(1), true), id(3));
        assert_eq!(inbox.neighbour(Filter::Mention, id(3), true), id(3));
        assert_eq!(inbox.neighbour(Filter::Mention, id(3), false), id(1));
        assert_eq!(inbox.neighbour(Filter::Approval, None, true), None);
    }
}
