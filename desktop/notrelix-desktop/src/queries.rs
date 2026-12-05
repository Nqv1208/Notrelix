//! The shell's and Home's resources bound to the API: one constructor per resource, so every screen that shows one
//! shares its cache entry. The stale times are the web's (`staleTime`): most reads 30 s, the inbox summary 15 s.
use gpui_kit::App;
use nx_api::{
    Api,
    board::{Board as FullBoard, Comment, Item},
    cache::{Fetch, Query, QueryCache},
    home::{Board, Doc, HomeFeed, InboxSummary, MyWork, Space, SpaceProgress, WorkspaceRow},
    keys,
    search::{BoardForm, Member, SearchResults},
};
use std::{rc::Rc, time::Duration};
use uuid::Uuid;

const STALE: Duration = Duration::from_secs(30);
const STALE_BADGE: Duration = Duration::from_secs(15);
const STALE_SLOW: Duration = Duration::from_secs(5 * 60);

fn fetch<T: 'static, F, Fut>(api: &Api, call: F) -> Fetch<T>
where
    F: Fn(Api) -> Fut + 'static,
    Fut: std::future::Future<Output = Result<T, nx_api::ApiError>> + 'static,
{
    let api = api.clone();
    Rc::new(move || Box::pin(call(api.clone())))
}

pub fn workspaces(cx: &mut App, api: &Api, account: Uuid) -> Query<Vec<WorkspaceRow>> {
    QueryCache::query(
        cx,
        keys::workspaces(account),
        STALE_SLOW,
        fetch(api, |api| async move { api.workspaces().await }),
    )
}

pub fn inbox_summary(cx: &mut App, api: &Api, account: Uuid) -> Query<InboxSummary> {
    QueryCache::query(
        cx,
        keys::inbox_summary(account),
        STALE_BADGE,
        fetch(api, |api| async move { api.inbox_summary().await }),
    )
}

pub fn my_work(cx: &mut App, api: &Api, workspace: Uuid) -> Query<MyWork> {
    QueryCache::query(
        cx,
        keys::my_work(workspace),
        STALE,
        fetch(api, move |api| async move { api.my_work(workspace).await }),
    )
}

pub fn home_feed(cx: &mut App, api: &Api, workspace: Uuid) -> Query<HomeFeed> {
    QueryCache::query(
        cx,
        keys::home_feed(workspace),
        STALE,
        fetch(
            api,
            move |api| async move { api.home_feed(workspace).await },
        ),
    )
}

pub fn chat_unread(cx: &mut App, api: &Api, workspace: Uuid) -> Query<i32> {
    QueryCache::query(
        cx,
        keys::chat_unread(workspace),
        STALE_BADGE,
        fetch(
            api,
            move |api| async move { api.chat_unread(workspace).await },
        ),
    )
}

pub fn space_tree(cx: &mut App, api: &Api, workspace: Uuid) -> Query<Vec<Space>> {
    QueryCache::query(
        cx,
        keys::space_tree(workspace),
        STALE,
        fetch(
            api,
            move |api| async move { api.space_tree(workspace).await },
        ),
    )
}

pub fn boards(cx: &mut App, api: &Api, workspace: Uuid) -> Query<Vec<Board>> {
    QueryCache::query(
        cx,
        keys::boards(workspace),
        STALE,
        fetch(api, move |api| async move { api.boards(workspace).await }),
    )
}

pub fn docs(cx: &mut App, api: &Api, workspace: Uuid) -> Query<Vec<Doc>> {
    QueryCache::query(
        cx,
        keys::docs(workspace),
        STALE,
        fetch(api, move |api| async move { api.docs(workspace).await }),
    )
}

pub fn recent_boards(cx: &mut App, api: &Api, workspace: Uuid) -> Query<Vec<Uuid>> {
    QueryCache::query(
        cx,
        keys::recents(workspace),
        STALE,
        fetch(
            api,
            move |api| async move { api.recent_boards(workspace).await },
        ),
    )
}

pub fn space_progress(
    cx: &mut App,
    api: &Api,
    workspace: Uuid,
    space: Uuid,
) -> Query<SpaceProgress> {
    QueryCache::query(
        cx,
        keys::space_overview(workspace, space),
        STALE,
        fetch(api, move |api| async move {
            api.space_progress(workspace, space).await
        }),
    )
}

/// What a typed word finds (the web's `staleTime` for the search: 15 s).
pub fn command_search(
    cx: &mut App,
    api: &Api,
    workspace: Uuid,
    term: &str,
) -> Query<SearchResults> {
    let text = term.to_owned();
    QueryCache::query(
        cx,
        keys::command_search(workspace, term),
        STALE_BADGE,
        fetch(api, move |api| {
            let text = text.clone();
            async move { api.command_search(workspace, text).await }
        }),
    )
}

pub fn members(cx: &mut App, api: &Api, workspace: Uuid) -> Query<Vec<Member>> {
    QueryCache::query(
        cx,
        keys::members(workspace),
        STALE_SLOW,
        fetch(api, move |api| async move { api.members(workspace).await }),
    )
}

pub fn board_form(cx: &mut App, api: &Api, workspace: Uuid, board: Uuid) -> Query<BoardForm> {
    QueryCache::query(
        cx,
        keys::board_form(workspace, board),
        STALE,
        fetch(api, move |api| async move { api.board_form(board).await }),
    )
}

/// A board with its lanes and cards (the web's `fullBoard`).
pub fn board_full(cx: &mut App, api: &Api, workspace: Uuid, board: Uuid) -> Query<FullBoard> {
    QueryCache::query(
        cx,
        keys::board_full(workspace, board),
        STALE,
        fetch(api, move |api| async move { api.board(board).await }),
    )
}

/// One item as the popup shows it.
pub fn item(cx: &mut App, api: &Api, workspace: Uuid, item: Uuid) -> Query<Item> {
    QueryCache::query(
        cx,
        keys::item(workspace, item),
        STALE,
        fetch(api, move |api| async move { api.item(item).await }),
    )
}

/// An item's comments, oldest first.
pub fn item_comments(cx: &mut App, api: &Api, workspace: Uuid, item: Uuid) -> Query<Vec<Comment>> {
    QueryCache::query(
        cx,
        keys::item_comments(workspace, item),
        STALE,
        fetch(api, move |api| async move { api.comments(item).await }),
    )
}
