//! A board and its items: what the Kanban view and the item popup read and write. The mapping follows the web's
//! (`mapFullBoardDto`, `groupCardsByStatus`): the lanes are the options of the Status field in their order, a lane
//! holds the board's cards of that status in the order of their groups and positions, child items are no lane's
//! cards, and a row without an id is dropped.
//!
//! A drop is planned the way the web plans it (`getKanbanDrop`): the server orders a *group*, not a lane, so the new
//! place is named by the neighbours the card gets among the cards of its own group, and the move carries the
//! lane's value only when the card changed lane.
use crate::{
    Api, ApiError,
    api::settle,
    generated::types::{
        NotrelixApiContractsCollaborationCommentsRequestsCreateCommentRequest as CommentBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsAssignBoardItemMemberRequest as AssignBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsCompleteBoardItemRequest as CompleteBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsMoveBoardItemRequest as MoveBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsSetBoardItemDueDateRequest as DueBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsUpdateBoardItemRequest as UpdateBody,
        NotrelixApiContractsWorkManagementBoardItemsRequestsUpdateBoardItemStatusRequest as StatusBody,
        NotrelixApplicationCommonModelsCursorPageOfCommentDto as CommentsPage,
        NotrelixApplicationFeaturesWorkManagementCommonDtOsBoardItemDto as ItemDto,
        NotrelixApplicationFeaturesWorkManagementCommonDtOsBoardItemSummaryDto as SummaryDto,
        NotrelixApplicationFeaturesWorkManagementCommonDtOsFullBoardDto as FullBoardDto,
    },
    home::Bucket,
    search::bucket_of,
};
use chrono::{DateTime, Utc};
use std::{cmp::Ordering, collections::HashMap};
use uuid::Uuid;

/// A person on a board or an item.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Person {
    pub id: Option<Uuid>,
    pub name: String,
}

/// An option of the Status field: one lane.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Status {
    pub id: Uuid,
    pub name: String,
    pub bucket: Bucket,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Card {
    pub id: Uuid,
    pub key: Option<String>,
    pub title: String,
    pub version: i64,
    pub group: Uuid,
    pub status: Option<Uuid>,
    pub due: Option<DateTime<Utc>>,
    pub assignees: Vec<Person>,
    pub labels: Vec<String>,
    /// Checklist items done and in all.
    pub checklist: (i32, i32),
    /// Set while a move of this card is on its way and not yet answered.
    pub pending: bool,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Group {
    pub id: Uuid,
    pub title: String,
    /// In the order the server keeps them.
    pub cards: Vec<Card>,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Board {
    pub id: Uuid,
    pub title: String,
    pub description: Option<String>,
    pub space_id: Option<Uuid>,
    /// The Status field's id: a drop between lanes names it with the lane's option.
    pub status_field: Option<Uuid>,
    pub statuses: Vec<Status>,
    /// Every option of every field of the board, by id: the names of priorities and the like.
    pub option_names: HashMap<Uuid, String>,
    pub fields: Vec<Field>,
    pub groups: Vec<Group>,
    pub members: Vec<Person>,
    pub total: i32,
}

/// A custom field of the board.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Field {
    pub id: Uuid,
    pub name: String,
    /// `text`, `number`, `select` and the rest, as the server names the type.
    pub kind: String,
    pub system: bool,
    pub options: Vec<(Uuid, String)>,
}

/// One lane as drawn: its status (`None`: the cards without a known status) and its cards in lane order.
#[derive(Debug)]
pub struct Lane<'a> {
    pub status: Option<&'a Status>,
    pub cards: Vec<&'a Card>,
}

/// What a drop asks of the server.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum MoveKind {
    /// Another lane at the place its value gives: only the status is written.
    Status,
    /// Same lane, another place in the group.
    Reorder,
    /// Another lane and another place: the move carries the lane's value.
    Place,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct MovePlan {
    pub card: Uuid,
    pub kind: MoveKind,
    /// The lane the card ends in.
    pub to: Option<Uuid>,
    pub group: Uuid,
    pub previous: Option<Uuid>,
    pub next: Option<Uuid>,
    pub version: i64,
}

fn by_position<T>(items: &mut [T], key: impl Fn(&T) -> Option<&str>) {
    // Fractional-index keys compare by code unit, as the server orders them; a missing key goes last. Stable.
    items.sort_by(|a, b| match (key(a), key(b)) {
        (Some(a), Some(b)) => a.cmp(b),
        (Some(_), None) => Ordering::Less,
        (None, Some(_)) => Ordering::Greater,
        (None, None) => Ordering::Equal,
    });
}

fn person(id: Option<Uuid>, name: Option<String>) -> Option<Person> {
    Some(Person {
        id,
        name: name.filter(|n| !n.is_empty())?,
    })
}

