//! Chat of one workspace: the generated DTOs mapped to the view models the screen draws, and the calls that read
//! channels, direct conversations, a space's history, a thread and the unread counters, send a message or a reply,
//! and move the read mark. A message the server could not attribute (no id, sequence or author) is dropped, like the
//! web's reducers drop a frame they cannot validate. A send carries a client message id, so a retry of the same send
//! never posts twice (the server answers the first copy again).
use crate::{
    Api, ApiError,
    api::settle,
    generated::types::{
        NotrelixApiContractsChatRequestsMarkSpaceReadRequest as ReadBody,
        NotrelixApplicationFeaturesChatChannelsDtOsChannelDto as ChannelDto,
        NotrelixApplicationFeaturesChatConversationsDtOsConversationDto as ConversationDto,
        NotrelixApplicationFeaturesChatMessagesDtOsMessageDto as MessageDto,
        NotrelixApplicationFeaturesChatMessagesDtOsMessagePageDto as PageDto,
        NotrelixApplicationFeaturesChatReadStateDtOsUnreadSummaryDto as UnreadDto,
        NotrelixApplicationFeaturesChatThreadsDtOsThreadRepliesPageDto as ThreadDto,
    },
};
use chrono::{DateTime, Utc};
use progenitor_client::ClientInfo;
use std::collections::HashMap;
use uuid::Uuid;

