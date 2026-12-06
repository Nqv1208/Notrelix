//! What the shell and Home read: the generated DTOs mapped to the small view models the screens draw, and the calls
//! that fetch them. The mapping follows the web's (`toMyWorkExtended`, `toHomeFeed`, `toInboxSummary`): a row without
//! an id is dropped, a missing text is empty, an unknown status bucket is no status.
//!
//! Every call goes through [`Api::authed_client`], so the session refreshes the access token and replays a call that
//! got a 401.
use crate::{
    Api, ApiError,
    api::settle,
    generated::{
        Client,
        types::{
            NotrelixApiContractsWorkManagementApprovalsRequestsDecideApprovalRequest as DecideBody,
            NotrelixApplicationCommonModelsCursorPageOfPageDto as PagePage,
            NotrelixApplicationCommonModelsCursorPageOfSpaceTreeNodeDto as SpaceTreePage,
            NotrelixApplicationFeaturesChatReadStateDtOsUnreadSummaryDto as ChatUnreadDto,
            NotrelixApplicationFeaturesCollaborationNotificationsDtOsInboxSummaryDto as InboxSummaryDto,
            NotrelixApplicationFeaturesWorkManagementBoardItemsQueriesGetHomeFeedHomeFeedDto as HomeFeedDto,
            NotrelixApplicationFeaturesWorkManagementBoardItemsQueriesGetMyWorkExtendedMyWorkExtendedDto as MyWorkDto,
            NotrelixApplicationFeaturesWorkManagementCommonDtOsBoardDto as BoardDto,
            NotrelixApplicationFeaturesWorkspacesDtOsWorkspaceDto as WorkspaceDto,
            NotrelixApplicationFeaturesWorkspacesNavigationQueriesGetRecentResourcesRecentResourceDto as RecentDto,
            NotrelixApplicationFeaturesWorkspacesSpacesQueriesGetSpaceOverviewSpaceOverviewDto as OverviewDto,
        },
    },
};
use chrono::{DateTime, Duration, FixedOffset, NaiveDate, Timelike, Utc};
use std::{cmp::Ordering, collections::HashMap};
use uuid::Uuid;

// ─── Work ────────────────────────────────────────────────────────────────────────────────────────────────────

/// The four status tones of a work item (the boards' `--s-todo`, `--s-doing`, `--s-rev`, `--s-done`).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Bucket {
    Todo,
    Doing,
    Review,
    Done,
}

impl Bucket {
    fn parse(name: &str) -> Option<Self> {
        Some(match name {
            "todo" => Self::Todo,
            "doing" => Self::Doing,
            "review" => Self::Review,
            "done" => Self::Done,
            _ => return None,
        })
    }
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct WorkStatus {
    /// The board's own name for the status ("Đang làm"); empty when the producer sent none.
    pub label: String,
    pub bucket: Bucket,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct WorkItem {
    pub id: Uuid,
    pub board_id: Uuid,
    /// `ERP-142`.
    pub key: Option<String>,
    pub name: String,
    pub due_at: Option<DateTime<Utc>>,
    pub status: Option<WorkStatus>,
}

/// The open items assigned to the person, soonest due first (no date last). Followed items and items waiting for
/// the person's approval are on the web's My work too; Home and the sidebar count what is the person's own.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct MyWork {
    pub open: Vec<WorkItem>,
}

impl MyWork {
    pub fn from_dto(dto: MyWorkDto) -> Self {
        let mut open: Vec<WorkItem> = dto
            .items
            .unwrap_or_default()
            .into_iter()
            .filter(|item| {
                item.relations
                    .as_ref()
                    .is_some_and(|r| r.iter().any(|r| r == "assigned"))
            })
            .filter_map(|item| {
                let status = item.status.and_then(|s| {
                    Some(WorkStatus {
                        label: s.label.unwrap_or_default(),
                        bucket: Bucket::parse(s.bucket.as_deref()?)?,
                    })
                });
                Some(WorkItem {
                    id: item.id?,
                    board_id: item.board_id?,
                    key: item.key.filter(|k| !k.is_empty()),
                    name: item.name.unwrap_or_default(),
                    due_at: item.due_at,
                    status,
                })
            })
            .collect();
        open.sort_by(|a, b| match (a.due_at, b.due_at) {
            (Some(a), Some(b)) => a.cmp(&b),
            (Some(_), None) => Ordering::Less,
            (None, Some(_)) => Ordering::Greater,
            (None, None) => Ordering::Equal,
        });
        Self { open }
    }
}

/// Where an item's due date stands against today, by the person's calendar day.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Due {
    None,
    Overdue {
        days: i64,
    },
    /// `time` is the local hour and minute, absent when the date has no time of day (midnight).
    Today {
        time: Option<(u32, u32)>,
    },
    Later,
}