impl Card {
    fn from_dto(dto: SummaryDto, group: Uuid) -> Option<Self> {
        Some(Self {
            id: dto.id?,
            key: dto.item_key.filter(|k| !k.is_empty()),
            title: dto.name.unwrap_or_default(),
            version: dto.version.unwrap_or(0),
            group,
            status: dto.status_option_id,
            due: dto.due_at,
            assignees: dto
                .members
                .unwrap_or_default()
                .into_iter()
                .filter_map(|m| person(m.user_id, m.name))
                .collect(),
            labels: dto
                .labels
                .unwrap_or_default()
                .into_iter()
                .filter_map(|l| l.name.filter(|n| !n.is_empty()))
                .collect(),
            checklist: (
                dto.checklist_progress.unwrap_or(0),
                dto.checklist_total.unwrap_or(0),
            ),
            pending: false,
        })
    }
}

impl Board {
    pub fn from_dto(dto: FullBoardDto) -> Option<Self> {
        let columns: Vec<_> = dto
            .columns
            .unwrap_or_default()
            .into_iter()
            .filter(|c| c.is_deleted != Some(true))
            .collect();
        let status_column = columns.iter().find(|c| {
            c.field_type
                .as_deref()
                .is_some_and(|t| t.eq_ignore_ascii_case("status"))
        });
        let status_field = status_column.and_then(|c| c.id);
        let mut options = status_column
            .and_then(|c| c.options.clone())
            .unwrap_or_default();
        by_position(&mut options, |o| o.position.as_deref());
        let count = options.len();
        let statuses = options
            .into_iter()
            .enumerate()
            .filter_map(|(i, o)| {
                let bucket = o
                    .category
                    .as_deref()
                    .and_then(bucket_of)
                    // The web infers an unlabelled status by its place: first to do, last done, between doing.
                    .unwrap_or(match i {
                        0 => Bucket::Todo,
                        i if i + 1 == count => Bucket::Done,
                        _ => Bucket::Doing,
                    });
                Some(Status {
                    id: o.id?,
                    name: o.name.filter(|n| !n.is_empty())?,
                    bucket,
                })
            })
            .collect();
        let option_names = columns
            .iter()
            .flat_map(|c| c.options.iter().flatten())
            .filter_map(|o| Some((o.id?, o.name.clone().filter(|n| !n.is_empty())?)))
            .collect();
        let fields = columns
            .iter()
            .filter_map(|c| {
                Some(Field {
                    id: c.id?,
                    name: c.name.clone().filter(|n| !n.is_empty())?,
                    kind: c
                        .field_type
                        .clone()
                        .unwrap_or_default()
                        .to_ascii_lowercase(),
                    system: c.is_system == Some(true),
                    options: c
                        .options
                        .iter()
                        .flatten()
                        .filter_map(|o| Some((o.id?, o.name.clone().filter(|n| !n.is_empty())?)))
                        .collect(),
                })
            })
            .collect();
        let mut lists: Vec<_> = dto
            .lists
            .unwrap_or_default()
            .into_iter()
            .filter(|g| g.is_archived != Some(true))
            .collect();
        by_position(&mut lists, |g| g.position.as_deref());
        let groups = lists
            .into_iter()
            .filter_map(|g| {
                let id = g.id?;
                let mut items = g.board_items.unwrap_or_default();
                by_position(&mut items, |i| i.position.as_deref());
                let cards = items
                    .into_iter()
                    .filter(|i| i.parent_item_id.is_none())
                    .filter_map(|i| Card::from_dto(i, id))
                    .collect();
                Some(Group {
                    id,
                    title: g.title.unwrap_or_default(),
                    cards,
                })
            })
            .collect();
        Some(Self {
            id: dto.id?,
            title: dto.title.unwrap_or_default(),
            description: dto.description.filter(|d| !d.is_empty()),
            space_id: dto.space_id,
            status_field,
            statuses,
            option_names,
            fields,
            groups,
            members: dto
                .members
                .unwrap_or_default()
                .into_iter()
                .filter_map(|m| person(m.user_id, m.name))
                .collect(),
            total: dto.total_items.unwrap_or(0),
        })
    }

    pub fn card(&self, id: Uuid) -> Option<&Card> {
        self.groups
            .iter()
            .flat_map(|g| &g.cards)
            .find(|c| c.id == id)
    }

    pub fn card_mut(&mut self, id: Uuid) -> Option<&mut Card> {
        self.groups
            .iter_mut()
            .flat_map(|g| &mut g.cards)
            .find(|c| c.id == id)
    }