/// How many messages one read loads: the web's page size.
pub const PAGE_SIZE: i32 = 50;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Visibility {
    Public,
    Private,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Channel {
    pub id: Uuid,
    pub name: String,
    pub visibility: Visibility,
    pub topic: Option<String>,
    pub is_member: bool,
    pub archived: bool,
    pub can_post: bool,
}

/// The sidebar's channels the person belongs to, in the server's order.
pub fn channels(dtos: Vec<ChannelDto>) -> Vec<Channel> {
    let mut rows: Vec<(f64, Channel)> = dtos
        .into_iter()
        .filter_map(|c| {
            Some((
                c.position.unwrap_or(0.),
                Channel {
                    id: c.id?,
                    name: c.name.filter(|n| !n.is_empty())?,
                    visibility: if c.kind.as_deref() == Some("private") {
                        Visibility::Private
                    } else {
                        Visibility::Public
                    },
                    topic: c.topic.filter(|t| !t.is_empty()),
                    is_member: c.is_member.unwrap_or(false),
                    archived: c.is_archived.unwrap_or(false),
                    can_post: c.capabilities.and_then(|c| c.can_post).unwrap_or(true),
                },
            ))
        })
        .filter(|(_, c)| c.is_member)
        .collect();
    rows.sort_by(|a, b| a.0.total_cmp(&b.0));
    rows.into_iter().map(|(_, c)| c).collect()
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Preview {
    pub author: Option<Uuid>,
    pub text: String,
    pub at: Option<DateTime<Utc>>,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Conversation {
    pub id: Uuid,
    pub group: bool,
    pub name: Option<String>,
    pub participants: Vec<Uuid>,
    pub unread: i32,
    pub last: Option<Preview>,
    pub active_at: Option<DateTime<Utc>>,
}

/// The direct and group conversations, most recently active first. A hidden one is not listed.
pub fn conversations(dtos: Vec<ConversationDto>) -> Vec<Conversation> {
    let mut rows: Vec<Conversation> = dtos
        .into_iter()
        .filter(|c| c.is_hidden != Some(true))
        .filter_map(|c| {
            Some(Conversation {
                id: c.id?,
                group: c
                    .kind
                    .as_deref()
                    .is_some_and(|k| k.eq_ignore_ascii_case("group")),
                name: c.name.filter(|n| !n.is_empty()),
                participants: c
                    .participants
                    .unwrap_or_default()
                    .into_iter()
                    .filter_map(|p| p.user_id)
                    .collect(),
                unread: c.unread_count.unwrap_or(0),
                last: c.last_message.map(|m| Preview {
                    author: m.author_id,
                    text: m.text.unwrap_or_default(),
                    at: m.created_at,
                }),
                active_at: c.last_activity_at.or(c.created_at),
            })
        })
        .collect();
    rows.sort_by_key(|a| std::cmp::Reverse(a.active_at));
    rows
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum MessageKind {
    User,
    System,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Attachment {
    pub name: String,
    pub size_bytes: i64,
    pub content_type: String,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Message {
    pub id: Uuid,
    pub sequence: i64,
    pub author: Uuid,
    pub kind: MessageKind,
    /// `None` for a deleted message.
    pub text: Option<String>,
    pub created_at: DateTime<Utc>,
    pub edited: bool,
    pub deleted: bool,
    /// The id the sender gave it: how a send is matched to the stored message.
    pub client_message_id: Option<String>,
    pub thread_root: Option<Uuid>,
    pub reply_count: i64,
    pub last_reply_at: Option<DateTime<Utc>>,
    pub attachments: Vec<Attachment>,
}

pub fn message(dto: MessageDto) -> Option<Message> {
    Some(Message {
        id: dto.id?,
        sequence: dto.sequence?,
        author: dto.author_id?,
        kind: if dto.kind.as_deref() == Some("system") {
            MessageKind::System
        } else {
            MessageKind::User
        },
        text: dto.content.filter(|_| dto.deleted != Some(true)),
        created_at: dto.created_at?,
        edited: dto.edited == Some(true),
        deleted: dto.deleted == Some(true),
        client_message_id: dto.client_message_id.filter(|c| !c.is_empty()),
        thread_root: dto.thread_root_id,
        reply_count: dto.thread_reply_count.unwrap_or(0),
        last_reply_at: dto.thread_last_reply_at,
        attachments: dto
            .attachments
            .unwrap_or_default()
            .into_iter()
            .filter_map(|a| {
                Some(Attachment {
                    name: a.file_name?,
                    size_bytes: a.size_bytes.unwrap_or(0),
                    content_type: a.content_type.unwrap_or_default(),
                })
            })
            .collect(),
    })
}

fn messages(dtos: Option<Vec<MessageDto>>) -> Vec<Message> {
    let mut rows: Vec<Message> = dtos
        .unwrap_or_default()
        .into_iter()
        .filter_map(message)
        .collect();
    rows.sort_by_key(|m| m.sequence);
    rows.dedup_by_key(|m| m.id);
    rows
}

/// One page of a space's history, oldest first.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct MessagePage {
    pub items: Vec<Message>,
    pub has_older: bool,
    pub has_newer: bool,
}

impl MessagePage {
    pub fn from_dto(dto: PageDto) -> Self {
        Self {
            items: messages(dto.items),
            has_older: dto.has_older.unwrap_or(false),
            has_newer: dto.has_newer.unwrap_or(false),
        }
    }

    /// The newest message's sequence: what "read up to here" names.
    pub fn last_sequence(&self) -> Option<i64> {
        self.items.last().map(|m| m.sequence)
    }
}

/// A thread: the root message and its replies, oldest first.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Thread {
    pub root: Option<Message>,
    pub replies: Vec<Message>,
    pub reply_count: i64,
}

impl Thread {
    pub fn from_dto(dto: ThreadDto) -> Self {
        Self {
            root: dto.root.and_then(message),
            replies: messages(dto.items),
            reply_count: dto.thread.and_then(|t| t.reply_count).unwrap_or_default(),
        }
    }
}

/// Unread counters of the person's spaces in one workspace.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Unread {
    pub total: i32,
    pub mentions: i32,
    pub by_space: HashMap<Uuid, SpaceUnread>,
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct SpaceUnread {
    pub unread: i32,
    pub mentions: i32,
    pub muted: bool,
}

impl Unread {
    pub fn from_dto(dto: UnreadDto) -> Self {
        Self {
            total: dto.total_unread.unwrap_or(0),
            mentions: dto.total_mentions.unwrap_or(0),
            by_space: dto
                .spaces
                .unwrap_or_default()
                .into_iter()
                .filter_map(|s| {
                    Some((
                        s.space_id?,
                        SpaceUnread {
                            unread: s.unread_count.unwrap_or(0),
                            mentions: s.mention_count.unwrap_or(0),
                            muted: s.muted.unwrap_or(false),
                        },
                    ))
                })
                .collect(),
        }
    }

    pub fn of(&self, space: Uuid) -> SpaceUnread {
        self.by_space.get(&space).copied().unwrap_or_default()
    }
}

/// Which part of a space's history a read asks for.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Window {
    Newest,
    Before(i64),
    After(i64),
}

impl Api {
    /// `GET /workspaces/{id}/chat/channels`.
    pub async fn chat_channels(&self, workspace: Uuid) -> Result<Vec<Channel>, ApiError> {
        self.read(move |c| async move {
            let rows = settle(c.chat_channels_list().workspace_id(workspace).send().await).await?;
            Ok(channels(rows))
        })
        .await
    }

    /// `GET /workspaces/{id}/chat/conversations`.
    pub async fn chat_conversations(&self, workspace: Uuid) -> Result<Vec<Conversation>, ApiError> {
        self.read(move |c| async move {
            let rows = settle(
                c.chat_conversations_list()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await?;
            Ok(conversations(rows))
        })
        .await
    }

    /// `GET /workspaces/{id}/chat/spaces/{id}/messages`.
    pub async fn chat_messages(
        &self,
        workspace: Uuid,
        space: Uuid,
        window: Window,
    ) -> Result<MessagePage, ApiError> {
        self.read(move |c| async move {
            let mut request = c
                .chat_messages_list()
                .workspace_id(workspace)
                .space_id(space)
                .limit(PAGE_SIZE);
            request = match window {
                Window::Newest => request,
                Window::Before(sequence) => request.before(sequence),
                Window::After(sequence) => request.after(sequence),
            };
            Ok(MessagePage::from_dto(settle(request.send().await).await?))
        })
        .await
    }

    /// A message posted by hand. The server answers the stored message itself (`201` when new, `200` when the same
    /// client id was posted before), where the contract names a wrapper the server never sends, so the generated call
    /// would read nothing.
    async fn post_message(
        &self,
        path: String,
        key: String,
        body: serde_json::Value,
    ) -> Result<Message, ApiError> {
        let client = self.authed_client().await?;
        let session = self.session().clone();
        let url = format!("{}/api/v1{path}", client.baseurl().trim_end_matches('/'));
        let http = client.client().clone();
        self.run(async move {
            let request = http
                .post(url)
                .header("api-version", crate::API_VERSION)
                .header("Idempotency-Key", key)
                .json(&body)
                .build()?;
            let response = session.execute(&http, request).await?;
            if !response.status().is_success() {
                return Err(ApiError::from_response(response).await);
            }
            let dto: MessageDto = response.json().await?;
            message(dto).ok_or_else(|| ApiError::unexpected("the server answered no message"))
        })
        .await
    }

    /// `POST /workspaces/{id}/chat/spaces/{id}/messages`. `client_id` is the idempotency key and the client message
    /// id: a retry with the same one answers the stored message instead of posting again.
    pub async fn chat_send(
        &self,
        workspace: Uuid,
        space: Uuid,
        text: String,
        client_id: String,
    ) -> Result<Message, ApiError> {
        self.post_message(
            format!("/workspaces/{workspace}/chat/spaces/{space}/messages"),
            client_id.clone(),
            serde_json::json!({ "clientMessageId": client_id, "content": text }),
        )
        .await
    }

    /// `GET /workspaces/{id}/chat/threads/{root}/replies`.
    pub async fn chat_thread(&self, workspace: Uuid, root: Uuid) -> Result<Thread, ApiError> {
        self.read(move |c| async move {
            let page = settle(
                c.chat_threads_list_replies()
                    .workspace_id(workspace)
                    .root_id(root)
                    .limit(PAGE_SIZE)
                    .send()
                    .await,
            )
            .await?;
            Ok(Thread::from_dto(page))
        })
        .await
    }

    /// `POST /workspaces/{id}/chat/messages/{root}/replies`.
    pub async fn chat_reply(
        &self,
        workspace: Uuid,
        root: Uuid,
        text: String,
        client_id: String,
        also_to_channel: bool,
    ) -> Result<Message, ApiError> {
        self.post_message(
            format!("/workspaces/{workspace}/chat/messages/{root}/replies"),
            client_id.clone(),
            serde_json::json!({
                "clientMessageId": client_id,
                "content": text,
                "alsoSendToChannel": also_to_channel,
            }),
        )
        .await
    }

    /// `PUT /workspaces/{id}/chat/spaces/{id}/read`: everything up to `sequence` is read.
    pub async fn chat_mark_read(
        &self,
        workspace: Uuid,
        space: Uuid,
        sequence: i64,
    ) -> Result<(), ApiError> {
        self.read(move |c| async move {
            settle(
                c.chat_read_state_mark_read()
                    .workspace_id(workspace)
                    .space_id(space)
                    .body(ReadBody {
                        up_to_sequence: Some(sequence),
                    })
                    .send()
                    .await,
            )
            .await
            .map(|_| ())
        })
        .await
    }

    /// `GET /workspaces/{id}/chat/me/unread` with the per-space counters.
    pub async fn chat_unread_summary(&self, workspace: Uuid) -> Result<Unread, ApiError> {
        self.read(move |c| async move {
            let dto = settle(
                c.chat_read_state_unread()
                    .workspace_id(workspace)
                    .send()
                    .await,
            )
            .await?;
            Ok(Unread::from_dto(dto))
        })
        .await
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn dto(sequence: i64, id: u128) -> MessageDto {
        MessageDto {
            id: Some(Uuid::from_u128(id)),
            sequence: Some(sequence),
            author_id: Some(Uuid::from_u128(1)),
            created_at: Some(DateTime::<Utc>::MIN_UTC),
            content: Some(format!("m{sequence}")),
            ..MessageDto::default()
        }
    }

    #[test]
    fn a_page_is_oldest_first_without_repeats_and_drops_what_it_cannot_attribute() {
        let mut orphan = dto(3, 3);
        orphan.author_id = None;
        let page = MessagePage::from_dto(PageDto {
            items: Some(vec![dto(5, 5), dto(4, 4), dto(4, 4), orphan]),
            has_older: Some(true),
            has_newer: None,
        });
        let seq: Vec<i64> = page.items.iter().map(|m| m.sequence).collect();
        assert_eq!(seq, [4, 5]);
        assert!(page.has_older && !page.has_newer);
        assert_eq!(page.last_sequence(), Some(5));
    }

    #[test]
    fn a_deleted_message_has_no_text() {
        let mut gone = dto(1, 1);
        gone.deleted = Some(true);
        assert_eq!(message(gone).and_then(|m| m.text), None);
    }

    #[test]
    fn only_channels_the_person_belongs_to_are_listed_in_the_servers_order() {
        let ch = |n: u128, name: &str, position: f64, member: bool| ChannelDto {
            id: Some(Uuid::from_u128(n)),
            name: Some(name.into()),
            position: Some(position),
            is_member: Some(member),
            ..ChannelDto::default()
        };
        let rows = channels(vec![
            ch(1, "b", 2., true),
            ch(2, "a", 1., true),
            ch(3, "x", 0., false),
        ]);
        let names: Vec<&str> = rows.iter().map(|c| c.name.as_str()).collect();
        assert_eq!(names, ["a", "b"]);
    }

    #[test]
    fn conversations_are_newest_first_and_a_hidden_one_is_not_listed() {
        let at = |s: i64| DateTime::<Utc>::from_timestamp(s, 0);
        let conv = |n: u128, active: i64, hidden: bool| ConversationDto {
            id: Some(Uuid::from_u128(n)),
            last_activity_at: at(active),
            is_hidden: Some(hidden),
            ..ConversationDto::default()
        };
        let rows = conversations(vec![
            conv(1, 10, false),
            conv(2, 30, false),
            conv(3, 99, true),
        ]);
        let ids: Vec<u128> = rows.iter().map(|c| c.id.as_u128()).collect();
        assert_eq!(ids, [2, 1]);
    }

    #[test]
    fn unread_is_read_per_space_and_an_unknown_space_has_none() {
        let space = Uuid::from_u128(7);
        let unread = Unread::from_dto(UnreadDto {
            total_unread: Some(4),
            total_mentions: Some(1),
            spaces: Some(vec![
                crate::generated::types::NotrelixApplicationFeaturesChatReadStateDtOsSpaceUnreadDto {
                    space_id: Some(space),
                    unread_count: Some(3),
                    mention_count: Some(1),
                    ..Default::default()
                },
            ]),
        });
        assert_eq!(unread.total, 4);
        assert_eq!(unread.of(space).unread, 3);
        assert_eq!(unread.of(Uuid::from_u128(8)), SpaceUnread::default());
    }
}
