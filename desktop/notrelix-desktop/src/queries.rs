//! The shell's and Home's resources bound to the API: one constructor per resource, so every screen that shows one
//! shares its cache entry. The stale times are the web's (`staleTime`): most reads 30 s, the inbox summary 15 s.
use gpui_kit::App;
use nx_api::{
    Api,
    cache::{Fetch, Query, QueryCache},
    home::{Board, Doc, HomeFeed, InboxSummary, MyWork, Space, SpaceProgress, WorkspaceRow},
    keys,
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
