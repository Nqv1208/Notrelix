//! What the Command Palette and Quick-Add read and write: the search (`GET /workspaces/{id}/command-search`), the
//! workspace's people, a board's schema and people, and the creation of an item. The mapping follows the web's
//! (`toCommandSearch`): a row without an id is dropped, a missing text is empty, an unknown status category is no
//! status.
use crate::{
    Api, ApiError,
    api::settle,
    generated::types::{
        NotrelixApiContractsWorkManagementBoardItemsRequestsAssignBoardItemMemberRequest as AssignBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsCreateBoardItemRequest as CreateBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsUpdateBoardItemStatusRequest as StatusBody,
        NotrelixApplicationCommonModelsCursorPageOfWorkspaceMemberDto as MembersPage,
        NotrelixApplicationFeaturesWorkManagementCommonDtOsBoardPersonDto as PersonDto,
        NotrelixApplicationFeaturesWorkManagementCommonDtOsFullBoardDto as FullBoardDto,
        NotrelixApplicationFeaturesWorkspacesSearchQueriesCommandSearchCommandSearchDto as SearchDto,
    },
    home::{Bucket, WorkStatus},
};
use chrono::{DateTime, Utc};
use uuid::Uuid;

/// The search answers empty below this many characters, the server's own rule.
pub const MIN_SEARCH_CHARS: usize = 2;

/// An item the search found.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct WorkHit {
    pub id: Uuid,
    pub key: Option<String>,
    pub title: String,
    pub board_id: Uuid,
    pub board_name: String,
    pub status: Option<WorkStatus>,
    pub due_at: Option<DateTime<Utc>>,
    /// The sub-item that matched, when the item itself did not.
    pub child_note: Option<String>,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct DocHit {
    pub id: Uuid,
    pub title: String,
    pub space_id: Option<Uuid>,
    /// The ancestor pages, outermost first.
    pub location: Option<String>,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct BoardHit {
    pub id: Uuid,
    pub name: String,
    pub space_id: Option<Uuid>,
}

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct SearchResults {
    pub work: Vec<WorkHit>,
    pub docs: Vec<DocHit>,
    pub boards: Vec<BoardHit>,
}

/// The status bucket of a producer category (`in_progress` is the web's "doing").
pub fn bucket_of(category: &str) -> Option<Bucket> {
    Some(match category {
        "todo" => Bucket::Todo,
        "in_progress" => Bucket::Doing,
        "review" => Bucket::Review,
        "done" => Bucket::Done,
        _ => return None,
    })
}

impl SearchResults {
    pub fn from_dto(dto: SearchDto) -> Self {
        Self {
            work: dto
                .work
                .unwrap_or_default()
                .into_iter()
                .filter_map(|row| {
                    let child_note = row
                        .match_
                        .and_then(|m| (m.kind.as_deref() == Some("child")).then_some(m.snippet))
                        .flatten()
                        .filter(|s| !s.is_empty());
                    let status = row.status_name.and_then(|label| {
                        Some(WorkStatus {
                            label,
                            bucket: bucket_of(row.status_category.as_deref()?)?,
                        })
                    });
                    Some(WorkHit {
                        id: row.id?,
                        key: row.key.filter(|k| !k.is_empty()),
                        title: row.title.unwrap_or_default(),
                        board_id: row.board_id?,
                        board_name: row.board_name.unwrap_or_default(),
                        status,
                        due_at: row.due_at,
                        child_note,
                    })
                })
                .collect(),
            docs: dto
                .docs
                .unwrap_or_default()
                .into_iter()
                .filter_map(|row| {
                    Some(DocHit {
                        id: row.id?,
                        title: row.title.unwrap_or_default(),
                        space_id: row.space_id,
                        location: row.location.filter(|l| !l.is_empty()),
                    })
                })
                .collect(),
            boards: dto
                .boards
                .unwrap_or_default()
                .into_iter()
                .filter_map(|row| {
                    Some(BoardHit {
                        id: row.id?,
                        name: row.name.unwrap_or_default(),
                        space_id: row.space_id,
                    })
                })
                .collect(),
        }
    }
}

/// A person of the workspace (the "Người" chip).
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Member {
    pub id: Uuid,
    pub name: String,
    pub job_title: Option<String>,
}

pub fn members(page: MembersPage) -> Vec<Member> {
    page.items
        .unwrap_or_default()
        .into_iter()
        .filter(|m| m.status.as_deref().is_none_or(|s| s == "Active"))
        .filter_map(|m| {
            Some(Member {
                id: m.user_id?,
                name: m.name.filter(|n| !n.is_empty())?,
                job_title: m.job_title.filter(|j| !j.is_empty()),
            })
        })
        .collect()
}

// ─── Quick-Add ──────────────────────────────────────────────────────────────────────────────────────────────

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct StatusOption {
    pub id: Uuid,
    pub name: String,
    pub bucket: Bucket,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct GroupRef {
    pub id: Uuid,
    pub title: String,
}

/// What Quick-Add needs of a board: the lists a new item may join, the statuses it may start in, and who may be in
/// charge.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct BoardForm {
    pub groups: Vec<GroupRef>,
    pub statuses: Vec<StatusOption>,
    pub people: Vec<Member>,
}

impl BoardForm {
    pub fn from_dtos(board: FullBoardDto, people: Vec<PersonDto>) -> Self {
        let groups = board
            .lists
            .unwrap_or_default()
            .into_iter()
            .filter(|g| g.is_archived != Some(true))
            .filter_map(|g| {
                Some(GroupRef {
                    id: g.id?,
                    title: g.title.unwrap_or_default(),
                })
            })
            .collect();
        let statuses = board
            .columns
            .unwrap_or_default()
            .into_iter()
            .filter(|c| {
                c.is_deleted != Some(true)
                    && c.field_type
                        .as_deref()
                        .is_some_and(|t| t.eq_ignore_ascii_case("status"))
            })
            .flat_map(|c| c.options.unwrap_or_default())
            .filter_map(|o| {
                Some(StatusOption {
                    id: o.id?,
                    name: o.name.filter(|n| !n.is_empty())?,
                    bucket: bucket_of(o.category.as_deref()?)?,
                })
            })
            .collect();
        let people = people
            .into_iter()
            .filter_map(|p| {
                Some(Member {
                    id: p.user_id?,
                    name: p.name.filter(|n| !n.is_empty())?,
                    job_title: None,
                })
            })
            .collect();
        Self {
            groups,
            statuses,
            people,
        }
    }

    /// The list a new item joins: the one named like its status when the board has one, else the board's first.
    pub fn group_for(&self, status: Option<&StatusOption>) -> Option<Uuid> {
        status
            .and_then(|s| {
                self.groups
                    .iter()
                    .find(|g| g.title.trim().eq_ignore_ascii_case(s.name.trim()))
            })
            .or(self.groups.first())
            .map(|g| g.id)
    }
}

/// An item to create.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct NewItem {
    pub board: Uuid,
    pub group: Uuid,
    pub title: String,
    pub description: Option<String>,
    pub due: Option<DateTime<Utc>>,
    pub status: Option<Uuid>,
    pub assignee: Option<Uuid>,
}