/// `offset` is the person's UTC offset (from the system clock in the app, fixed in tests).
pub fn classify_due(due: Option<DateTime<Utc>>, now: DateTime<Utc>, offset: FixedOffset) -> Due {
    let Some(due) = due else { return Due::None };
    let due = due.with_timezone(&offset);
    let today: NaiveDate = now.with_timezone(&offset).date_naive();
    match due.date_naive().cmp(&today) {
        Ordering::Less => Due::Overdue {
            days: (today - due.date_naive()).num_days(),
        },
        Ordering::Equal => Due::Today {
            time: (due.hour() != 0 || due.minute() != 0).then(|| (due.hour(), due.minute())),
        },
        Ordering::Greater => Due::Later,
    }
}

/// The counts of the Home cards and the Hôm nay list: overdue items first (oldest first), then today's.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Agenda {
    pub overdue: Vec<WorkItem>,
    pub today: Vec<WorkItem>,
}

impl Agenda {
    pub fn of(work: &MyWork, now: DateTime<Utc>, offset: FixedOffset) -> Self {
        let mut agenda = Self::default();
        for item in &work.open {
            match classify_due(item.due_at, now, offset) {
                Due::Overdue { .. } => agenda.overdue.push(item.clone()),
                Due::Today { .. } => agenda.today.push(item.clone()),
                _ => {}
            }
        }
        agenda
    }

    /// The Hôm nay list: overdue first, then today.
    pub fn list(&self) -> impl Iterator<Item = &WorkItem> {
        self.overdue.iter().chain(&self.today)
    }
}