    /// The lanes: one per status in the status field's order, then one for the cards without a known status when
    /// there are any.
    pub fn lanes(&self) -> Vec<Lane<'_>> {
        let mut lanes: Vec<Lane<'_>> = self
            .statuses
            .iter()
            .map(|s| Lane {
                status: Some(s),
                cards: Vec::new(),
            })
            .collect();
        let mut none = Vec::new();
        for card in self.groups.iter().flat_map(|g| &g.cards) {
            match lanes
                .iter_mut()
                .find(|l| l.status.is_some_and(|s| Some(s.id) == card.status))
            {
                Some(lane) => lane.cards.push(card),
                None => none.push(card),
            }
        }
        if !none.is_empty() {
            lanes.push(Lane {
                status: None,
                cards: none,
            });
        }
        lanes
    }

    /// The custom fields of the board that have a value on `item`, as name and text: what the popup lists under the
    /// fixed rows. Only the plain kinds (text, number, one choice, links) are listed; the status and the priority
    /// have rows of their own.
    pub fn extra_fields(&self, item: &Item) -> Vec<(String, String)> {
        let skip: Vec<Uuid> = item
            .status
            .iter()
            .chain(item.priority.iter())
            .copied()
            .collect();
        self.fields
            .iter()
            .filter(|f| {
                !f.system
                    && matches!(f.kind.as_str(), "text" | "number" | "select" | "link")
                    && !f.options.iter().any(|(id, _)| skip.contains(id))
            })
            .filter_map(|f| {
                let value = item.field_values.get(&f.id)?;
                let text = match value {
                    serde_json::Value::String(s) if f.kind == "select" => f
                        .options
                        .iter()
                        .find(|(id, _)| id.to_string().eq_ignore_ascii_case(s))
                        .map(|(_, name)| name.clone())?,
                    serde_json::Value::String(s) => s.clone(),
                    serde_json::Value::Number(n) => n.to_string(),
                    _ => return None,
                };
                (!text.trim().is_empty()).then(|| (f.name.clone(), text))
            })
            .collect()
    }

    pub fn status(&self, id: Uuid) -> Option<&Status> {
        self.statuses.iter().find(|s| s.id == id)
    }

    /// Plans dropping `card` into the lane `lane` as the `index`th of its cards (the card itself not counted).
    /// `None`: nothing would change, or the lane cannot take it (the lane without a status never does).
    pub fn plan_move(&self, card: Uuid, lane: Option<Uuid>, index: usize) -> Option<MovePlan> {
        let active = self.card(card)?;
        let lanes = self.lanes();
        let source = lanes
            .iter()
            .find(|l| l.cards.iter().any(|c| c.id == card))?;
        let target = lanes
            .iter()
            .find(|l| l.status.map(|s| s.id) == lane && (lane.is_some() || l.status.is_none()))?;
        let cross = target.status.map(|s| s.id) != source.status.map(|s| s.id);
        if cross && lane.is_none() {
            return None;
        }
        let others: Vec<&Card> = target
            .cards
            .iter()
            .copied()
            .filter(|c| c.id != card)
            .collect();
        let at = index.min(others.len());
        let same_group = |c: &&&Card| c.group == active.group;
        let previous_in_lane = others[..at].iter().rev().find(same_group).map(|c| c.id);
        let next_in_lane = others[at..].iter().find(same_group).map(|c| c.id);
        if !cross {
            let before: Vec<Uuid> = source
                .cards
                .iter()
                .filter(|c| c.group == active.group)
                .map(|c| c.id)
                .collect();
            let mut after: Vec<Uuid> = others
                .iter()
                .filter(|c| c.group == active.group)
                .map(|c| c.id)
                .collect();
            let position = others[..at]
                .iter()
                .filter(|c| c.group == active.group)
                .count();
            after.insert(position, card);
            if before == after {
                return None;
            }
        }
        let to = target.status.map(|s| s.id);
        let version = active.version;
        let status_only = |plan_to: Option<Uuid>| MovePlan {
            card,
            kind: MoveKind::Status,
            to: plan_to,
            group: active.group,
            previous: None,
            next: None,
            version,
        };
        if previous_in_lane.is_none() && next_in_lane.is_none() {
            return cross.then(|| status_only(to));
        }
        // The group's whole order without the card.
        let group: Vec<Uuid> = self
            .groups
            .iter()
            .find(|g| g.id == active.group)?
            .cards
            .iter()
            .map(|c| c.id)
            .collect();
        let rest: Vec<Uuid> = group.iter().copied().filter(|id| *id != card).collect();
        let at_in = |id: Uuid| rest.iter().position(|r| *r == id);
        let (previous, next) = match (previous_in_lane, next_in_lane) {
            (Some(p), _) => {
                let i = at_in(p)?;
                (Some(p), rest.get(i + 1).copied())
            }
            (None, Some(n)) => {
                let i = at_in(n)?;
                (i.checked_sub(1).and_then(|j| rest.get(j)).copied(), Some(n))
            }
            (None, None) => (None, None),
        };
        if cross {
            // Dropped where the lane would put the card anyway: only the value changes.
            let own = group.iter().position(|id| *id == card)?;
            let idx = |id: Option<Uuid>| id.and_then(|id| group.iter().position(|g| *g == id));
            if previous.is_none_or(|_| idx(previous).is_some_and(|p| p < own))
                && next.is_none_or(|_| idx(next).is_some_and(|n| own < n))
            {
                return Some(status_only(to));
            }
        }
        Some(MovePlan {
            card,
            kind: if cross {
                MoveKind::Place
            } else {
                MoveKind::Reorder
            },
            to,
            group: active.group,
            previous,
            next,
            version,
        })
    }

    /// Applies a plan to the cards as the server will: the lane's value, and the new place in the group.
    pub fn apply(&mut self, plan: &MovePlan) {
        if let Some(card) = self.card_mut(plan.card) {
            if plan.to.is_some() {
                card.status = plan.to;
            }
            card.pending = true;
        }
        if plan.kind == MoveKind::Status {
            return;
        }
        let Some(group) = self.groups.iter_mut().find(|g| g.id == plan.group) else {
            return;
        };
        let Some(from) = group.cards.iter().position(|c| c.id == plan.card) else {
            return;
        };
        let card = group.cards.remove(from);
        let at = match (plan.previous, plan.next) {
            (Some(p), _) => group.cards.iter().position(|c| c.id == p).map(|i| i + 1),
            (None, Some(n)) => group.cards.iter().position(|c| c.id == n),
            (None, None) => None,
        }
        .unwrap_or(group.cards.len());
        group.cards.insert(at, card);
    }

    /// The server accepted a move: the card carries its new version and is no longer pending.
    pub fn settle(&mut self, card: Uuid, version: Option<i64>) {
        if let Some(card) = self.card_mut(card) {
            card.pending = false;
            if let Some(version) = version {
                card.version = version;
            }
        }
    }
}

