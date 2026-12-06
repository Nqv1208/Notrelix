//! Where the shell can be. A route that has no desktop screen yet shows a placeholder with a way to open the same
//! place on the web, so no click leads nowhere.
use crate::copy;
use uuid::Uuid;

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Route {
    Home,
    MyWork,
    Inbox,
    Chat,
    /// The rail's "Tất cả workspace".
    AllWorkspaces,
    Space(Uuid),
    Board(Uuid),
    Doc(Uuid),
    Item {
        board: Uuid,
        item: Uuid,
    },
}

impl Route {
    /// The page of the web app that shows the same thing, below the web origin.
    pub fn web_path(&self, workspace: Uuid) -> String {
        match self {
            Self::Home => format!("/workspaces/{workspace}/home"),
            Self::MyWork => format!("/workspaces/{workspace}/my-work"),
            Self::Inbox | Self::AllWorkspaces => format!("/workspaces/{workspace}/inbox"),
            Self::Chat => format!("/workspaces/{workspace}/chat"),
            Self::Space(id) => format!("/workspaces/{workspace}/spaces/{id}"),
            Self::Board(id) => format!("/workspaces/{workspace}/boards/{id}"),
            Self::Doc(id) => format!("/workspaces/{workspace}/docs/{id}"),
            Self::Item { board, item } => {
                format!("/workspaces/{workspace}/boards/{board}?item={item}")
            }
        }
    }

    /// Whether the desktop has a screen of its own for it. The rest show a placeholder with a way to the web.
    pub fn has_screen(&self) -> bool {
        matches!(
            self,
            Self::Home | Self::Board(_) | Self::Item { .. } | Self::Inbox | Self::Chat
        )
    }

    /// The board a route is on: the board itself, or the board an item popup opens over.
    pub fn board(&self) -> Option<Uuid> {
        match self {
            Self::Board(id) => Some(*id),
            Self::Item { board, .. } => Some(*board),
            _ => None,
        }
    }

    /// The heading of the placeholder screen. `Home` has a screen of its own.
    pub fn title(&self) -> &'static str {
        match self {
            Self::Home => crate::home_catalog::NAV_HOME,
            Self::MyWork => crate::home_catalog::NAV_MY_WORK,
            Self::Inbox => crate::home_catalog::NAV_INBOX,
            Self::Chat => copy::NAV_CHAT,
            Self::AllWorkspaces => copy::SOON_ALL_WORKSPACES,
            Self::Space(_) => copy::SOON_SPACE,
            Self::Board(_) => copy::SOON_BOARD,
            Self::Doc(_) => copy::SOON_DOC,
            Self::Item { .. } => copy::SOON_ITEM,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_board_and_its_item_popup_are_on_the_same_board() {
        let (b, i) = (Uuid::from_u128(2), Uuid::from_u128(3));
        assert_eq!(Route::Board(b).board(), Some(b));
        assert_eq!(Route::Item { board: b, item: i }.board(), Some(b));
        assert_eq!(Route::Home.board(), None);
        assert!(Route::Board(b).has_screen() && Route::Item { board: b, item: i }.has_screen());
        assert!(!Route::Doc(b).has_screen());
    }

    #[test]
    fn every_route_has_a_web_page_in_the_same_workspace() {
        let w = Uuid::from_u128(1);
        let b = Uuid::from_u128(2);
        let i = Uuid::from_u128(3);
        assert_eq!(Route::Home.web_path(w), format!("/workspaces/{w}/home"));
        assert_eq!(
            Route::Item { board: b, item: i }.web_path(w),
            format!("/workspaces/{w}/boards/{b}?item={i}")
        );
        for route in [
            Route::MyWork,
            Route::Inbox,
            Route::Chat,
            Route::AllWorkspaces,
            Route::Space(b),
            Route::Board(b),
            Route::Doc(b),
        ] {
            assert!(
                route.web_path(w).starts_with(&format!("/workspaces/{w}/")),
                "{route:?}"
            );
            assert!(!route.title().is_empty());
        }
    }
}