impl Api {
    /// `GET /workspaces/{id}/command-search?q=`. Text shorter than [`MIN_SEARCH_CHARS`] is not asked.
    pub async fn command_search(
        &self,
        workspace: Uuid,
        text: String,
    ) -> Result<SearchResults, ApiError> {
        if text.trim().chars().count() < MIN_SEARCH_CHARS {
            return Ok(SearchResults::default());
        }
        self.read(move |c| async move {
            let dto = settle(
                c.workspaces_search_command_search()
                    .workspace_id(workspace)
                    .q(text.trim().to_owned())
                    .send()
                    .await,
            )
            .await?;
            Ok(SearchResults::from_dto(dto))
        })
        .await
    }

    /// `GET /workspaces/{id}/members`: the first page, which holds every member of a workspace in practice.
    pub async fn members(&self, workspace: Uuid) -> Result<Vec<Member>, ApiError> {
        self.read(move |c| async move {
            let page = settle(
                c.workspaces_members_list_members()
                    .workspace_id(workspace)
                    .limit(200)
                    .send()
                    .await,
            )
            .await?;
            Ok(members(page))
        })
        .await
    }

    /// `GET /boards/{id}/full?pageSize=1` and `GET /boards/{id}/people`: the choices of a new item on that board.
    pub async fn board_form(&self, board: Uuid) -> Result<BoardForm, ApiError> {
        self.read(move |c| async move {
            let full = settle(
                c.work_management_boards_get_overview()
                    .board_id(board)
                    .page_size(1)
                    .send()
                    .await,
            )
            .await?;
            let people = settle(
                c.work_management_boards_get_people()
                    .board_id(board)
                    .send()
                    .await,
            )
            .await?;
            Ok(BoardForm::from_dtos(full, people))
        })
        .await
    }

    /// Creates the item (`POST /boards/{id}/items`), then sets its status and person in charge when they differ from
    /// what a new item gets. One idempotency key per attempt and write: a retry replays the stored answer. Returns the
    /// new item's id; a failure after the item exists is reported as [`CreateFailure::Partial`].
    pub async fn create_item(&self, item: NewItem) -> Result<Uuid, CreateFailure> {
        let attempt = Uuid::new_v4();
        let key = move |step: &str| format!("quick-add-{attempt}-{step}");
        let created = self
            .read({
                let item = item.clone();
                let key = key("create");
                move |c| async move {
                    let slim = settle(
                        c.work_management_board_items_create()
                            .board_id(item.board)
                            .idempotency_key(key)
                            .body(CreateBody {
                                group_id: Some(item.group),
                                title: Some(item.title),
                                description_md: item.description,
                                due_date: item.due,
                                previous_sibling_id: None,
                                next_sibling_id: None,
                                start_date: None,
                            })
                            .send()
                            .await,
                    )
                    .await?;
                    let id = slim
                        .id
                        .ok_or_else(|| ApiError::unexpected("the new item has no id"))?;
                    Ok((id, slim.version))
                }
            })
            .await
            .map_err(CreateFailure::Failed)?;
        let (id, mut version) = created;
        if let Some(status) = item.status {
            version = self
                .read({
                    let key = key("status");
                    move |c| async move {
                        let v = settle(
                            c.work_management_board_items_update_status()
                                .item_id(id)
                                .idempotency_key(key)
                                .body(StatusBody {
                                    status: Some(status.to_string()),
                                    expected_version: version,
                                })
                                .send()
                                .await,
                        )
                        .await?;
                        Ok(v.version.or(version))
                    }
                })
                .await
                .map_err(|e| CreateFailure::Partial(id, e))?;
        }
        if let Some(user) = item.assignee {
            self.read({
                let key = key("assign");
                move |c| async move {
                    settle(
                        c.work_management_board_items_assign_member()
                            .item_id(id)
                            .idempotency_key(key)
                            .body(AssignBody {
                                user_id: Some(user),
                                expected_version: version,
                            })
                            .send()
                            .await,
                    )
                    .await
                    .map(|_| ())
                }
            })
            .await
            .map_err(|e| CreateFailure::Partial(id, e))?;
        }
        Ok(id)
    }
}

/// Why a creation did not finish.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum CreateFailure {
    /// No item was created.
    Failed(ApiError),
    /// The item exists (its id), but its status or person in charge was not set.
    Partial(Uuid, ApiError),
}