// ─── Item ───────────────────────────────────────────────────────────────────────────────────────────────────

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct ChecklistItem {
    pub title: String,
    pub done: bool,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Checklist {
    pub title: String,
    pub items: Vec<ChecklistItem>,
}

/// An item as the popup shows it.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Item {
    pub id: Uuid,
    pub board: Uuid,
    pub group: Uuid,
    pub key: Option<String>,
    pub title: String,
    pub description: String,
    pub version: i64,
    pub status: Option<Uuid>,
    pub priority: Option<Uuid>,
    pub due: Option<DateTime<Utc>>,
    pub created: Option<DateTime<Utc>>,
    pub assignees: Vec<Person>,
    pub labels: Vec<String>,
    pub checklists: Vec<Checklist>,
    pub completed: bool,
    pub archived: bool,
    /// The values of the board's custom fields, by field.
    pub field_values: HashMap<Uuid, serde_json::Value>,
}

impl Item {
    pub fn from_dto(dto: ItemDto) -> Option<Self> {
        Some(Self {
            id: dto.id?,
            board: dto.board_id?,
            group: dto.group_id?,
            key: dto.item_key.filter(|k| !k.is_empty()),
            title: dto.name.unwrap_or_default(),
            description: dto.description_md.unwrap_or_default(),
            version: dto.version.unwrap_or(0),
            status: dto.status_option_id,
            priority: dto.priority_option_id,
            due: dto.due_at,
            created: dto.created_at,
            assignees: dto
                .members
                .unwrap_or_default()
                .into_iter()
                .filter_map(|m| person(m.user_id, m.name))
                .collect(),
            labels: dto
                .labels
                .unwrap_or_default()
                .into_iter()
                .filter_map(|l| l.name.filter(|n| !n.is_empty()))
                .collect(),
            checklists: dto
                .checklists
                .unwrap_or_default()
                .into_iter()
                .map(|c| Checklist {
                    title: c.title.unwrap_or_default(),
                    items: c
                        .items
                        .unwrap_or_default()
                        .into_iter()
                        .map(|i| ChecklistItem {
                            title: i.title.unwrap_or_default(),
                            done: i
                                .status
                                .as_deref()
                                .is_some_and(|s| s.eq_ignore_ascii_case("done")),
                        })
                        .collect(),
                })
                .collect(),
            completed: dto.completed_at.is_some(),
            archived: dto.is_archived == Some(true),
            field_values: dto
                .field_values
                .unwrap_or_default()
                .into_iter()
                .filter_map(|(k, v)| Some((k.parse().ok()?, v)))
                .collect(),
        })
    }

    /// Checklist items done and in all, across the checklists.
    pub fn progress(&self) -> (usize, usize) {
        let all = self.checklists.iter().flat_map(|c| &c.items);
        (all.clone().filter(|i| i.done).count(), all.count())
    }
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Comment {
    pub id: Option<Uuid>,
    pub author: Person,
    pub text: String,
    pub at: Option<DateTime<Utc>>,
    /// Sent from here and not yet answered.
    pub pending: bool,
}

pub fn comments(page: CommentsPage) -> (Vec<Comment>, Option<String>) {
    let next = page
        .next_cursor
        .filter(|_| page.has_next_page == Some(true));
    let items = page
        .items
        .unwrap_or_default()
        .into_iter()
        .filter(|c| c.is_deleted != Some(true))
        .filter_map(|c| {
            Some(Comment {
                id: Some(c.id?),
                author: Person {
                    id: c.user_id,
                    name: c.user_name.filter(|n| !n.is_empty())?,
                },
                text: c.content_md.unwrap_or_default(),
                at: c.created_at,
                pending: false,
            })
        })
        .collect();
    (items, next)
}

/// A write the contract calls void: any 2xx is a success, even one whose body it cannot decode.
async fn void<T>(
    result: Result<crate::generated::ResponseValue<T>, crate::generated::Error<()>>,
) -> Result<(), ApiError> {
    match result {
        Ok(_) | Err(crate::generated::Error::InvalidResponsePayload(..)) => Ok(()),
        Err(error) => Err(crate::error::from_generated(error).await),
    }
}

// ─── Calls ──────────────────────────────────────────────────────────────────────────────────────────────────

/// What the item edit asks of the server; a field left `None` stays as it is.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Edit {
    pub title: Option<String>,
    pub description: Option<String>,
}