// ─── Home feed ───────────────────────────────────────────────────────────────────────────────────────────────

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ReplyKind {
    /// Someone asked the person to approve something. `Reply::id` is the approval request.
    Approval,
    Mention,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum TargetKind {
    Item,
    Doc,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Reply {
    /// The approval request for [`ReplyKind::Approval`], the notification for a mention.
    pub id: Uuid,
    pub kind: ReplyKind,
    pub actor: String,
    pub actor_id: Option<Uuid>,
    pub created_at: DateTime<Utc>,
    pub text: String,
    pub target_kind: TargetKind,
    pub target_id: Uuid,
    pub board_id: Option<Uuid>,
    pub key: Option<String>,
    pub title: Option<String>,
}

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct HomeFeed {
    pub replies: Vec<Reply>,
    pub approvals_pending: i32,
    pub mentions_unread: i32,
}

impl HomeFeed {
    pub fn from_dto(dto: HomeFeedDto) -> Self {
        let replies = dto
            .replies
            .unwrap_or_default()
            .into_iter()
            .filter_map(|r| {
                let actor = r.actor?;
                let target = r.target?;
                Some(Reply {
                    id: r.id?,
                    kind: if r.kind.as_deref() == Some("approval") {
                        ReplyKind::Approval
                    } else {
                        ReplyKind::Mention
                    },
                    actor: actor.name.unwrap_or_default(),
                    actor_id: actor.id,
                    created_at: r.created_at?,
                    text: r.text.unwrap_or_default(),
                    target_kind: if target.kind.as_deref() == Some("doc") {
                        TargetKind::Doc
                    } else {
                        TargetKind::Item
                    },
                    target_id: target.id?,
                    board_id: target.board_id,
                    key: target.key.filter(|k| !k.is_empty()),
                    title: target.title.filter(|t| !t.is_empty()),
                })
            })
            .collect();
        let summary = dto.summary.unwrap_or_default();
        Self {
            replies,
            approvals_pending: summary.approvals_pending.unwrap_or(0),
            mentions_unread: summary.mentions_unread.unwrap_or(0),
        }
    }

    /// What the optimistic update of a decision leaves behind: the reply gone and the pending count one lower.
    pub fn without_approval(&mut self, request: Uuid) {
        let before = self.replies.len();
        self.replies.retain(|r| r.id != request);
        if self.replies.len() < before {
            self.approvals_pending = (self.approvals_pending - 1).max(0);
        }
    }
}

// ─── Badges ──────────────────────────────────────────────────────────────────────────────────────────────────

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct WorkspaceUnread {
    pub workspace_id: Uuid,
    pub unread: i32,
    pub has_mention: bool,
}

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct InboxSummary {
    pub per_workspace: Vec<WorkspaceUnread>,
    pub total: i32,
}

impl InboxSummary {
    pub fn from_dto(dto: InboxSummaryDto) -> Self {
        Self {
            per_workspace: dto
                .per_workspace
                .unwrap_or_default()
                .into_iter()
                .filter_map(|w| {
                    Some(WorkspaceUnread {
                        workspace_id: w.workspace_id?,
                        unread: w.unread.unwrap_or(0),
                        has_mention: w.has_mention.unwrap_or(false),
                    })
                })
                .collect(),
            total: dto.total.unwrap_or(0),
        }
    }

    /// An optimistic read or unread mark moves the badge of one workspace and the total by `delta`.
    pub fn adjust(&mut self, workspace_id: Uuid, delta: i32) {
        if let Some(w) = self
            .per_workspace
            .iter_mut()
            .find(|w| w.workspace_id == workspace_id)
        {
            w.unread = (w.unread + delta).max(0);
        }
        self.total = (self.total + delta).max(0);
    }

    pub fn of(&self, workspace_id: Uuid) -> Option<&WorkspaceUnread> {
        self.per_workspace
            .iter()
            .find(|w| w.workspace_id == workspace_id)
    }
}

/// Unread chat messages of a workspace.
pub fn chat_unread_total(dto: ChatUnreadDto) -> i32 {
    dto.total_unread.unwrap_or(0)
}

// ─── Workspaces, Spaces, boards, Docs ────────────────────────────────────────────────────────────────────────

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct WorkspaceRow {
    pub id: Uuid,
    pub name: String,
}

/// The person's workspaces, archived ones left out, in natural name order ("2" before "10").
pub fn workspace_rows(dtos: Vec<WorkspaceDto>) -> Vec<WorkspaceRow> {
    let mut rows: Vec<WorkspaceRow> = dtos
        .into_iter()
        .filter(|w| w.is_archived != Some(true))
        .filter_map(|w| {
            Some(WorkspaceRow {
                id: w.id?,
                name: w.name.unwrap_or_default(),
            })
        })
        .collect();
    rows.sort_by(|a, b| natural_cmp(&a.name, &b.name));
    rows
}

/// Compares names ignoring case, with runs of digits compared as numbers.
pub fn natural_cmp(a: &str, b: &str) -> Ordering {
    fn chunks(s: &str) -> Vec<(bool, String)> {
        let mut out: Vec<(bool, String)> = Vec::new();
        for c in s.chars() {
            let digit = c.is_ascii_digit();
            match out.last_mut() {
                Some((d, run)) if *d == digit => run.extend(c.to_lowercase()),
                _ => out.push((digit, c.to_lowercase().collect())),
            }
        }
        out
    }
    let (a, b) = (chunks(a), chunks(b));
    for ((a_digit, a), (b_digit, b)) in a.iter().zip(&b) {
        let order = if *a_digit && *b_digit {
            let (a, b) = (a.trim_start_matches('0'), b.trim_start_matches('0'));
            a.len().cmp(&b.len()).then_with(|| a.cmp(b))
        } else {
            a.cmp(b)
        };
        if order != Ordering::Equal {
            return order;
        }
    }
    a.len().cmp(&b.len())
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Space {
    pub id: Uuid,
    pub parent: Option<Uuid>,
    pub name: String,
    /// Producer order key; spaces sort by it, then by name.
    pub position: String,
}

pub fn spaces(page: SpaceTreePage) -> Vec<Space> {
    let mut spaces: Vec<Space> = page
        .items
        .unwrap_or_default()
        .into_iter()
        .filter(|s| s.is_archived != Some(true))
        .filter_map(|s| {
            Some(Space {
                id: s.id?,
                parent: s.parent_space_id,
                name: s.name.unwrap_or_default(),
                position: s.position.unwrap_or_default(),
            })
        })
        .collect();
    spaces.sort_by(|a, b| {
        a.position
            .cmp(&b.position)
            .then_with(|| natural_cmp(&a.name, &b.name))
    });
    spaces
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Board {
    pub id: Uuid,
    pub title: String,
    pub space_id: Option<Uuid>,
    /// The name of the Space the board sits in, as the producer states it.
    pub space_name: Option<String>,
}

pub fn boards(dtos: Vec<BoardDto>) -> Vec<Board> {
    dtos.into_iter()
        .filter(|b| b.is_archived != Some(true))
        .filter_map(|b| {
            Some(Board {
                id: b.id?,
                title: b.title.unwrap_or_default(),
                space_id: b.space_id,
                space_name: b.department_name.filter(|n| !n.is_empty()),
            })
        })
        .collect()
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Doc {
    pub id: Uuid,
    pub title: String,
    pub space_id: Option<Uuid>,
    /// `None` for a Doc at the root of its Space.
    pub parent: Option<Uuid>,
}

/// The first page of the Docs the person can read.
pub fn docs(page: PagePage) -> Vec<Doc> {
    page.items
        .unwrap_or_default()
        .into_iter()
        .filter_map(|p| {
            Some(Doc {
                id: p.id?,
                title: p.title.unwrap_or_default(),
                space_id: p.space_id,
                parent: p.parent_id,
            })
        })
        .collect()
}

/// Boards the person opened lately, newest first.
pub fn recent_boards(dtos: Vec<RecentDto>) -> Vec<Uuid> {
    let mut rows: Vec<(DateTime<Utc>, Uuid)> = dtos
        .into_iter()
        // The backend names the kind `work-management.board` (the web's `NAVIGATION_RESOURCE_KIND.board`).
        .filter(|r| {
            r.kind
                .as_deref()
                .is_some_and(|k| k.eq_ignore_ascii_case("work-management.board"))
        })
        .filter_map(|r| Some((r.last_opened_at?, r.resource_id?)))
        .collect();
    rows.sort_by_key(|row| std::cmp::Reverse(row.0));
    rows.into_iter().map(|(_, id)| id).collect()
}

/// Items done and in total, per board of one Space.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct SpaceProgress {
    pub boards: HashMap<Uuid, Progress>,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Progress {
    pub done: i32,
    pub total: i32,
}

impl SpaceProgress {
    pub fn from_dto(dto: OverviewDto) -> Self {
        Self {
            boards: dto
                .boards
                .unwrap_or_default()
                .into_iter()
                .filter_map(|b| {
                    let progress = b.progress?;
                    Some((
                        b.id?,
                        Progress {
                            done: progress.done.unwrap_or(0),
                            total: progress.total.unwrap_or(0),
                        },
                    ))
                })
                .collect(),
        }
    }
}

// ─── Time ────────────────────────────────────────────────────────────────────────────────────────────────────

/// How long ago, in the units the Home feed words it: seconds under a minute, then minutes, hours and days.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Ago {
    JustNow,
    Minutes(i64),
    Hours(i64),
    Days(i64),
}

pub fn ago(at: DateTime<Utc>, now: DateTime<Utc>) -> Ago {
    let span = (now - at).max(Duration::zero());
    match span.num_minutes() {
        0 => Ago::JustNow,
        m if m < 60 => Ago::Minutes(m),
        m if m < 60 * 24 => Ago::Hours(m / 60),
        m => Ago::Days(m / (60 * 24)),
    }
}

// ─── Calls ───────────────────────────────────────────────────────────────────────────────────────────────────

/// A decision on an approval request.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Decision {
    Approve,
    /// "Yêu cầu sửa".
    Reject,
}

impl Api {
    /// Runs `call` with the generated client once an access token is held.
    pub(crate) async fn read<T, F, Fut>(&self, call: F) -> Result<T, ApiError>
    where
        T: Send + 'static,
        F: FnOnce(Client) -> Fut + Send + 'static,
        Fut: std::future::Future<Output = Result<T, ApiError>> + Send + 'static,
    {
        let client = self.authed_client().await?;
        self.run(call(client)).await
    }

    /// `GET /workspaces`.
    pub async fn workspaces(&self) -> Result<Vec<WorkspaceRow>, ApiError> {
        self.read(|c| async move {
            let rows = settle(c.workspaces_workspaces_list_user_workspaces().send().await).await?;
            Ok(workspace_rows(rows))
        })
        .await
    }

    /// `GET /inbox/summary`.
    pub async fn inbox_summary(&self) -> Result<InboxSummary, ApiError> {
        self.read(|c| async move {
            let dto = settle(
                c.collaboration_notifications_get_inbox_summary()
                    .send()
                    .await,
            )
            .await?;
            Ok(InboxSummary::from_dto(dto))
        })
        .await
    }

    /// `GET /workspaces/{id}/chat/me/unread`: the unread chat messages.
    pub async fn chat_unread(&self, workspace: Uuid) -> Result<i32, ApiError> {
        self.read(move |c| async move {
            let dto = settle(
                c.chat_read_state_unread()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await?;
            Ok(chat_unread_total(dto))
        })
        .await
    }

    /// `GET /workspaces/{id}/my-work/extended`.
    pub async fn my_work(&self, workspace: Uuid) -> Result<MyWork, ApiError> {
        self.read(move |c| async move {
            let dto = settle(
                c.work_management_board_items_get_my_work_extended()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await?;
            Ok(MyWork::from_dto(dto))
        })
        .await
    }

    /// `GET /workspaces/{id}/home/feed`.
    pub async fn home_feed(&self, workspace: Uuid) -> Result<HomeFeed, ApiError> {
        self.read(move |c| async move {
            let dto = settle(
                c.work_management_board_items_get_home_feed()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await?;
            Ok(HomeFeed::from_dto(dto))
        })
        .await
    }

    /// `GET /workspaces/{id}/spaces/tree`: the first page, which holds every Space of a workspace in practice.
    pub async fn space_tree(&self, workspace: Uuid) -> Result<Vec<Space>, ApiError> {
        self.read(move |c| async move {
            let page = settle(
                c.workspaces_spaces_get_space_tree()
                    .workspace_id(workspace)
                    .limit(200)
                    .send()
                    .await,
            )
            .await?;
            Ok(spaces(page))
        })
        .await
    }

    /// `GET /workspaces/{id}/boards`.
    pub async fn boards(&self, workspace: Uuid) -> Result<Vec<Board>, ApiError> {
        self.read(move |c| async move {
            let rows = settle(
                c.work_management_boards_list_workspace_boards()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await?;
            Ok(boards(rows))
        })
        .await
    }

    /// `GET /workspaces/{id}/pages`: the first page of Docs.
    pub async fn docs(&self, workspace: Uuid) -> Result<Vec<Doc>, ApiError> {
        self.read(move |c| async move {
            let page = settle(
                c.documents_pages_list_workspace_pages()
                    .workspace_id(workspace)
                    .limit(200)
                    .send()
                    .await,
            )
            .await?;
            Ok(docs(page))
        })
        .await
    }

    /// `GET /workspaces/{id}/recents`: the Boards opened lately, newest first.
    pub async fn recent_boards(&self, workspace: Uuid) -> Result<Vec<Uuid>, ApiError> {
        self.read(move |c| async move {
            let rows = settle(
                c.workspaces_navigation_list_recents()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await?;
            Ok(recent_boards(rows))
        })
        .await
    }

    /// `GET /workspaces/{id}/spaces/{space}/overview`: board progress of one Space.
    pub async fn space_progress(
        &self,
        workspace: Uuid,
        space: Uuid,
    ) -> Result<SpaceProgress, ApiError> {
        self.read(move |c| async move {
            let dto = settle(
                c.workspaces_spaces_get_space_overview()
                    .workspace_id(workspace)
                    .space_id(space)
                    .send()
                    .await,
            )
            .await?;
            Ok(SpaceProgress::from_dto(dto))
        })
        .await
    }

    /// `POST /workspaces/{id}/approvals/{request}/decision`. One idempotency key per attempt: a retry of the same
    /// attempt is answered with the stored result, a new attempt is a new decision.
    pub async fn decide_approval(
        &self,
        workspace: Uuid,
        request: Uuid,
        decision: Decision,
    ) -> Result<(), ApiError> {
        let key = Uuid::new_v4().to_string();
        self.read(move |c| async move {
            let sent = c
                .work_management_approvals_decide()
                .workspace_id(workspace)
                .request_id(request)
                .idempotency_key(key)
                .body(DecideBody {
                    decision: Some(
                        match decision {
                            Decision::Approve => "approve",
                            Decision::Reject => "reject",
                        }
                        .to_owned(),
                    ),
                    comment: None,
                })
                .send()
                .await;
            match sent {
                // The decision has no answer worth reading: a 2xx the contract cannot decode is still a 2xx.
                Ok(_) | Err(crate::generated::Error::InvalidResponsePayload(..)) => Ok(()),
                Err(error) => Err(crate::error::from_generated(error).await),
            }
        })
        .await
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::{Value, json};

    const WS: &str = "7d3b2f0e-0c1a-4a6e-8f0d-1f6f5d0f3b11";

    fn id(n: u128) -> String {
        Uuid::from_u128(n).to_string()
    }

    fn at(s: &str) -> DateTime<Utc> {
        s.parse().expect("a timestamp")
    }

    /// Vietnam, the offset of the boards' people.
    fn vn() -> FixedOffset {
        FixedOffset::east_opt(7 * 3600).expect("offset")
    }

    fn item(n: u128, relations: Value, due: Value, status: Value) -> Value {
        json!({
            "id": id(n), "boardId": id(900 + n), "groupId": id(800 + n), "key": format!("ERP-{n}"),
            "name": format!("Việc {n}"), "dueAt": due, "version": 1,
            "status": status, "relations": relations
        })
    }

    fn without(mut value: Value, field: &str) -> Value {
        value.as_object_mut().expect("an object").remove(field);
        value
    }

    fn doing() -> Value {
        json!({ "optionId": id(1), "label": "Đang làm", "bucket": "doing" })
    }

    #[test]
    fn my_work_keeps_the_open_items_assigned_to_the_person_soonest_due_first() {
        let dto: MyWorkDto = serde_json::from_value(json!({
            "items": [
                item(1, json!(["assigned"]), json!("2026-12-10T10:00:00Z"), doing()),
                item(2, json!(["following"]), json!("2026-12-01T10:00:00Z"), doing()),
                item(3, json!(["assigned", "approver"]), json!("2026-12-05T10:00:00Z"), doing()),
                item(4, json!(["assigned"]), Value::Null, json!({ "label": "Cần làm", "bucket": "todo" })),
                // A status bucket the desktop does not know is no status; an item without an id is not an item.
                item(5, json!(["assigned"]), json!("2026-12-07T10:00:00Z"), json!({ "label": "Lạ", "bucket": "frozen" })),
                without(item(6, json!(["assigned"]), Value::Null, Value::Null), "id"),
            ],
            "done": [item(7, json!(["assigned"]), Value::Null, Value::Null)],
            "waiting": [], "departments": {}
        }))
        .expect("dto");

        let work = MyWork::from_dto(dto);
        let names: Vec<&str> = work.open.iter().map(|i| i.name.as_str()).collect();
        assert_eq!(names, ["Việc 3", "Việc 5", "Việc 1", "Việc 4"]);
        assert_eq!(work.open[1].status, None);
        assert_eq!(
            work.open[0].status,
            Some(WorkStatus {
                label: "Đang làm".into(),
                bucket: Bucket::Doing
            })
        );
        assert_eq!(work.open[0].key.as_deref(), Some("ERP-3"));
    }

    #[test]
    fn due_dates_are_judged_by_the_persons_calendar_day() {
        // 2026-12-05 23:30 UTC is already 06:30 on the 6th in Vietnam.
        let now = at("2026-12-05T23:30:00Z");
        let day = |s: &str| classify_due(Some(at(s)), now, vn());
        assert_eq!(classify_due(None, now, vn()), Due::None);
        assert_eq!(
            day("2026-12-05T10:00:00Z"),
            Due::Overdue { days: 1 },
            "17:00 on the 5th, a day ago"
        );
        assert_eq!(
            day("2026-12-06T10:00:00Z"),
            Due::Today {
                time: Some((17, 0))
            }
        );
        assert_eq!(
            day("2026-12-05T17:00:00Z"),
            Due::Today { time: None },
            "midnight has no time of day"
        );
        assert_eq!(day("2026-12-09T10:00:00Z"), Due::Later);
        assert_eq!(day("2026-12-03T10:00:00Z"), Due::Overdue { days: 3 });
    }

    #[test]
    fn the_agenda_lists_overdue_before_today_and_leaves_the_rest_out() {
        let now = at("2026-12-05T03:00:00Z");
        let dto: MyWorkDto = serde_json::from_value(json!({
            "items": [
                item(1, json!(["assigned"]), json!("2026-12-05T08:00:00Z"), doing()),
                item(2, json!(["assigned"]), json!("2026-12-02T08:00:00Z"), doing()),
                item(3, json!(["assigned"]), json!("2026-12-09T08:00:00Z"), doing()),
                item(4, json!(["assigned"]), json!("2026-12-04T08:00:00Z"), doing()),
            ]
        }))
        .expect("dto");
        let agenda = Agenda::of(&MyWork::from_dto(dto), now, vn());
        assert_eq!(agenda.overdue.len(), 2);
        assert_eq!(agenda.today.len(), 1);
        let listed: Vec<&str> = agenda.list().map(|i| i.name.as_str()).collect();
        assert_eq!(listed, ["Việc 2", "Việc 4", "Việc 1"]);
    }

    fn reply(n: u128, kind: &str, target_kind: &str) -> Value {
        json!({
            "id": id(n), "kind": kind, "actor": { "id": id(50 + n), "name": "Trần Minh Quân" },
            "createdAt": "2026-12-05T08:00:00Z", "text": "",
            "target": { "kind": target_kind, "id": id(70 + n), "boardId": id(90), "key": "ERP-138", "title": "Thiết lập SSO" }
        })
    }

    #[test]
    fn the_home_feed_maps_replies_and_counts_and_drops_what_is_incomplete() {
        let broken = without(reply(3, "mention", "item"), "actor");
        let dto: HomeFeedDto = serde_json::from_value(json!({
            "replies": [reply(1, "approval", "item"), reply(2, "mention", "doc"), broken],
            "events": [], "summary": { "approvalsPending": 2, "mentionsUnread": 1 }
        }))
        .expect("dto");
        let feed = HomeFeed::from_dto(dto);
        assert_eq!(feed.replies.len(), 2);
        assert_eq!(feed.replies[0].kind, ReplyKind::Approval);
        assert_eq!(
            feed.replies[0].id,
            Uuid::from_u128(1),
            "an approval reply is its request"
        );
        assert_eq!(feed.replies[0].key.as_deref(), Some("ERP-138"));
        assert_eq!(feed.replies[1].target_kind, TargetKind::Doc);
        assert_eq!((feed.approvals_pending, feed.mentions_unread), (2, 1));
    }

    #[test]
    fn an_empty_feed_is_empty() {
        let feed = HomeFeed::from_dto(serde_json::from_value(json!({})).expect("dto"));
        assert_eq!(feed, HomeFeed::default());
    }

    #[test]
    fn deciding_removes_the_reply_and_lowers_the_pending_count_once() {
        let dto: HomeFeedDto = serde_json::from_value(json!({
            "replies": [reply(1, "approval", "item"), reply(2, "approval", "item")],
            "summary": { "approvalsPending": 2, "mentionsUnread": 0 }
        }))
        .expect("dto");
        let mut feed = HomeFeed::from_dto(dto);
        feed.without_approval(Uuid::from_u128(1));
        feed.without_approval(Uuid::from_u128(1));
        assert_eq!(feed.replies.len(), 1);
        assert_eq!(feed.approvals_pending, 1);
        feed.without_approval(Uuid::from_u128(9));
        assert_eq!(
            feed.approvals_pending, 1,
            "an unknown request changes nothing"
        );
    }

    #[test]
    fn the_inbox_summary_maps_per_workspace_unread_and_mentions() {
        let dto: InboxSummaryDto = serde_json::from_value(json!({
            "perWorkspace": [
                { "workspaceId": WS, "unread": 8, "hasMention": true },
                { "unread": 3 }
            ],
            "total": 11
        }))
        .expect("dto");
        let summary = InboxSummary::from_dto(dto);
        assert_eq!(summary.total, 11);
        assert_eq!(summary.per_workspace.len(), 1);
        let mine = summary.of(WS.parse().expect("uuid")).expect("a row");
        assert_eq!((mine.unread, mine.has_mention), (8, true));
        assert!(summary.of(Uuid::from_u128(5)).is_none());
    }

    #[test]
    fn an_optimistic_read_moves_one_workspace_and_the_total_and_never_below_zero() {
        let dto: InboxSummaryDto = serde_json::from_value(json!({
            "perWorkspace": [{ "workspaceId": WS, "unread": 1 }], "total": 1
        }))
        .expect("dto");
        let mut summary = InboxSummary::from_dto(dto);
        let ws: Uuid = WS.parse().expect("uuid");
        summary.adjust(ws, 2);
        assert_eq!(
            (summary.of(ws).map(|w| w.unread), summary.total),
            (Some(3), 3)
        );
        summary.adjust(ws, -5);
        assert_eq!(
            (summary.of(ws).map(|w| w.unread), summary.total),
            (Some(0), 0)
        );
        // A workspace the summary does not list still moves the total, which is what the rail shows.
        summary.adjust(Uuid::from_u128(5), 1);
        assert_eq!(summary.total, 1);
    }

    #[test]
    fn workspaces_leave_out_archived_ones_and_sort_naturally() {
        let rows: Vec<WorkspaceDto> = serde_json::from_value(json!([
            { "id": id(1), "name": "Workspace 10" },
            { "id": id(2), "name": "workspace 2" },
            { "id": id(3), "name": "Cũ", "isArchived": true },
            { "id": id(4), "name": "Minh An Group" },
            { "name": "no id" }
        ]))
        .expect("dto");
        let names: Vec<String> = workspace_rows(rows).into_iter().map(|w| w.name).collect();
        assert_eq!(names, ["Minh An Group", "workspace 2", "Workspace 10"]);
    }

    #[test]
    fn spaces_sort_by_position_and_leave_out_archived_ones() {
        let page: SpaceTreePage = serde_json::from_value(json!({
            "items": [
                { "id": id(1), "name": "Kế toán", "position": "b" },
                { "id": id(2), "name": "Công nghệ", "position": "a" },
                { "id": id(3), "name": "Nhân sự", "position": "c", "isArchived": true },
                { "id": id(4), "name": "Backend", "position": "a1", "parentSpaceId": id(2) }
            ],
            "hasNextPage": false
        }))
        .expect("dto");
        let all = spaces(page);
        let names: Vec<&str> = all.iter().map(|s| s.name.as_str()).collect();
        assert_eq!(names, ["Công nghệ", "Backend", "Kế toán"]);
        assert_eq!(all[1].parent, Some(Uuid::from_u128(2)));
    }

    #[test]
    fn boards_docs_and_recents_map_and_filter() {
        let rows: Vec<BoardDto> = serde_json::from_value(json!([
            { "id": id(1), "title": "Triển khai ERP Q4", "spaceId": id(10), "departmentName": "Công nghệ" },
            { "id": id(2), "title": "Cũ", "isArchived": true }
        ]))
        .expect("dto");
        let b = boards(rows);
        assert_eq!(b.len(), 1);
        assert_eq!(b[0].space_name.as_deref(), Some("Công nghệ"));

        let page: PagePage = serde_json::from_value(json!({
            "items": [{ "id": id(5), "title": "Tài liệu kỹ thuật", "spaceId": id(10) }, { "id": id(6), "title": "Con", "parentId": id(5) }]
        }))
        .expect("dto");
        let d = docs(page);
        assert_eq!(d[0].parent, None);
        assert_eq!(d[1].parent, Some(Uuid::from_u128(5)));

        let recents: Vec<RecentDto> = serde_json::from_value(json!([
            { "kind": "work-management.board", "resourceId": id(1), "lastOpenedAt": "2026-12-01T00:00:00Z" },
            { "kind": "documents.page", "resourceId": id(5), "lastOpenedAt": "2026-12-04T00:00:00Z" },
            { "kind": "Work-Management.Board", "resourceId": id(2), "lastOpenedAt": "2026-12-03T00:00:00Z" }
        ]))
        .expect("dto");
        assert_eq!(
            recent_boards(recents),
            [Uuid::from_u128(2), Uuid::from_u128(1)]
        );
    }

    #[test]
    fn space_progress_reads_done_over_total_per_board() {
        let dto: OverviewDto = serde_json::from_value(json!({
            "boards": [
                { "id": id(1), "name": "ERP", "progress": { "done": 5, "total": 16 } },
                { "id": id(2), "name": "Không có tiến độ" }
            ]
        }))
        .expect("dto");
        let p = SpaceProgress::from_dto(dto);
        assert_eq!(p.boards.len(), 1);
        assert_eq!(
            p.boards[&Uuid::from_u128(1)],
            Progress { done: 5, total: 16 }
        );
    }

    #[test]
    fn ago_picks_the_largest_whole_unit_and_never_goes_negative() {
        let now = at("2026-12-05T12:00:00Z");
        assert_eq!(ago(at("2026-12-05T11:59:40Z"), now), Ago::JustNow);
        assert_eq!(ago(at("2026-12-05T11:48:00Z"), now), Ago::Minutes(12));
        assert_eq!(ago(at("2026-12-05T10:50:00Z"), now), Ago::Hours(1));
        assert_eq!(ago(at("2026-12-02T12:00:00Z"), now), Ago::Days(3));
        assert_eq!(
            ago(at("2026-12-06T12:00:00Z"), now),
            Ago::JustNow,
            "a clock a bit behind the server"
        );
    }

    #[test]
    fn natural_order_compares_digit_runs_as_numbers() {
        assert_eq!(natural_cmp("a2", "a10"), Ordering::Less);
        assert_eq!(natural_cmp("A", "a"), Ordering::Equal);
        assert_eq!(natural_cmp("a02", "a2"), Ordering::Equal);
        assert_eq!(natural_cmp("b", "a10"), Ordering::Greater);
    }
}