impl Api {
    /// `GET /boards/{id}/full`: the board, its lanes and every card, whole (the lanes are scrolled virtually).
    pub async fn board(&self, board: Uuid) -> Result<Board, ApiError> {
        self.read(move |c| async move {
            let dto = settle(
                c.work_management_boards_get_overview()
                    .board_id(board)
                    .send()
                    .await,
            )
            .await?;
            Board::from_dto(dto).ok_or_else(|| ApiError::unexpected("the board has no id"))
        })
        .await
    }

    /// `GET /board-items/{id}`.
    pub async fn item(&self, item: Uuid) -> Result<Item, ApiError> {
        self.read(move |c| async move {
            let dto = settle(
                c.work_management_board_items_get()
                    .item_id(item)
                    .send()
                    .await,
            )
            .await?;
            Item::from_dto(dto).ok_or_else(|| ApiError::unexpected("the item has no id"))
        })
        .await
    }

    /// The version the item has now, which a write must name.
    pub async fn item_version(&self, item: Uuid) -> Result<i64, ApiError> {
        Ok(self.item(item).await?.version)
    }

    /// `GET /board-items/{id}/comments/page`, oldest first, every page.
    pub async fn comments(&self, item: Uuid) -> Result<Vec<Comment>, ApiError> {
        self.read(move |c| async move {
            let mut all = Vec::new();
            let mut cursor: Option<String> = None;
            // A bound, so a server that keeps answering a next page cannot hold the call forever.
            for _ in 0..20 {
                let mut request = c
                    .collaboration_comments_get_board_item_comments_page()
                    .board_item_id(item)
                    .limit(200);
                if let Some(cursor) = cursor.take() {
                    request = request.cursor(cursor);
                }
                let page = settle(request.send().await).await?;
                let (mut items, next) = comments(page);
                all.append(&mut items);
                match next {
                    Some(next) => cursor = Some(next),
                    None => break,
                }
            }
            Ok(all)
        })
        .await
    }

    /// `POST /board-items/{id}/comments`. The key makes a retry of the same send safe.
    pub async fn add_comment(&self, item: Uuid, text: String, key: String) -> Result<(), ApiError> {
        self.read(move |c| async move {
            let sent = c
                .collaboration_comments_create_board_item_comment()
                .board_item_id(item)
                .idempotency_key(key)
                .body(CommentBody {
                    content_md: Some(text),
                    ..Default::default()
                })
                .send()
                .await;
            match sent {
                // The answer is the new comment's id, which the contract calls void: a 2xx it cannot decode is a 2xx.
                Ok(_) | Err(crate::generated::Error::InvalidResponsePayload(..)) => Ok(()),
                Err(error) => Err(crate::error::from_generated(error).await),
            }
        })
        .await
    }

    /// Carries out a plan: the status call for a drop that only changes the value, the move call otherwise. Returns
    /// the card's new version.
    pub async fn move_card(
        &self,
        status_field: Option<Uuid>,
        plan: MovePlan,
    ) -> Result<i64, ApiError> {
        let key = Uuid::new_v4().to_string();
        let version = plan.version;
        self.read(move |c| async move {
            if plan.kind == MoveKind::Status {
                let to = plan
                    .to
                    .ok_or_else(|| ApiError::unexpected("a status drop names no status"))?;
                let answer = settle(
                    c.work_management_board_items_update_status()
                        .item_id(plan.card)
                        .idempotency_key(key)
                        .body(StatusBody {
                            status: Some(to.to_string()),
                            expected_version: Some(version),
                        })
                        .send()
                        .await,
                )
                .await?;
                return Ok(answer.version.unwrap_or(version));
            }
            let lane = (plan.kind == MoveKind::Place)
                .then(|| status_field.zip(plan.to))
                .flatten();
            let answer = settle(
                c.work_management_board_items_move()
                    .item_id(plan.card)
                    .idempotency_key(key)
                    .body(MoveBody {
                        group_id: Some(plan.group),
                        expected_version: Some(version),
                        previous_sibling_id: plan.previous,
                        next_sibling_id: plan.next,
                        lane_field_id: lane.map(|(field, _)| field),
                        lane_option_id: lane.map(|(_, option)| option),
                    })
                    .send()
                    .await,
            )
            .await?;
            Ok(answer.version.unwrap_or(version))
        })
        .await
    }

    /// `PATCH /board-items/{id}`: the title and/or description. Returns the new version.
    pub async fn edit_item(&self, item: Uuid, version: i64, edit: Edit) -> Result<i64, ApiError> {
        let key = Uuid::new_v4().to_string();
        self.read(move |c| async move {
            void(
                c.work_management_board_items_update()
                    .item_id(item)
                    .idempotency_key(key)
                    .body(UpdateBody {
                        expected_version: Some(version),
                        title: edit.title,
                        description_md: edit.description,
                        ..Default::default()
                    })
                    .send()
                    .await,
            )
            .await
        })
        .await?;
        // The edit answers nothing; the next write must name the version after it.
        self.item_version(item).await
    }

    /// `PATCH /board-items/{id}/due-date`; `None` clears the date. Returns the new version.
    pub async fn set_due(
        &self,
        item: Uuid,
        version: i64,
        due: Option<DateTime<Utc>>,
    ) -> Result<i64, ApiError> {
        let key = Uuid::new_v4().to_string();
        self.read(move |c| async move {
            match due {
                Some(due) => {
                    void(
                        c.work_management_board_items_set_due_date()
                            .item_id(item)
                            .idempotency_key(key)
                            .body(DueBody {
                                due_date: Some(due),
                                expected_version: Some(version),
                                ..Default::default()
                            })
                            .send()
                            .await,
                    )
                    .await
                }
                None => {
                    void(
                        c.work_management_board_items_update()
                            .item_id(item)
                            .idempotency_key(key)
                            .body(UpdateBody {
                                expected_version: Some(version),
                                clear_due_date: Some(true),
                                ..Default::default()
                            })
                            .send()
                            .await,
                    )
                    .await
                }
            }
        })
        .await?;
        self.item_version(item).await
    }

    /// `PATCH /board-items/{id}/status`. Returns the new version.
    pub async fn set_status(
        &self,
        item: Uuid,
        version: i64,
        status: Uuid,
    ) -> Result<i64, ApiError> {
        let key = Uuid::new_v4().to_string();
        self.read(move |c| async move {
            let answer = settle(
                c.work_management_board_items_update_status()
                    .item_id(item)
                    .idempotency_key(key)
                    .body(StatusBody {
                        status: Some(status.to_string()),
                        expected_version: Some(version),
                    })
                    .send()
                    .await,
            )
            .await?;
            Ok(answer.version.unwrap_or(version))
        })
        .await
    }

    /// `POST /board-items/{id}/complete`. Returns the new version.
    pub async fn complete_item(&self, item: Uuid, version: i64) -> Result<i64, ApiError> {
        let key = Uuid::new_v4().to_string();
        self.read(move |c| async move {
            let answer = settle(
                c.work_management_board_items_complete()
                    .item_id(item)
                    .idempotency_key(key)
                    .body(CompleteBody {
                        expected_version: Some(version),
                        ..Default::default()
                    })
                    .send()
                    .await,
            )
            .await?;
            Ok(answer.version.unwrap_or(version))
        })
        .await
    }

    /// Puts a person on the item, or takes them off. Returns the new version.
    pub async fn set_assigned(
        &self,
        item: Uuid,
        version: i64,
        user: Uuid,
        assigned: bool,
    ) -> Result<i64, ApiError> {
        let key = Uuid::new_v4().to_string();
        self.read(move |c| async move {
            let answer = if assigned {
                settle(
                    c.work_management_board_items_assign_member()
                        .item_id(item)
                        .idempotency_key(key)
                        .body(AssignBody {
                            user_id: Some(user),
                            expected_version: Some(version),
                        })
                        .send()
                        .await,
                )
                .await?
            } else {
                settle(
                    c.work_management_board_items_unassign_member()
                        .item_id(item)
                        .user_id(user)
                        .expected_version(version)
                        .idempotency_key(key)
                        .send()
                        .await,
                )
                .await?
            };
            Ok(answer.version.unwrap_or(version))
        })
        .await
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    fn id(n: u128) -> Uuid {
        Uuid::from_u128(n)
    }

    fn card(n: u128, group: u128, status: u128) -> Card {
        Card {
            id: id(n),
            key: Some(format!("ERP-{n}")),
            title: format!("Việc {n}"),
            version: 3,
            group: id(group),
            status: Some(id(status)),
            due: None,
            assignees: vec![],
            labels: vec![],
            checklist: (0, 0),
            pending: false,
        }
    }

    const TODO: u128 = 101;
    const DOING: u128 = 102;
    const DONE: u128 = 103;

    fn status(n: u128, name: &str, bucket: Bucket) -> Status {
        Status {
            id: id(n),
            name: name.into(),
            bucket,
        }
    }

    /// One group a, b, c, d, e: a, c, e to do and b, d doing.
    fn board() -> Board {
        Board {
            id: id(1),
            title: "ERP".into(),
            description: None,
            space_id: None,
            status_field: Some(id(900)),
            statuses: vec![
                status(TODO, "Cần làm", Bucket::Todo),
                status(DOING, "Đang làm", Bucket::Doing),
                status(DONE, "Hoàn thành", Bucket::Done),
            ],
            option_names: HashMap::new(),
            fields: vec![],
            groups: vec![Group {
                id: id(10),
                title: "Việc".into(),
                cards: vec![
                    card(1, 10, TODO),
                    card(2, 10, DOING),
                    card(3, 10, TODO),
                    card(4, 10, DOING),
                    card(5, 10, TODO),
                ],
            }],
            members: vec![],
            total: 5,
        }
    }

    fn order(board: &Board, group: usize) -> Vec<u128> {
        board.groups[group]
            .cards
            .iter()
            .map(|c| c.id.as_u128())
            .collect()
    }

    fn lane(board: &Board, status: u128) -> Vec<u128> {
        board
            .lanes()
            .into_iter()
            .find(|l| l.status.is_some_and(|s| s.id == id(status)))
            .map(|l| l.cards.iter().map(|c| c.id.as_u128()).collect())
            .unwrap_or_default()
    }

    #[test]
    fn lanes_hold_their_cards_in_group_order() {
        let b = board();
        assert_eq!(lane(&b, TODO), [1, 3, 5]);
        assert_eq!(lane(&b, DOING), [2, 4]);
        assert!(lane(&b, DONE).is_empty());
        assert_eq!(b.lanes().len(), 3, "no lane for cards without a status");
    }

    #[test]
    fn a_card_in_its_own_slot_plans_nothing() {
        let b = board();
        assert_eq!(b.plan_move(id(3), Some(id(TODO)), 1), None);
    }

    #[test]
    fn a_reorder_names_its_neighbours_in_the_group() {
        let b = board();
        // c to the front of its lane: it goes before a.
        let plan = b.plan_move(id(3), Some(id(TODO)), 0).expect("a plan");
        assert_eq!(plan.kind, MoveKind::Reorder);
        assert_eq!((plan.previous, plan.next), (None, Some(id(1))));
        assert_eq!(plan.version, 3);
        // a to the end of the lane: after e.
        let plan = b.plan_move(id(1), Some(id(TODO)), 2).expect("a plan");
        assert_eq!((plan.previous, plan.next), (Some(id(5)), None));
    }

    #[test]
    fn a_reorder_lands_among_the_group_even_when_other_lanes_sit_between() {
        let b = board();
        // e between a and c in the lane: after a in the group, before b.
        let plan = b.plan_move(id(5), Some(id(TODO)), 1).expect("a plan");
        assert_eq!((plan.previous, plan.next), (Some(id(1)), Some(id(2))));
        let mut moved = b.clone();
        moved.apply(&plan);
        assert_eq!(order(&moved, 0), [1, 5, 2, 3, 4]);
        assert_eq!(lane(&moved, TODO), [1, 5, 3]);
        assert!(moved.card(id(5)).expect("card").pending);
    }

    #[test]
    fn a_drop_in_another_lane_carries_the_lane_and_the_place() {
        let b = board();
        // a between b and d of the Doing lane.
        let plan = b.plan_move(id(1), Some(id(DOING)), 1).expect("a plan");
        assert_eq!(plan.kind, MoveKind::Place);
        assert_eq!(plan.to, Some(id(DOING)));
        assert_eq!((plan.previous, plan.next), (Some(id(2)), Some(id(3))));
        let mut moved = b.clone();
        moved.apply(&plan);
        assert_eq!(order(&moved, 0), [2, 1, 3, 4, 5]);
        assert_eq!(lane(&moved, DOING), [2, 1, 4]);
    }

    #[test]
    fn a_drop_where_the_lane_already_puts_the_card_only_changes_the_value() {
        let b = board();
        // b into the Todo lane between a and c: its place in the group is that anyway.
        let plan = b.plan_move(id(2), Some(id(TODO)), 1).expect("a plan");
        assert_eq!(plan.kind, MoveKind::Status);
        assert_eq!((plan.previous, plan.next), (None, None));
        let mut moved = b.clone();
        moved.apply(&plan);
        assert_eq!(order(&moved, 0), [1, 2, 3, 4, 5], "the order is untouched");
        assert_eq!(lane(&moved, TODO), [1, 2, 3, 5]);
    }

    #[test]
    fn a_drop_in_an_empty_lane_is_a_status_change() {
        let b = board();
        let plan = b.plan_move(id(4), Some(id(DONE)), 0).expect("a plan");
        assert_eq!(plan.kind, MoveKind::Status);
        assert_eq!(plan.to, Some(id(DONE)));
    }

    #[test]
    fn the_lane_without_a_status_takes_nothing() {
        let mut b = board();
        b.groups[0].cards.push(Card {
            status: None,
            ..card(6, 10, TODO)
        });
        assert_eq!(b.lanes().len(), 4);
        assert_eq!(b.plan_move(id(1), None, 0), None);
    }

    #[test]
    fn only_cards_of_the_same_group_name_the_place() {
        let mut b = board();
        // Another group holds f and g in the Doing lane; a is in the first group.
        b.groups.push(Group {
            id: id(11),
            title: "Khác".into(),
            cards: vec![card(6, 11, DOING), card(7, 11, DOING)],
        });
        // The Doing lane reads b, d, f, g. Dropping a at its end has d as the last neighbour of its own group.
        let plan = b.plan_move(id(1), Some(id(DOING)), 4).expect("a plan");
        assert_eq!(plan.kind, MoveKind::Place);
        assert_eq!(plan.group, id(10));
        assert_eq!((plan.previous, plan.next), (Some(id(4)), Some(id(5))));
        // Dropping it among the other group's cards alone has no neighbour of its own: the value changes only.
        let plan = b.plan_move(id(1), Some(id(DOING)), 3).expect("a plan");
        assert_eq!(plan.kind, MoveKind::Place);
        let only_other = {
            let mut b = b.clone();
            b.groups[0].cards.retain(|c| c.id != id(2) && c.id != id(4));
            b
        };
        let plan = only_other
            .plan_move(id(1), Some(id(DOING)), 1)
            .expect("a plan");
        assert_eq!(plan.kind, MoveKind::Status);
    }

    #[test]
    fn settling_a_move_keeps_the_new_version() {
        let mut b = board();
        let plan = b.plan_move(id(1), Some(id(DONE)), 0).expect("a plan");
        b.apply(&plan);
        b.settle(id(1), Some(9));
        let c = b.card(id(1)).expect("card");
        assert_eq!((c.version, c.pending), (9, false));
    }

    #[test]
    fn the_board_is_read_from_the_full_read() {
        let dto: FullBoardDto = serde_json::from_value(json!({
            "id": id(1), "title": "Triển khai ERP Q4", "totalItems": 3,
            "columns": [
                { "id": id(900), "fieldType": "status", "name": "Trạng thái", "options": [
                    { "id": id(DOING), "name": "Đang làm", "position": "b", "category": "in_progress" },
                    { "id": id(TODO), "name": "Cần làm", "position": "a", "category": "todo" },
                ] },
                { "id": id(901), "fieldType": "priority", "name": "Ưu tiên", "options": [
                    { "id": id(950), "name": "Khẩn", "position": "a" },
                ] },
            ],
            "lists": [
                { "id": id(11), "title": "B", "position": "b", "boardItems": [] },
                { "id": id(10), "title": "A", "position": "a", "isArchived": false, "boardItems": [
                    { "id": id(2), "name": "Sau", "position": "b", "statusOptionId": id(DOING), "version": 4 },
                    { "id": id(1), "name": "Trước", "position": "a", "statusOptionId": id(TODO), "version": 2,
                      "itemKey": "ERP-1", "checklistProgress": 1, "checklistTotal": 3 },
                    { "id": id(3), "name": "Con", "position": "c", "parentItemId": id(1) },
                    { "name": "Không có id" },
                ] },
                { "id": id(12), "title": "Cũ", "position": "c", "isArchived": true, "boardItems": [] },
            ],
        }))
        .expect("a board");
        let board = Board::from_dto(dto).expect("a board");
        assert_eq!(board.status_field, Some(id(900)));
        let names: Vec<_> = board.statuses.iter().map(|s| s.name.as_str()).collect();
        assert_eq!(names, ["Cần làm", "Đang làm"], "ordered by position");
        assert_eq!(board.statuses[0].bucket, Bucket::Todo);
        assert_eq!(board.statuses[1].bucket, Bucket::Doing);
        let groups: Vec<_> = board.groups.iter().map(|g| g.title.as_str()).collect();
        assert_eq!(groups, ["A", "B"], "ordered by position, archived dropped");
        assert_eq!(
            order(&board, 0),
            [1, 2],
            "child and id-less items are no cards"
        );
        let first = board.card(id(1)).expect("card");
        assert_eq!(
            (first.key.as_deref(), first.version, first.checklist),
            (Some("ERP-1"), 2, (1, 3))
        );
        assert_eq!(
            board.option_names.get(&id(950)).map(String::as_str),
            Some("Khẩn")
        );
    }

    #[test]
    fn a_status_without_a_category_takes_one_from_its_place() {
        let dto: FullBoardDto = serde_json::from_value(json!({
            "id": id(1),
            "columns": [{ "id": id(900), "fieldType": "Status", "options": [
                { "id": id(1), "name": "A", "position": "a" },
                { "id": id(2), "name": "B", "position": "b" },
                { "id": id(3), "name": "C", "position": "c" },
            ] }],
        }))
        .expect("a board");
        let board = Board::from_dto(dto).expect("a board");
        let buckets: Vec<_> = board.statuses.iter().map(|s| s.bucket).collect();
        assert_eq!(buckets, [Bucket::Todo, Bucket::Doing, Bucket::Done]);
    }

    #[test]
    fn comments_skip_deleted_ones_and_name_the_next_page_only_when_there_is_one() {
        let page: CommentsPage = serde_json::from_value(json!({
            "hasNextPage": true, "nextCursor": "c2",
            "items": [
                { "id": id(1), "userId": id(5), "userName": "Hà", "contentMd": "Xong rồi", "createdAt": "2026-10-12T02:41:00Z" },
                { "id": id(2), "userId": id(5), "userName": "Hà", "contentMd": "x", "isDeleted": true },
            ],
        }))
        .expect("a page");
        let (items, next) = comments(page);
        assert_eq!(items.len(), 1);
        assert_eq!(items[0].text, "Xong rồi");
        assert_eq!(next.as_deref(), Some("c2"));
        let last: CommentsPage = serde_json::from_value(
            json!({ "hasNextPage": false, "nextCursor": "stale", "items": [] }),
        )
        .expect("a page");
        assert_eq!(comments(last).1, None);
    }
}
